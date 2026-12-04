namespace ExpeditionAnew.Core
{
    /// <summary>
    /// 归一化屏幕矩形（0..1 视口坐标）。只描述比例位置，不含任何像素单位，
    /// 供取景与 UI 根节点约束共用。构造时先把非法值（NaN / 无穷）归零、再各自
    /// 钳到 [0,1]，最后保证 max ≥ min，因此读到的实例永远满足 <c>0..1</c> 契约。
    /// </summary>
    public readonly struct NormalizedRect
    {
        public readonly float XMin;
        public readonly float YMin;
        public readonly float XMax;
        public readonly float YMax;

        public NormalizedRect(float xMin, float yMin, float xMax, float yMax)
        {
            XMin = Clamp01(xMin);
            YMin = Clamp01(yMin);
            XMax = Clamp01(xMax);
            YMax = Clamp01(yMax);

            if (XMax < XMin) XMax = XMin;
            if (YMax < YMin) YMax = YMin;
        }

        /// <summary>全屏视口 (0,0)-(1,1)。</summary>
        public static NormalizedRect Full => new NormalizedRect(0f, 0f, 1f, 1f);

        public float Width => XMax - XMin;

        public float Height => YMax - YMin;

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            if (value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }

        public override string ToString() =>
            $"({XMin:0.#####}, {YMin:0.#####})-({XMax:0.#####}, {YMax:0.#####})";
    }

    /// <summary>
    /// 单一导出比例（1280×2772，竖屏 9:19.5）的等比 contain 取景计算。
    /// 只做纯数学，不依赖 UnityEngine，EditMode 可直接断言。
    ///
    /// 约定：永远「等比、居中、最大填充」，绝不拉伸。屏幕比目标宽时左右留黑（pillarbox），
    /// 比目标窄时上下留黑（letterbox），相等则满屏。
    /// </summary>
    public static class ScreenFitMath
    {
        /// <summary>
        /// 按 contain 规则求出应渲染的目标宽高比在屏幕上的归一化视口。
        /// 任一输入非正 / 非法时返回全屏 <see cref="NormalizedRect.Full"/>。
        /// </summary>
        /// <param name="screenWidth">实际屏幕宽（像素或任意一致单位）。</param>
        /// <param name="screenHeight">实际屏幕高（同单位）。</param>
        /// <param name="targetWidth">锁定目标宽（同单位族，仅用比值）。</param>
        /// <param name="targetHeight">锁定目标高。</param>
        public static NormalizedRect ComputeContainRect(
            float screenWidth, float screenHeight, float targetWidth, float targetHeight)
        {
            if (!IsPositiveFinite(screenWidth) || !IsPositiveFinite(screenHeight) ||
                !IsPositiveFinite(targetWidth) || !IsPositiveFinite(targetHeight))
            {
                return NormalizedRect.Full;
            }

            double screenAspect = (double)screenWidth / screenHeight;
            double targetAspect = (double)targetWidth / targetHeight;
            double scale = screenAspect / targetAspect;

            if (scale > 1.0)
            {
                // 屏幕更宽：占满高度，左右留黑。
                float half = (float)((1.0 - 1.0 / scale) * 0.5);
                return new NormalizedRect(half, 0f, 1f - half, 1f);
            }

            if (scale < 1.0)
            {
                // 屏幕更高：占满宽度，上下留黑。
                float half = (float)((1.0 - scale) * 0.5);
                return new NormalizedRect(0f, half, 1f, 1f - half);
            }

            return NormalizedRect.Full;
        }

        private static bool IsPositiveFinite(float value) =>
            value > 0f && !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
