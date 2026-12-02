using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using ExpeditionAnew.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExpeditionAnew.EditorTools
{
    /// <summary>
    /// <see cref="SpriteAnimationClip"/> 的填充工具，两种来源：
    /// <list type="bullet">
    /// <item>「按网格从贴图填充帧」：预导出的 256×256 等宽网格 PNG（Aseprite 官方导出）按
    ///       <c>Sprite.rect</c> 的阅读顺序（从左到右、从上到下）切片。不依赖切片名，
    ///       比名字排序可靠；同时尝试读同名 <c>.json</c> 的 <c>duration</c> 回填 fps。</item>
    /// <item>「从 Aseprite 资产填充帧」：把 <c>.aseprite</c> 产出的 Sprite 子资产按帧号数字顺序写入，
    ///       因为字符串排序会把 <c>Frame_10</c> 排到 <c>Frame_2</c> 前面。</item>
    /// </list>
    ///
    /// 只读资产、只在点按钮时改序列化数据，不自动改场景。
    /// </summary>
    [CustomEditor(typeof(SpriteAnimationClip), true)]
    public sealed class SpriteAnimationClipEditor : Editor
    {
        private Object assetToImport;
        private Texture2D gridTexture;
        private int gridColumns = 8;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("按网格从贴图填充帧", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "选中一张预导出的整张动画贴图，填「列数」，点按钮把它的 Sprite 子资产按从左到右、" +
                "从上到下的阅读顺序写进本 clip 的 frames。\n" +
                "顺序由 Sprite.rect 的实际位置决定（行号 × 列数 + 列号），不依赖切片名。" +
                "若贴图旁边有 Aseprite 导出的同名 .json，会按其中的 duration 回填 fps。",
                MessageType.Info);

            gridTexture = (Texture2D)EditorGUILayout.ObjectField("贴图", gridTexture, typeof(Texture2D), false);
            gridColumns = EditorGUILayout.IntField(
                new GUIContent("列数", "贴图横向的帧数。例如 2048×256 的 256×256 帧贴图是 8 列。"),
                Mathf.Max(1, gridColumns));

            using (new EditorGUI.DisabledScope(gridTexture == null))
            {
                if (GUILayout.Button(new GUIContent(
                        "按网格从贴图填充帧", "按 rect 阅读顺序切出全部 Sprite 帧并写入本 clip。")))
                {
                    FillFromGrid(gridTexture, Mathf.Max(1, gridColumns));
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("从 Aseprite 资产填充帧", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "拖一个 .aseprite 资产进来，点按钮把它的 Sprite 子资产按帧号数字顺序写进本 clip。",
                MessageType.Info);

            assetToImport = EditorGUILayout.ObjectField("Aseprite 资产", assetToImport, typeof(Object), false);

            using (new EditorGUI.DisabledScope(assetToImport == null))
            {
                if (GUILayout.Button(new GUIContent(
                        "从 Aseprite 资产填充帧", "按名字末尾数字的顺序写入本 clip。")))
                {
                    FillFromAseprite(assetToImport);
                }
            }
        }

        private void FillFromGrid(Texture2D texture, int columns)
        {
            string path = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogError($"[SpriteAnimationClipEditor] 贴图「{texture.name}」不是资产。", target);
                return;
            }

            SpriteFrameImportUtility.GridFrames grid =
                SpriteFrameImportUtility.LoadFramesFromTextureGrid(path, columns);

            if (grid.Frames.Length == 0)
            {
                Debug.LogError(
                    $"[SpriteAnimationClipEditor]「{path}」没有可用的 Sprite 子资产。" +
                    "确认贴图导入类型是 Sprite (2D and Image)，且已按网格切片。", target);
                return;
            }

            float fps = SpriteFrameImportUtility.ReadFpsFromSiblingJson(path, out float readFps)
                ? readFps
                : -1f;

            ApplyFrames(target, grid.Frames, fps);
        }

        private void FillFromAseprite(Object asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".aseprite", StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogError($"[SpriteAnimationClipEditor] 「{path}」不是 .aseprite 资产。", target);
                return;
            }

            Sprite[] frames = SpriteFrameImportUtility.LoadFramesInOrder(path);
            if (frames.Length == 0)
            {
                Debug.LogError(
                    $"[SpriteAnimationClipEditor]「{path}」没有任何 Sprite 子资产。" +
                    "确认 AsepriteImporter 的 import 模式是 Animated Sprite，且导入已完成。", target);
                return;
            }

            float fps = SpriteFrameImportUtility.ReadFpsFromSiblingJson(path, out float readFps)
                ? readFps
                : -1f;

            ApplyFrames(target, frames, fps);
        }

        /// <summary>
        /// 把帧写入 clip 的 <c>frames</c>。fps 为负表示「保持现有值」。
        /// </summary>
        internal static void ApplyFrames(Object clipObject, Sprite[] frames, float fps)
        {
            Undo.RecordObject(clipObject, "填充动画帧");

            var serialized = new SerializedObject(clipObject);

            SerializedProperty framesProperty = serialized.FindProperty("frames");
            framesProperty.arraySize = frames.Length;
            for (int i = 0; i < frames.Length; i++)
            {
                framesProperty.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
            }

            // 帧数变了，旧的逐帧时长必然对不上；清零比留一组错位的数字安全。
            SerializedProperty durations = serialized.FindProperty("frameDurations");
            if (durations != null)
            {
                durations.arraySize = 0;
            }

            SerializedProperty fpsProperty = serialized.FindProperty("fps");
            if (fpsProperty != null && fps > 0f && !float.IsInfinity(fps))
            {
                fpsProperty.floatValue = fps;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();

            SpriteAnimationClip clip = clipObject as SpriteAnimationClip;
            if (clip != null)
            {
                clip.Validate();
            }

            EditorUtility.SetDirty(clipObject);

            Debug.Log(
                $"[SpriteAnimationClipEditor] 写入 {frames.Length} 帧" +
                (fps > 0f ? $"，fps = {fps:0.##}" : "，fps 未读取到，保持原值"), clipObject);
        }
    }

    /// <summary>
    /// <see cref="SpriteFrameAnimator"/> 的 Inspector 辅助：只读地列出动画库里的 clip，
    /// 让「换了库 / 库里加了一条」在 Inspector 里一眼可见。不改任何数据。
    /// </summary>
    [CustomEditor(typeof(SpriteFrameAnimator), true)]
    public sealed class SpriteFrameAnimatorEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var animator = (SpriteFrameAnimator)target;
            SpriteAnimationLibrary library = animator.Library;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("动画库预览", EditorStyles.boldLabel);

            if (library == null)
            {
                EditorGUILayout.HelpBox("尚未绑定动画库。请新建 / 拖入一个 SpriteAnimationLibrary 资产。",
                    MessageType.Warning);
                return;
            }

            EditorGUILayout.LabelField("默认 clip", string.IsNullOrEmpty(library.defaultClipId)
                ? "（未设置）"
                : library.defaultClipId);

            if (library.clips == null || library.clips.Length == 0)
            {
                EditorGUILayout.HelpBox("动画库里还没有 clip。", MessageType.Warning);
                return;
            }

            for (int i = 0; i < library.clips.Length; i++)
            {
                SpriteAnimationClip clip = library.clips[i];
                if (clip == null)
                {
                    EditorGUILayout.LabelField($"#{i}", "（空引用）");
                    continue;
                }

                EditorGUILayout.LabelField(
                    $"#{i} {clip.id}",
                    $"{clip.FrameCount} 帧 / {clip.fps:0.##} fps / {(clip.loop ? "循环" : "单次")}");
            }
        }
    }

    /// <summary>
    /// 帧填充的纯逻辑部分：把「资产路径 → 帧数组」抽成可直接单测的静态方法，
    /// 不依赖 Inspector 状态。
    /// </summary>
    public static class SpriteFrameImportUtility
    {
        /// <summary>
        /// 取路径下全部 Sprite 子资产，按 <c>Frame_&lt;n&gt;</c> 的数字升序排序。
        /// 排序是稳定的：数字相同或都解析不出数字时按名字序。
        /// </summary>
        public static Sprite[] LoadFramesInOrder(string assetPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            if (all == null || all.Length == 0)
            {
                return Array.Empty<Sprite>();
            }

            var sprites = new List<Sprite>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Sprite sprite && sprite != null)
                {
                    sprites.Add(sprite);
                }
            }

            sprites.Sort((a, b) => SpriteFrameMath.SortCompare(a.name, b.name));
            return sprites.ToArray();
        }

        /// <summary>排序结果的帧号序列，供测试断言「Frame_2 在 Frame_10 之前」。</summary>
        public static int[] FrameIndicesInOrder(string assetPath)
        {
            Sprite[] frames = LoadFramesInOrder(assetPath);
            var indices = new int[frames.Length];
            for (int i = 0; i < frames.Length; i++)
            {
                indices[i] = SpriteFrameMath.TryParseFrameIndex(frames[i].name, out int index) ? index : -1;
            }

            return indices;
        }

        /// <summary>
        /// 按网格切出的帧序列，附带推导出的单帧尺寸。
        /// </summary>
        public readonly struct GridFrames
        {
            public GridFrames(Sprite[] frames, Vector2Int frameSize)
            {
                Frames = frames;
                FrameSize = frameSize;
            }

            public Sprite[] Frames { get; }

            public Vector2Int FrameSize { get; }
        }

        /// <summary>
        /// 从一张预导出的整张动画贴图里取出全部 Sprite 子资产，按阅读顺序（从左到右、
        /// 从上到下）排序。排序键是 <c>rect</c> 的实际位置，因此不受切片名
        /// （可能是 <c>xxx_0</c>、也可能完全无序号）影响。
        /// </summary>
        /// <param name="assetPath">贴图资产路径。</param>
        /// <param name="columns">贴图横向帧数；用于把「同一行」聚拢成连续下标。</param>
        public static GridFrames LoadFramesFromTextureGrid(string assetPath, int columns)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            if (all == null || all.Length == 0)
            {
                return new GridFrames(Array.Empty<Sprite>(), Vector2Int.zero);
            }

            var sprites = new List<Sprite>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Sprite sprite && sprite != null)
                {
                    sprites.Add(sprite);
                }
            }

            if (sprites.Count == 0)
            {
                return new GridFrames(Array.Empty<Sprite>(), Vector2Int.zero);
            }

            // 行高取第一帧的高度，作为「同一行」的判定粒度；网格贴图各帧尺寸一致。
            float rowHeight = Mathf.Max(1f, sprites[0].rect.height);
            int safeColumns = columns > 0 ? columns : 1;

            sprites.Sort((a, b) =>
            {
                int byIndex = LinearFrameIndex(a, rowHeight, safeColumns).CompareTo(
                    LinearFrameIndex(b, rowHeight, safeColumns));
                return byIndex != 0 ? byIndex : string.CompareOrdinal(a.name, b.name);
            });

            Sprite first = sprites[0];
            var frameSize = new Vector2Int(
                Mathf.RoundToInt(first.rect.width),
                Mathf.RoundToInt(first.rect.height));

            return new GridFrames(sprites.ToArray(), frameSize);
        }

        /// <summary>
        /// 阅读顺序下标：<c>row * columns + column</c>。
        /// <c>rect.y</c> 原点在贴图左下角，所以行号要从上往下数（<c>texture.height - yMax</c>）。
        /// </summary>
        private static int LinearFrameIndex(Sprite sprite, float rowHeight, int columns)
        {
            Rect rect = sprite.rect;
            int row = Mathf.RoundToInt((sprite.texture.height - rect.yMax) / rowHeight);
            int column = Mathf.RoundToInt(rect.x / Mathf.Max(1f, rect.width));
            return row * columns + column;
        }

        /// <summary>网格切图后的帧数，供测试断言 <c>2048×256</c> / 8 列 = 8 帧。</summary>
        public static int GridFrameCount(string assetPath, int columns) =>
            LoadFramesFromTextureGrid(assetPath, columns).Frames.Length;

        /// <summary>
        /// 从 <c>AsepriteImporter</c> 读 canvasSize。它只是回填便利项，
        /// 读不到（字段改名 / 非 Aseprite 资产）时返回 0 让调用方保持原值。
        /// </summary>
        public static Vector2Int ReadCanvasSize(string assetPath)
        {
            try
            {
                AssetImporter importer = AssetImporter.GetAtPath(assetPath);
                if (importer == null)
                {
                    return Vector2Int.zero;
                }

                var serialized = new SerializedObject(importer);
                SerializedProperty canvas = serialized.FindProperty("m_CanvasSize");
                if (canvas == null || canvas.propertyType != SerializedPropertyType.Vector2Int)
                {
                    return Vector2Int.zero;
                }

                return canvas.vector2IntValue;
            }
            catch (Exception)
            {
                return Vector2Int.zero;
            }
        }

        private static readonly Regex DurationPattern =
            new Regex("\"duration\"\\s*:\\s*(\\d+(?:\\.\\d+)?)", RegexOptions.Compiled);

        /// <summary>
        /// 读 Aseprite 导出的同名 <c>.json</c> 里第一帧的 <c>duration</c>（毫秒），换算成 fps。
        /// 读不到（无 json / 无 duration / 0 值）返回 false，调用方保持现有 fps。
        /// </summary>
        public static bool ReadFpsFromSiblingJson(string assetPath, out float fps)
        {
            fps = 0f;

            if (string.IsNullOrEmpty(assetPath))
            {
                return false;
            }

            string jsonPath = Path.ChangeExtension(assetPath, ".json");
            if (!File.Exists(jsonPath))
            {
                return false;
            }

            string text;
            try
            {
                text = File.ReadAllText(jsonPath);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }

            Match match = DurationPattern.Match(text);
            if (!match.Success)
            {
                return false;
            }

            if (!float.TryParse(match.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture,
                    out float milliseconds) || !(milliseconds > 0f))
            {
                return false;
            }

            fps = 1000f / milliseconds;
            return fps > 0f && !float.IsInfinity(fps);
        }
    }
}
