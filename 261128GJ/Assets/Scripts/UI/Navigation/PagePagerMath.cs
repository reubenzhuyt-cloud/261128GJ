using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 分页手势的纯函数判定，与场景、射线、uGUI 生命周期无关，可在 EditMode 直接单测。
    ///
    /// 纵向手势归谁，取决于**命中的 ScrollRect 现在还能不能滚**：P2 的页根就是纵向
    /// ScrollRect，页内卡片又各有裸 Graphic，所以「命中任意 Graphic 就判成无主」会让
    /// 纵向拖拽既没交给 ScrollRect、pager 也不消费 —— 用户看到的就是「P2 上下滑动没反应」。
    /// 这里只回答「这个 ScrollRect 值不值得收下这次纵向手势」，射线与让路仍在 PagePager。
    ///
    /// 归一化坐标沿用 uGUI 的纵向约定：<c>1 = 顶部</c>，<c>0 = 底部</c>。
    /// 手指位移沿用屏幕坐标：<c>dragDeltaY &gt; 0 = 手指向上</c>（内容向上滚，露出下方内容）。
    /// </summary>
    public static class PagePagerMath
    {
        /// <summary>像素容差。避免 0.3px 的布局误差把可滚页判成不可滚。</summary>
        public const float PixelEpsilon = 0.5f;

        /// <summary>归一化容差：贴近 0 / 1 时视为已经到底 / 到顶。</summary>
        public const float NormalizedEpsilon = 0.0005f;

        /// <summary>
        /// 内容是否比视口高（也就是这个 ScrollRect 有东西可滚）。
        /// 尺寸读不到（未接 content、还没布局）按「可滚」处理：宁可让 ScrollRect 收下，
        /// 也不要因为读不到高度就把一次纵向手势判死。
        /// </summary>
        public static bool IsScrollable(float contentHeight, float viewportHeight)
        {
            if (contentHeight <= 0f || viewportHeight <= 0f) return true;
            return contentHeight > viewportHeight + PixelEpsilon;
        }

        /// <summary>
        /// 当前归一化位置是否还能沿这次拖拽方向继续滚。
        /// 手指向上（<paramref name="dragDeltaY"/> &gt; 0）会消耗归一化值，因此必须仍有大于 0 的余量；
        /// 手指向下同理必须仍有小于 1 的余量。
        /// </summary>
        public static bool HasRoomToward(float currentNormalized, float dragDeltaY)
        {
            float normalized = Mathf.Clamp01(currentNormalized);
            if (dragDeltaY > PixelEpsilon) return normalized > NormalizedEpsilon;
            if (dragDeltaY < -PixelEpsilon) return normalized < 1f - NormalizedEpsilon;
            return true;
        }

        /// <summary>
        /// 这次纵向手势该不该交给 ScrollRect。
        /// </summary>
        /// <param name="hasScrollRect">命中链上是否找到了 ScrollRect。</param>
        /// <param name="contentHeight">ScrollRect 内容的实际高度。</param>
        /// <param name="viewportHeight">ScrollRect 视口的实际高度。</param>
        /// <param name="currentNormalized">当前纵向归一化位置（1 = 顶部，0 = 底部）。</param>
        /// <param name="dragDeltaY">手指纵向位移（正 = 手指向上）。</param>
        /// <param name="elastic">该 ScrollRect 是否弹性移动。弹性模式下越界回弹本身就是有效反馈，一律收下。</param>
        public static bool ShouldScrollTakeVertical(
            bool hasScrollRect,
            float contentHeight,
            float viewportHeight,
            float currentNormalized = 0.5f,
            float dragDeltaY = 0f,
            bool elastic = true)
        {
            if (!hasScrollRect) return false;

            // 内容矮于视口：收下也没有东西能移动，不该由它吞掉这次纵向手势。
            if (!IsScrollable(contentHeight, viewportHeight)) return false;

            // 弹性模式：即使已经贴边，越界回弹仍要 ScrollRect 来表现，中途撒手会僵住。
            if (elastic) return true;

            return HasRoomToward(currentNormalized, dragDeltaY);
        }

        /// <summary>
        /// 这次横向手势该不该交给 ScrollRect（嵌套横向 pager / 卡片条）。
        /// 与纵向相反：尺寸未知时**保守地不让**（返回 false）。
        /// 横向手势是翻页的唯一入口，判成「可滚」就等于吞掉整次翻页；
        /// 而纵向还有 ScrollRect 自己接得住，判错只是少滚一点。取舍见
        /// <see cref="ShouldScrollTakeVertical"/> 的注释。
        /// </summary>
        public static bool ShouldScrollTakeHorizontal(bool hasScrollRect, float contentWidth, float viewportWidth)
        {
            if (!hasScrollRect) return false;
            if (contentWidth <= 0f || viewportWidth <= 0f) return false;
            return contentWidth > viewportWidth + PixelEpsilon;
        }
    }
}
