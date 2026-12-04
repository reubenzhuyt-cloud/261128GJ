using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 侧拉栏的纯几何与手势判定。与场景、射线、uGUI 生命周期无关，可在 EditMode 直接单测。
    ///
    /// 坐标约定：<c>RightPanel</c> 的 anchor/pivot 都是 <c>(1, 0.5)</c>，因此
    /// <c>anchoredPosition.x = 0</c> 表示「右边缘贴住父级右边缘」（完全展开），
    /// x 越大越往右滑出屏幕（收起）。
    /// </summary>
    public static class DrawerMath
    {
        /// <summary>展开时的横向位置。</summary>
        public const float OpenX = 0f;

        /// <summary>
        /// 收起时的横向位置：整块向右滑出，只在左边缘留下 <paramref name="peekPixels"/> 像素的把手。
        /// 宽度读不到（还没布局）时按展开处理，避免第一帧把面板甩到屏幕外。
        /// </summary>
        public static float ClosedX(float width, float peekPixels)
        {
            if (width <= 0f) return OpenX;
            return Mathf.Max(0f, width - Mathf.Max(0f, peekPixels));
        }

        /// <summary>
        /// 松手后应该停在哪个状态。
        /// 手指向右划（<paramref name="deltaX"/> &gt; 0）把面板往屏幕外推 → 收起；
        /// 向左划 → 展开；位移没超过 <paramref name="thresholdFraction"/> × 宽度 → 回弹到当前状态。
        /// </summary>
        public static bool DecideTarget(float deltaX, float width, float thresholdFraction, bool isOpen)
        {
            if (width <= 0f) return isOpen;

            float threshold = Mathf.Abs(width) * Mathf.Max(0f, thresholdFraction);
            if (Mathf.Abs(deltaX) <= threshold) return isOpen;

            // 向右划 = 收起，向左划 = 展开。
            return deltaX < 0f;
        }
    }
}
