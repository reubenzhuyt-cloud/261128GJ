using System;
using System.Collections.Generic;
using System.Linq;
using ExpeditionAnew.UI;
using UnityEditor;
using UnityEngine;

namespace ExpeditionAnew.EditorTools
{
    /// <summary>
    /// 怪物 / 主角喝药动画的装配工具（可重复执行，幂等）。
    ///
    /// 三件事，全部以「现有主角待机 .aseprite 的导入器」为唯一基准，不凭空定义数值：
    /// <list type="bullet">
    /// <item>把 <c>Assets/Textures/怪物动作/**</c> 与 <c>.../主角动作/喝药/**</c> 的 .aseprite
    ///       批量设成与主角待机一致的导入设置（AnimatedSprite + Canvas 轴心 + 合并图层）。</item>
    /// <item>为每个「怪物 × 动作」与主角喝药生成 <see cref="SpriteAnimationClip"/> 资产。</item>
    /// <item>生成 5 个怪物各自的 <see cref="SpriteAnimationLibrary"/> 与一个
    ///       <see cref="MonsterAppearanceList"/>，名字与 <c>ExpeditionRules.json</c> 的 enemyPools 逐字对齐。</item>
    /// </list>
    ///
    /// 只读写资产，不碰场景、不建 GameObject（AGENTS.md §9）。
    /// </summary>
    public static class MonsterAnimationSetup
    {
        /// <summary>导入设置基准：现有主角待机动画。</summary>
        private const string ReferenceAsepritePath =
            "Assets/Textures/主角动作/待机/gamejamzhujiao_zhanli.aseprite";

        private const string MonsterRoot = "Assets/Textures/怪物动作";
        private const string DrinkAsepritePath = "Assets/Textures/主角动作/喝药/gamejamzhujiao_drink.aseprite";
        private const string ClipRoot = "Assets/Data/Animations";
        private const string MonsterLibraryRoot = "Assets/Data/Animations/Monsters";

        private const string IdleClipId = "idle";
        private const string AttackClipId = "attack";
        private const string HitClipId = "hit";
        private const string DrinkClipId = "drink";

        /// <summary>与导入器 .meta 里同名的四个段，整段照抄。</summary>
        private static readonly string[] CopiedImporterSections =
        {
            "textureImporterSettings",
            "asepriteImporterSettings",
            "previousAsepriteImporterSettings",
            "generatePhysicsShape"
        };

        /// <summary>中文目录 → 英文前缀 → 规则里的怪物名。</summary>
        private sealed class MonsterDefinition
        {
            public MonsterDefinition(string cnFolder, string prefix, string ruleName)
            {
                CnFolder = cnFolder;
                Prefix = prefix;
                RuleName = ruleName;
            }

            public string CnFolder { get; }
            public string Prefix { get; }
            public string RuleName { get; }
        }

        private static readonly MonsterDefinition[] Monsters =
        {
            new("哥布林拾荒者", "gebulinshihuangzhe", "哥布林拾荒者"),
            new("哥布林鼓手", "gebulingushou", "哥布林鼓手"),
            new("影从", "yingcong", "影从"),
            new("虫族掘地者", "chongzujuedizhe", "虫族掘地者"),
            new("虫族翅卫", "chongzuchiwei", "虫族翅卫")
        };

        [MenuItem("Expedition/Assets/配置怪物与喝药动画", priority = 120)]
        public static void RunAll()
        {
            int applied = ApplyImportSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            int clips = GenerateClips();
            int libraries = GenerateLibraries();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[MonsterAnimationSetup] 完成：导入设置 {applied} 个 .aseprite，" +
                      $"{clips} 个 clip，{libraries} 个新建库/外观池。");
        }

        // ------------------------------------------------------------------ 导入设置

        /// <summary>把所有新增 .aseprite 的导入段照抄基准资产；返回实际改动的文件数。</summary>
        private static int ApplyImportSettings()
        {
            AssetImporter reference = AssetImporter.GetAtPath(ReferenceAsepritePath);
            if (reference == null)
            {
                Debug.LogError($"[MonsterAnimationSetup] 基准 .aseprite 读不到导入器：{ReferenceAsepritePath}");
                return 0;
            }

            var paths = new List<string>();
            string monsterRootFull = System.IO.Path.GetFullPath(MonsterRoot).Replace('\\', '/');
            if (System.IO.Directory.Exists(monsterRootFull))
            {
                foreach (string file in System.IO.Directory.GetFiles(monsterRootFull, "*.aseprite",
                             System.IO.SearchOption.AllDirectories))
                {
                    paths.Add(ToAssetPath(file));
                }
            }

            if (System.IO.File.Exists(DrinkAsepritePath)) paths.Add(DrinkAsepritePath);
            paths.Sort(StringComparer.Ordinal);

            int applied = 0;
            foreach (string path in paths)
            {
                if (ApplyOne(path, reference)) applied++;
            }

            Debug.Log($"[MonsterAnimationSetup] 导入设置已对齐 {applied}/{paths.Count} 个 .aseprite。");
            return applied;
        }

