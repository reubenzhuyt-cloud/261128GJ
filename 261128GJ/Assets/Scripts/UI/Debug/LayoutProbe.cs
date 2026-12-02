using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 调试专用总开关：关掉它，所有 <see cref="LayoutProbe"/> 的填充、描边与尺寸文字同时隐藏。
    /// 非编辑器构建默认整体关闭，只有定义 DEBUG_LAYOUT 才会编进 Player。
    /// </summary>
    public static class DevOnlyLayout
    {
        /// <summary>运行期总开关（默认开；场景里放置的探针父节点本身也是关闭的）。</summary>
        public static bool Enabled = true;

        public static bool ShouldShow
        {
            get
            {
#if UNITY_EDITOR || DEBUG_LAYOUT
                return Enabled;
#else
                return false;
#endif
            }
        }
    }

    /// <summary>
    /// 空占位探针：把自身 RectTransform 的实时像素尺寸写成「宽x高」，配半透明填充与描边，
    /// 用于目测布局跨度。纯表现，禁止交互（raycastTarget 全关），不读写任何存档。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class LayoutProbe : MonoBehaviour
    {
        [SerializeField] private Image fill;
        [SerializeField] private Outline border;
        [SerializeField] private Text sizeLabel;

        private RectTransform rect;
        private Vector2 lastSize = new Vector2(float.NaN, float.NaN);
        private bool applied;

        private RectTransform Rect => rect ? rect : rect = (RectTransform)transform;

        private void OnEnable()
        {
            lastSize = new Vector2(float.NaN, float.NaN);
            Apply();
        }

        private void LateUpdate()
        {
            Vector2 size = Rect.rect.size;
            if (Mathf.Approximately(size.x, lastSize.x) && Mathf.Approximately(size.y, lastSize.y)) return;
            Apply();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (!isActiveAndEnabled) return;
            lastSize = new Vector2(float.NaN, float.NaN);
        }

        private void Apply()
        {
            bool show = DevOnlyLayout.ShouldShow;
            Vector2 size = Rect.rect.size;
            lastSize = size;

            if (fill)
            {
                fill.enabled = show;
                fill.raycastTarget = false;
            }
            if (border) border.enabled = show;
            if (sizeLabel)
            {
                sizeLabel.enabled = show;
                sizeLabel.raycastTarget = false;
                if (show)
                {
                    sizeLabel.text = Mathf.RoundToInt(size.x) + "x" + Mathf.RoundToInt(size.y);
                    applied = true;
                }
            }
        }

        /// <summary>给构建工具用：把三个表现引用一次性接好。</summary>
        public void Bind(Image fillImage, Outline outline, Text label)
        {
            fill = fillImage;
            border = outline;
            sizeLabel = label;
            applied = false;
        }

        /// <summary>是否已至少写过一次文字（自检用）。</summary>
        public bool HasApplied => applied;
    }
}
