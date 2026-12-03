using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using ExpeditionAnew.Data;
#endif

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 编辑器专用布局探针总开关：一次性显示/隐藏场景里所有名为 <c>Debug Placeholders</c> 的节点。
    /// 只在 Editor 编译，Player 构建里整体消失，因此没有任何运行时查找或 Tick 开销。
    /// </summary>
#if UNITY_EDITOR
    public static class DevOverlayToggle
    {
        public const string ParentName = "Debug Placeholders";

        public static bool Visible { get; private set; }

        [MenuItem("Tools/Debug/Show Layout Placeholders", false, 100)]
        public static void Show()
        {
            int count = SetAll(true);
            GameLog.Ui("[DevOverlayToggle] shown " + count + " '" + ParentName + "' node(s)");
        }

        [MenuItem("Tools/Debug/Hide Layout Placeholders", false, 101)]
        public static void Hide()
        {
            int count = SetAll(false);
            GameLog.Ui("[DevOverlayToggle] hidden " + count + " '" + ParentName + "' node(s)");
        }

        [MenuItem("Tools/Debug/Toggle Layout Placeholders", false, 102)]
        public static void Toggle()
        {
            int count = SetAll(!Visible);
            GameLog.Ui("[DevOverlayToggle] toggled to " + (!Visible) + " (" + count + " node(s))");
        }

        /// <summary>把所有探针父节点切到指定可见性，返回命中的节点数量。</summary>
        public static int SetAll(bool visible)
        {
            int count = 0;
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                if (t == null || t.name != ParentName) continue;
                if (t.gameObject.activeSelf == visible) { count++; continue; }
                t.gameObject.SetActive(visible);
                EditorUtility.SetDirty(t.gameObject);
                count++;
            }

            Visible = visible;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (scene.IsValid() && scene.isLoaded) EditorSceneManager.MarkSceneDirty(scene);
            return count;
        }
    }
#endif
}