        private static bool ApplyOne(string path, AssetImporter reference)
        {
            AssetImporter importer = AssetImporter.GetAtPath(path);
            if (importer == null)
            {
                Debug.LogError($"[MonsterAnimationSetup] 取不到导入器：{path}");
                return false;
            }

            if (importer.GetType().Name != "AsepriteImporter")
            {
                Debug.LogError(
                    $"[MonsterAnimationSetup] {path} 的导入器不是 AsepriteImporter（{importer.GetType().Name}），已跳过。");
                return false;
            }

            var target = new SerializedObject(importer);
            var source = new SerializedObject(reference);

            foreach (string section in CopiedImporterSections)
            {
                SerializedProperty from = source.FindProperty(section);
                SerializedProperty to = target.FindProperty(section);
                if (from == null || to == null) continue;

                // CopyFromSerializedProperty 逐字段深拷贝，且不同版本少一个字段也不会炸。
                target.CopyFromSerializedProperty(from);
            }

            // ApplyModifiedProperties 返回「是否真的有值变化」，据此决定是否重导，保证幂等。
            bool changed = target.ApplyModifiedPropertiesWithoutUndo();
            if (changed) importer.SaveAndReimport();
            return changed;
        }

        // ------------------------------------------------------------------ clip 生成

        private static int GenerateClips()
        {
            EnsureFolder(ClipRoot);

            int created = 0;
            foreach (MonsterDefinition monster in Monsters)
            {
                created += EnsureClip(monster, "zhanli", IdleClipId, loop: true);
                created += EnsureClip(monster, "gongji", AttackClipId, loop: false);
                created += EnsureClip(monster, "shouji", HitClipId, loop: false);
            }

            created += EnsureClipAsset(DrinkAsepritePath, $"{ClipRoot}/gamejamzhujiao_drink.asset",
                DrinkClipId, loop: false);
            return created;
        }

        private static int EnsureClip(MonsterDefinition monster, string actionFolder, string clipId, bool loop)
        {
            string asepritePath =
                $"{MonsterRoot}/{monster.CnFolder}/{actionFolder}/{monster.Prefix}_{actionFolder}.aseprite";
            string clipPath = $"{ClipRoot}/{monster.Prefix}_{clipId}.asset";
            return EnsureClipAsset(asepritePath, clipPath, clipId, loop);
        }

