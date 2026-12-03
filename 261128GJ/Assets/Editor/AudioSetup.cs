using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ExpeditionAnew.UI.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace ExpeditionAnew.EditorTools
{
    /// <summary>
    /// 一次性音频资产装配工具：生成 <c>Assets/Data/Audio/AudioLibrary.asset</c> 与
    /// <c>Assets/Audio/AudioMixer.mixer</c>。幂等：已存在的资产只补齐缺失映射，不重复创建。
    ///
    /// 不修改场景、预制体与材质；也不手写 <c>.mixer</c> 的 YAML ——
    /// Unity 没有公开的 mixer 创建 API，这里用反射访问 <c>UnityEditor.Audio.AudioMixerController</c>。
    /// 反射失败时精确报出缺失成员并返回 false，绝不静默降级。
    /// </summary>
    public static class AudioSetup
    {
        public const string LibraryAssetPath = "Assets/Data/Audio/AudioLibrary.asset";
        public const string MixerAssetPath = "Assets/Audio/AudioMixer.mixer";
        public const string SfxFolder = "Assets/Audio/SFX";
        public const string MusicFolder = "Assets/Audio";

        public const string MusicParamName = "MusicVolume";
        public const string SfxParamName = "SfxVolume";

        private const string EditorAssembly = "UnityEditor";
        private const BindingFlags AnyInstance =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>
        /// 音效文件名 → <see cref="SfxId"/>。文件名保持 Kenney 原始命名，映射靠这张表，
        /// 因此重新下载素材不需要重新连线。<c>pitch</c> 只作为资产元数据（PlayOneShot 不接受 pitch）。
        /// 只收录**有真实播放来源**的 id（见 <see cref="SfxId"/> 注释）。
        /// </summary>
        public static readonly IReadOnlyDictionary<string, SfxId> SfxFileMap =
            new Dictionary<string, SfxId>(StringComparer.OrdinalIgnoreCase)
            {
                { "click_002.ogg", SfxId.UiClick },
                { "bookFlip1.ogg", SfxId.UiPage },
                { "confirmation_001.ogg", SfxId.UiConfirm },
                { "back_001.ogg", SfxId.UiBack },
                { "toggle_001.ogg", SfxId.UiToggle },
                { "knifeSlice.ogg", SfxId.Hit },
                { "knifeSlice2.ogg", SfxId.Crit },
                { "chop.ogg", SfxId.HeroHurt },
                { "cloth4.ogg", SfxId.EnemyKilled },
                { "handleCoins.ogg", SfxId.Drop },
                { "doorOpen_1.ogg", SfxId.Descend },
                { "jingles_STEEL00.ogg", SfxId.Victory },
                { "jingles_SAX00.ogg", SfxId.Defeat }
            };

        [MenuItem("Expedition/Audio/Setup")]
        public static void SetupMenu() => Run();

        /// <summary>命令行 / 菜单共用的入口：建库 + 建 mixer，两者都成功才返回 true。</summary>
        public static bool Run()
        {
            bool libraryOk = EnsureAudioLibrary();
            bool mixerOk = EnsureAudioMixer();
            AssetDatabase.SaveAssets();
            if (libraryOk && mixerOk)
                Debug.Log($"[AudioSetup] 完成：{LibraryAssetPath} / {MixerAssetPath}");

            return libraryOk && mixerOk;
        }

        // ------------------------------------------------------------------ AudioLibrary

        /// <summary>创建或补齐 <see cref="LibraryAssetPath"/>。只追加缺失项，不覆盖已有映射。</summary>
        public static bool EnsureAudioLibrary()
        {
            EnsureFolder(Path.GetDirectoryName(LibraryAssetPath)?.Replace('\\', '/'));

            var library = AssetDatabase.LoadAssetAtPath<AudioLibrary>(LibraryAssetPath);
            bool created = false;
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<AudioLibrary>();
                library.name = Path.GetFileNameWithoutExtension(LibraryAssetPath);
                AssetDatabase.CreateAsset(library, LibraryAssetPath);
                created = true;
            }

            var music = new List<MusicTrack>(library.Tracks.Where(t => t != null && t.clip != null));
            var knownClips = new HashSet<AudioClip>(music.Select(t => t.clip));
            foreach (var clip in LoadMusicClips())
            {
                if (!clip || knownClips.Contains(clip)) continue;
                knownClips.Add(clip);
                music.Add(new MusicTrack { clip = clip, loop = true, volume = 1f });
            }

            var sfx = new List<SfxEntry>(library.Sfx.Where(e => e != null));
            var knownIds = new HashSet<SfxId>(sfx.Select(e => e.id));
            foreach (var pair in SfxFileMap.OrderBy(p => p.Value))
            {
                if (knownIds.Contains(pair.Value)) continue;
                var path = FindSfxFile(pair.Key);
                if (path == null)
                {
                    GameLogWarn($"[AudioSetup] 缺少音效文件 {pair.Key}，{pair.Value} 暂未映射。");
                    continue;
                }

                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null)
                {
                    GameLogWarn($"[AudioSetup]「{path}」不是可导入的 AudioClip。");
                    continue;
                }

                knownIds.Add(pair.Value);
                sfx.Add(new SfxEntry { id = pair.Value, clip = clip, volume = 1f, pitch = 1f });
            }

            // 四个状态都映射全部曲目；Silence 恒为空，由 AudioLibrary.ResolveTracks 保证。
            var allTracks = Enumerable.Range(0, music.Count).ToArray();
            var states = new[]
            {
                new StateEntry { state = BgmState.Explore, trackIndices = allTracks },
                new StateEntry { state = BgmState.Combat, trackIndices = allTracks },
                new StateEntry { state = BgmState.Result, trackIndices = allTracks }
            };

            library.Configure(music.ToArray(), sfx.ToArray(), states);
            EditorUtility.SetDirty(library);
            if (created) AssetDatabase.SaveAssets();
            return true;
        }

        /// <summary><c>Assets/Audio/*.flac</c>，按文件名序保证下标稳定。</summary>
        public static IReadOnlyList<string> LoadMusicPaths() =>
            Directory.Exists(MusicFolder)
                ? Directory.GetFiles(MusicFolder, "*.flac")
                    .Select(p => p.Replace('\\', '/'))
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToArray()
                : Array.Empty<string>();

        private static IEnumerable<AudioClip> LoadMusicClips()
        {
            foreach (var path in LoadMusicPaths())
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip) yield return clip;
            }
        }

        private static string FindSfxFile(string fileName)
        {
            if (!Directory.Exists(SfxFolder)) return null;
            foreach (var path in Directory.GetFiles(SfxFolder, "*.ogg"))
                if (string.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase))
                    return path.Replace('\\', '/');
            return null;
        }

        // ------------------------------------------------------------------ AudioMixer

        /// <summary>
        /// 创建或补齐 <see cref="MixerAssetPath"/>：Master/Music/SFX 三组，
        /// Music 组暴露 <see cref="MusicParamName"/>、SFX 组暴露 <see cref="SfxParamName"/>。
        ///
        /// Unity 没有公开的 mixer 创建 API，只能用反射访问 <c>UnityEditor.Audio.AudioMixerController</c>。
        /// 任一反射成员缺失都返回 false 并报出精确缺失项。
        /// </summary>
        public static bool EnsureAudioMixer()
        {
            var controllerType = Type.GetType("UnityEditor.Audio.AudioMixerController, " + EditorAssembly, false);
            var groupType = Type.GetType("UnityEditor.Audio.AudioMixerGroupController, " + EditorAssembly, false);
            var parameterPathType = Type.GetType("UnityEditor.Audio.AudioGroupParameterPath, " + EditorAssembly, false);

            if (controllerType == null)
            {
                Debug.LogError("[AudioSetup] 找不到 UnityEditor.Audio.AudioMixerController，" +
                               "当前 Unity 版本的 mixer 创建 API 与预期不符，已中止（未生成 .mixer）。");
                return false;
            }

            if (groupType == null)
            {
                Debug.LogError("[AudioSetup] 找不到 UnityEditor.Audio.AudioMixerGroupController，已中止。");
                return false;
            }

            EnsureFolder(Path.GetDirectoryName(MixerAssetPath)?.Replace('\\', '/'));

            AudioMixer controller = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            if (controller == null)
            {
                var create = controllerType.GetMethod("CreateMixerControllerAtPath",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null, new[] { typeof(string) }, null);
                if (create == null)
                {
                    Debug.LogError("[AudioSetup] AudioMixerController 缺少静态方法 " +
                                   "CreateMixerControllerAtPath(string)，已中止（未生成 .mixer）。");
                    return false;
                }

                create.Invoke(null, new object[] { MixerAssetPath });
                AssetDatabase.SaveAssets();
                controller = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
                if (controller == null)
                {
                    Debug.LogError($"[AudioSetup] CreateMixerControllerAtPath 未在「{MixerAssetPath}」生成资产。");
                    return false;
                }
            }

            var masterProperty = controllerType.GetProperty("masterGroup",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (masterProperty == null)
            {
                Debug.LogError("[AudioSetup] AudioMixerController 缺少属性 masterGroup，已中止。");
                return false;
            }

            Object master = masterProperty.GetValue(controller) as Object;
            if (master == null)
            {
                Debug.LogError("[AudioSetup] mixer 的 masterGroup 为空，资产可能损坏，已中止。");
                return false;
            }

            Object musicGroup = FindOrCreateGroup(controller, controllerType, groupType, master, "Music");
            Object sfxGroup = FindOrCreateGroup(controller, controllerType, groupType, master, "SFX");
            if (musicGroup == null || sfxGroup == null) return false;

            bool musicExposed = EnsureExposedVolume(controller, controllerType, parameterPathType, musicGroup,
                MusicParamName, out var musicReason);
            bool sfxExposed = EnsureExposedVolume(controller, controllerType, parameterPathType, sfxGroup,
                SfxParamName, out var sfxReason);

            EditorUtility.SetDirty(controller as Object);
            AssetDatabase.SaveAssets();

            if (!musicExposed)
                Debug.LogError($"[AudioSetup] 暴露 {MusicParamName} 失败：{musicReason}");
            if (!sfxExposed)
                Debug.LogError($"[AudioSetup] 暴露 {SfxParamName} 失败：{sfxReason}");

            return musicExposed && sfxExposed;
        }

        private static Object FindOrCreateGroup(object controller, Type controllerType, Type groupType, Object master,
            string name)
        {
            var childrenProperty = groupType.GetProperty("children", AnyInstance);
            if (childrenProperty?.GetValue(master) is Object[] children)
            {
                foreach (var child in children)
                    if (child != null && child.name == name) return child;
            }
            else if (childrenProperty != null &&
                     childrenProperty.GetValue(master) is System.Collections.IEnumerable enumerable)
            {
                foreach (var child in enumerable)
                    if (child is Object obj && obj.name == name) return obj;
            }

            var createNewGroup = controllerType.GetMethod("CreateNewGroup", AnyInstance, null,
                new[] { typeof(string), typeof(bool) }, null);
            if (createNewGroup == null)
            {
                Debug.LogError("[AudioSetup] AudioMixerController 缺少 CreateNewGroup(string, bool)，已中止。");
                return null;
            }

            var group = createNewGroup.Invoke(controller, new object[] { name, true }) as Object;
            if (group == null)
            {
                Debug.LogError($"[AudioSetup] CreateNewGroup(\"{name}\") 返回空。");
                return null;
            }

            // CreateNewGroup 默认挂到 master 下；万一版本差异导致没挂上，显式补一次父子关系。
            if (childrenProperty?.GetValue(master) is Object[] after && !after.Any(c => c == group))
            {
                var addChild = controllerType.GetMethod("AddChildToParent", AnyInstance);
                addChild?.Invoke(controller, new object[] { group, master });
            }

            return group;
        }

        private static bool EnsureExposedVolume(object controller, Type controllerType, Type parameterPathType,
            Object group, string parameterName, out string reason)
        {
            reason = null;
            if (parameterPathType == null)
            {
                reason = "找不到 UnityEditor.Audio.AudioGroupParameterPath";
                return false;
            }

            var getVolumeGuid = group.GetType().GetMethod("GetGUIDForVolume", AnyInstance);
            if (getVolumeGuid == null)
            {
                reason = $"[{group.name}] 缺少 GetGUIDForVolume()";
                return false;
            }

            object guid = getVolumeGuid.Invoke(group, null);
            if (guid == null)
            {
                reason = $"[{group.name}] GetGUIDForVolume() 返回空";
                return false;
            }

            var exposedProperty = controllerType.GetProperty("exposedParameters", AnyInstance);
            if (exposedProperty == null)
            {
                reason = "缺少 exposedParameters 属性";
                return false;
            }

            var existing = exposedProperty.GetValue(controller) as Array;
            if (existing != null)
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    object entry = existing.GetValue(i);
                    if (!GuidEquals(entry, guid)) continue;
                    if (!Equals(ReadName(entry), parameterName))
                    {
                        existing.SetValue(WithName(entry, parameterName), i);
                        exposedProperty.SetValue(controller, existing);
                    }
                }

                // 资产这是唯一判定处：按 name + binding GUID 读回，不再用 AudioMixer.SetFloat 猜。
                if (FindExposed(existing, parameterName, guid)) return true;
            }

            var pathConstructor = parameterPathType.GetConstructor(AnyInstance, null,
                new[] { group.GetType(), guid.GetType() }, null);
            if (pathConstructor == null)
            {
                reason = "AudioGroupParameterPath 缺少 (group, guid) 构造函数";
                return false;
            }

            var addExposed = controllerType.GetMethod("AddExposedParameter", AnyInstance);
            if (addExposed == null)
            {
                reason = "缺少 AddExposedParameter(AudioParameterPath)";
                return false;
            }

            addExposed.Invoke(controller, new[] { pathConstructor.Invoke(new[] { group, guid }) });

            var after = exposedProperty.GetValue(controller) as Array;
            if (after == null)
            {
                reason = "AddExposedParameter 后 exposedParameters 仍为空";
                return false;
            }

            for (int i = 0; i < after.Length; i++)
            {
                object entry = after.GetValue(i);
                if (!GuidEquals(entry, guid)) continue;
                after.SetValue(WithName(entry, parameterName), i);
                break;
            }

            exposedProperty.SetValue(controller, after);

            if (FindExposed(after, parameterName, guid)) return true;

            reason = $"exposedParameters 里没有 name=\"{parameterName}\" 且 binding GUID 匹配的条目";
            return false;
        }

        /// <summary>在 exposedParameters 数组里按 name + binding GUID 找条目。只读。</summary>
        private static bool FindExposed(Array entries, string parameterName, object guid)
        {
            if (entries == null) return false;
            for (int i = 0; i < entries.Length; i++)
            {
                object entry = entries.GetValue(i);
                if (entry == null) continue;
                if (!string.Equals(ReadName(entry), parameterName, StringComparison.Ordinal)) continue;
                if (GuidEquals(entry, guid)) return true;
            }

            return false;
        }

        private static bool GuidEquals(object entry, object guid)
        {
            var field = entry.GetType().GetField("guid", AnyInstance);
            return field != null && Equals(field.GetValue(entry), guid);
        }

        private static string ReadName(object entry) =>
            entry.GetType().GetField("name", AnyInstance)?.GetValue(entry) as string;

        private static object WithName(object entry, string name)
        {
            var field = entry.GetType().GetField("name", AnyInstance);
            field?.SetValue(entry, name);
            return entry;
        }

        // ------------------------------------------------------------------ 工具

        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder)) return;

            var parts = folder.Split('/');
            var current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                var next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static void GameLogWarn(string message) =>
            ExpeditionAnew.Data.GameLog.WarnAlways(ExpeditionAnew.Data.LogCategory.UI, message);
    }
}
