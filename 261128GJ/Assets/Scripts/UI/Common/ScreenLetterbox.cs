using ExpeditionAnew.Core;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 把整屏画面锁死在单一导出比例（默认 1280×2772，竖屏 9:19.5）：
    /// 等比 contain、居中、剩余区域留黑，绝不拉伸。
    ///
    /// 只做两件事：写 <see cref="Camera.rect"/> 与改写两个全屏 UI 根节点（Pages / Overlays）
    /// 的 stretch 锚点。两个根节点都在同一个 ScreenSpaceOverlay Canvas 下，CanvasScaler 为
    /// Expand 430×932（与目标比例几乎相同），因此把它们的锚点收窄到该归一化矩形后，
    /// 逻辑设计区就是稳定的 430×932，等比缩放、不产生形变。
    ///
    /// 不构造任何对象、不碰材质、不接任何 UI 动画系统；纯运行时组件（无 ExecuteAlways），
    /// 以免编辑器里反复加载场景时写脏 Scene。场景挂载与相机接线由 Unity 侧完成。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenLetterbox : MonoBehaviour
    {
        [Tooltip("用于写 rect 的渲染相机；通常为 GameCamera。留空则报警并跳过相机侧取景。")]
        [SerializeField] private Camera renderCamera;

        [Tooltip("需要收窄到取景矩形的全屏 UI 根节点；通常为 Canvas 下的 Pages 与 Overlays。")]
        [SerializeField] private RectTransform[] viewportRoots;

        [Tooltip("锁定导出宽（竖屏 9:19.5 的 1280 边）。")]
        [SerializeField] private float targetWidth = 1280f;

        [Tooltip("锁定导出高（竖屏 9:19.5 的 2772 边）。")]
        [SerializeField] private float targetHeight = 2772f;

        private int lastScreenWidth;
        private int lastScreenHeight;
        private float lastTargetWidth;
        private float lastTargetHeight;
        private Camera lastRenderCamera;
        private RectTransform[] lastViewportRoots;
        private int lastViewportRootCount;

        private void Start()
        {
            Apply();
        }

        private void Update()
        {
            bool dirty = false;

            if (Screen.width != lastScreenWidth ||
                Screen.height != lastScreenHeight ||
                targetWidth != lastTargetWidth ||
                targetHeight != lastTargetHeight)
            {
                dirty = true;
            }

            // 引用被运行时重新注入时（不深比较内容）也重算一次。
            if (!ReferenceEquals(renderCamera, lastRenderCamera) ||
                !ReferenceEquals(viewportRoots, lastViewportRoots) ||
                RootCount(viewportRoots) != lastViewportRootCount)
            {
                dirty = true;
            }

            if (dirty)
            {
                Apply();
            }
        }

        /// <summary>强制按当前屏幕与目标比例重算并应用一次。</summary>
        public void Refresh()
        {
            Apply();
        }

        private void Apply()
        {
            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            lastTargetWidth = targetWidth;
            lastTargetHeight = targetHeight;
            lastRenderCamera = renderCamera;
            lastViewportRoots = viewportRoots;
            lastViewportRootCount = RootCount(viewportRoots);

            NormalizedRect rect = ScreenFitMath.ComputeContainRect(
                Screen.width, Screen.height, targetWidth, targetHeight);

            if (renderCamera == null)
            {
                Debug.LogError("[ScreenLetterbox] renderCamera is not assigned; skipping camera letterbox.");
            }
            else
            {
                renderCamera.rect = new Rect(rect.XMin, rect.YMin, rect.Width, rect.Height);
            }

            if (viewportRoots == null)
            {
                Debug.LogError("[ScreenLetterbox] viewportRoots is null; skipping UI letterbox.");
                return;
            }

            for (int i = 0; i < viewportRoots.Length; i++)
            {
                RectTransform root = viewportRoots[i];
                if (root == null)
                {
                    Debug.LogError(
                        $"[ScreenLetterbox] viewportRoots[{i}] is null; skipping that viewport root.");
                    continue;
                }

                root.anchorMin = new Vector2(rect.XMin, rect.YMin);
                root.anchorMax = new Vector2(rect.XMax, rect.YMax);
                root.offsetMin = Vector2.zero;
                root.offsetMax = Vector2.zero;
            }
        }

        private static int RootCount(RectTransform[] roots) => roots == null ? -1 : roots.Length;
    }
}
