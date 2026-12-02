using System;
using System.Collections.Generic;
using ExpeditionAnew.UI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ExpeditionAnew.EditorTools
{
    /// <summary>
    /// <see cref="SpriteFrameAnimator"/> 的一次性填充工具：把一条 Aseprite 资产（<c>.aseprite</c>）
    /// 产出的全部 Sprite 子资产按帧号顺序写入被选中的 <see cref="SpriteAnimationData"/>。
    ///
    /// 只读资产、只在点按钮时改序列化数据，不自动改场景。
    /// 帧顺序按 <see cref="SpriteFrameMath.TryParseFrameIndex"/> 的数字升序，
    /// 因为字符串排序会把 <c>Frame_10</c> 排到 <c>Frame_2</c> 前面。
    /// </summary>
    [CustomEditor(typeof(SpriteFrameAnimator), true)]
    public sealed class SpriteFrameAnimatorEditor : Editor
    {
        private int selectedAnimationIndex;

        private Object assetToImport;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("从 Aseprite 资产填充帧", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "拖一个 .aseprite 资产进来，点按钮把它的 Sprite 子资产按帧号数字顺序写进下方选中的动画。\n" +
                "同时回填 canvasSize（读取 AsepriteImporter 的 canvasSize；读不到就保持当前值）。",
                MessageType.Info);

            assetToImport = EditorGUILayout.ObjectField("Aseprite 资产", assetToImport, typeof(Object), false);
            if (assetToImport == null || !DrawAnimationPicker())
            {
                return;
            }

            if (!GUILayout.Button("从 Aseprite 资产填充帧"))
            {
                return;
            }

            string path = AssetDatabase.GetAssetPath(assetToImport);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".aseprite", StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogError($"[SpriteFrameAnimatorEditor] 「{path}」不是 .aseprite 资产。", target);
                return;
            }

            Sprite[] frames = SpriteFrameImportUtility.LoadFramesInOrder(path);
            if (frames.Length == 0)
            {
                Debug.LogError(
                    $"[SpriteFrameAnimatorEditor]「{path}」没有任何 Sprite 子资产。" +
                    "确认 AsepriteImporter 的 import 模式是 Animated Sprite，且导入已完成。", target);
                return;
            }

            Vector2Int canvasSize = SpriteFrameImportUtility.ReadCanvasSize(path);

            Undo.RecordObject(target, "填充 Sprite3D 帧");
            Apply(target, selectedAnimationIndex, frames, canvasSize);
            EditorUtility.SetDirty(target);
        }

        private bool DrawAnimationPicker()
        {
            var serialized = new SerializedObject(target);
            SerializedProperty array = serialized.FindProperty("animations");
            if (array == null || array.arraySize == 0)
            {
                EditorGUILayout.HelpBox("先在上面的 animations 里加一条动画。", MessageType.Warning);
                return false;
            }

            var labels = new string[array.arraySize];
            for (int i = 0; i < array.arraySize; i++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(i);
                SerializedProperty nameProperty = element.FindPropertyRelative("name");
                string label = nameProperty != null ? nameProperty.stringValue : null;
                labels[i] = string.IsNullOrEmpty(label) ? $"（未命名 #{i}）" : $"{label} #{i}";
            }

            selectedAnimationIndex = Mathf.Clamp(selectedAnimationIndex, 0, labels.Length - 1);
            selectedAnimationIndex = EditorGUILayout.Popup("目标动画", selectedAnimationIndex, labels);
            return true;
        }

        private static void Apply(
            Object target, int animationIndex, Sprite[] frames, Vector2Int canvasSize)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty array = serialized.FindProperty("animations");
            SerializedProperty element = array.GetArrayElementAtIndex(animationIndex);

            SerializedProperty framesProperty = element.FindPropertyRelative("frames");
            framesProperty.arraySize = frames.Length;
            for (int i = 0; i < frames.Length; i++)
            {
                framesProperty.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
            }

            // 帧数变了，旧的逐帧时长必然对不上；清零比留一组错位的数字安全。
            SerializedProperty durations = element.FindPropertyRelative("frameDurations");
            if (durations != null)
            {
                durations.arraySize = 0;
            }

            if (canvasSize.x > 0 && canvasSize.y > 0)
            {
                SerializedProperty canvas = serialized.FindProperty("canvasSize");
                if (canvas != null)
                {
                    canvas.vector2Value = new Vector2(canvasSize.x, canvasSize.y);
                }
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[SpriteFrameAnimatorEditor] 写入 {frames.Length} 帧" +
                      (canvasSize.x > 0 ? $"，canvasSize = {canvasSize.x}×{canvasSize.y}" : "，canvasSize 未读取到，保持原值"), target);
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
    }
}