        /// <summary>
        /// 生成或更新一个 clip：帧来自 .aseprite 的 Sprite 子资产（按帧号数字顺序），
        /// 帧时长来自 Aseprite 每帧 duration（统一 100ms → 10 fps）。
        /// </summary>
        private static int EnsureClipAsset(string asepritePath, string clipPath, string clipId, bool loop)
        {
            Sprite[] frames = SpriteFrameImportUtility.LoadFramesInOrder(asepritePath);
            if (frames.Length == 0)
            {
                Debug.LogError(
                    $"[MonsterAnimationSetup] {asepritePath} 没有 Sprite 子资产，clip「{clipId}」已跳过。" +
                    "确认导入模式是 Animated Sprite 且导入已完成。");
                return 0;
            }

            var clip = AssetDatabase.LoadAssetAtPath<SpriteAnimationClip>(clipPath);
            bool isNew = clip == null;
            if (isNew)
            {
                clip = ScriptableObject.CreateInstance<SpriteAnimationClip>();
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            int[] durations = ReadFrameDurations(asepritePath);
            clip.id = clipId;
            clip.frames = frames;
            clip.fps = UniformFps(durations);
            clip.loop = loop;
            clip.frameDurations = PerFrameDurations(durations, frames.Length);
            clip.Validate();

            EditorUtility.SetDirty(clip);
            return isNew ? 1 : 0;
        }

        // ------------------------------------------------------------------ 动画库 / 外观池

        private static int GenerateLibraries()
        {
            EnsureFolder(MonsterLibraryRoot);

            var appearances = new List<MonsterAppearance>();
            int created = 0;

            foreach (MonsterDefinition monster in Monsters)
            {
                string libraryPath = $"{MonsterLibraryRoot}/{monster.Prefix}AnimationLibrary.asset";
                var library = AssetDatabase.LoadAssetAtPath<SpriteAnimationLibrary>(libraryPath);
                if (library == null)
                {
                    library = ScriptableObject.CreateInstance<SpriteAnimationLibrary>();
                    AssetDatabase.CreateAsset(library, libraryPath);
                    created++;
                }

                library.clips = new[]
                {
                    LoadClip($"{ClipRoot}/{monster.Prefix}_{IdleClipId}.asset"),
                    LoadClip($"{ClipRoot}/{monster.Prefix}_{AttackClipId}.asset"),
                    LoadClip($"{ClipRoot}/{monster.Prefix}_{HitClipId}.asset")
                };
                library.defaultClipId = IdleClipId;
                library.RemoveNullEntries();
                EditorUtility.SetDirty(library);

                appearances.Add(new MonsterAppearance { id = monster.RuleName, library = library });
            }

            string poolPath = $"{MonsterLibraryRoot}/MonsterAppearanceList.asset";
            var pool = AssetDatabase.LoadAssetAtPath<MonsterAppearanceList>(poolPath);
            if (pool == null)
            {
                pool = ScriptableObject.CreateInstance<MonsterAppearanceList>();
                AssetDatabase.CreateAsset(pool, poolPath);
                created++;
            }

            pool.appearances = appearances.ToArray();
            EditorUtility.SetDirty(pool);

            return created;
        }

        private static SpriteAnimationClip LoadClip(string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<SpriteAnimationClip>(path);
            if (clip == null)
            {
                Debug.LogError($"[MonsterAnimationSetup] clip 资产缺失：{path}");
            }

            return clip;
        }

        // ------------------------------------------------------------------ 帧率 / 时长

        /// <summary>所有帧 duration 一致且合法时返回 <c>1000/ms</c>，否则退回 10 fps。</summary>
        private static float UniformFps(int[] durations)
        {
            if (durations.Length == 0) return 10f;
            int first = durations[0];
            if (first <= 0 || durations.Any(d => d != first)) return 10f;
            return 1000f / first;
        }

        /// <summary>
        /// 逐帧时长。全一致时返回 null（交给 fps 表达，与现有 clip 资产一致），
        /// 否则返回等长数组；长度对不上时同样返回 null，让 Validate 安全回落到 1/fps。
        /// </summary>
        private static float[] PerFrameDurations(int[] durations, int frameCount)
        {
            if (durations.Length != frameCount) return null;
            int first = durations[0];
            if (first > 0 && durations.All(d => d == first)) return null;

            var seconds = new float[durations.Length];
            for (int i = 0; i < durations.Length; i++)
                seconds[i] = durations[i] > 0 ? durations[i] / 1000f : 0.1f;
            return seconds;
        }

        /// <summary>
        /// 直接读 .aseprite 二进制头部的每帧 duration（毫秒）。
        /// 导入器不暴露这个值，而我们只需要它，所以读文件比走 API 更直接。
        /// </summary>
        private static int[] ReadFrameDurations(string asepritePath)
        {
            byte[] bytes;
            try
            {
                bytes = System.IO.File.ReadAllBytes(asepritePath);
            }
            catch (System.IO.IOException)
            {
                return Array.Empty<int>();
            }
            catch (UnauthorizedAccessException)
            {
                return Array.Empty<int>();
            }

            if (bytes.Length < 128) return Array.Empty<int>();
            if (BitConverter.ToUInt16(bytes, 4) != 0xA5E0) return Array.Empty<int>();

            int frameCount = BitConverter.ToUInt16(bytes, 6);
            if (frameCount <= 0) return Array.Empty<int>();

            var durations = new int[frameCount];
            int offset = 128;
            for (int i = 0; i < frameCount; i++)
            {
                if (offset + 16 > bytes.Length) return Array.Empty<int>();
                uint size = BitConverter.ToUInt32(bytes, offset);
                if (BitConverter.ToUInt16(bytes, offset + 4) != 0xF1FA) return Array.Empty<int>();
                durations[i] = BitConverter.ToUInt16(bytes, offset + 8);
                if (size < 16) return Array.Empty<int>();
                offset += (int)size;
            }

            return durations;
        }

        // ------------------------------------------------------------------ 目录

        /// <summary>绝对路径 → 「Assets/...」形式的工程相对路径，供 AssetDatabase / AssetImporter 使用。</summary>
        private static string ToAssetPath(string absolutePath)
        {
            string normalized = absolutePath.Replace('\\', '/');
            string projectRoot = System.IO.Path.GetFullPath(".").Replace('\\', '/').TrimEnd('/');
            if (normalized.StartsWith(projectRoot + "/", StringComparison.Ordinal))
            {
                return normalized.Substring(projectRoot.Length + 1);
            }

            return normalized;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent)) return;

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
