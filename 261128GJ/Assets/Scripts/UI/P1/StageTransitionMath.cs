using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 关卡进度块的**可视状态**。只在 <c>Apply</c> 时迁移，<c>Update</c> 只负责插值。
    /// </summary>
    public enum StageProgressVisualState
    {
        /// <summary>未开趟 / 整块隐藏。下一次显示走瞬时。</summary>
        Idle = 0,

        /// <summary>首次显示：状态一次性落地，不做过渡。</summary>
        Entering = 1,

        /// <summary>稳定态：无过渡进行中，只跑脉动/回弹。</summary>
        Settled = 2,

        /// <summary>相邻切关过渡中（旧格缩小、新格放大并回弹）。</summary>
        Transitioning = 3
    }

    /// <summary>
    /// 关卡进度过渡的全部纯计算：要不要过渡、缩放插值、回弹曲线。
    /// 刻意不碰 Unity 对象，便于 EditMode 直接断言。
    /// </summary>
    public static class StageTransitionMath
    {
        /// <summary>非当前关卡的缩放。</summary>
        public const float DefaultInactiveScale = 0.5f;

        /// <summary>当前关卡的缩放（用户把它做成 0.75 的样张，代码默认值与之对齐）。</summary>
        public const float DefaultActiveScale = 0.75f;

        /// <summary>分隔短线的缩放（永远小，不参与过渡）。</summary>
        public const float DefaultDashScale = 0.5f;

        /// <summary>切关过渡时长（秒）。</summary>
        public const float DefaultTransitionSeconds = 0.18f;

        /// <summary>新格回弹的过冲倍率（0.75 → 0.82 约 +9%）。</summary>
        public const float DefaultOvershootFactor = 1.09f;

        /// <summary>新格回弹时长（秒）。</summary>
        public const float DefaultOvershootSeconds = 0.22f;

        /// <summary>回弹曲线里「到达峰值」的时间点（0..1）。</summary>
        public const float OvershootPeakAt = 0.6f;

        /// <summary>
        /// 是否需要播放过渡动画。
        ///
        /// 规则（用户口径）：
        /// <list type="bullet">
        /// <item>没有旧状态（首次 Apply / 重新显示）→ **瞬时**。</item>
        /// <item>大关（depth）变化 → **瞬时**（整排标签都要换前缀，插值没有意义）。</item>
        /// <item>目标格移动 |Δ| ≤ 1 且不是原地 → **过渡**。</item>
        /// <item>其余（跨越 ≥2 格、索引非法）→ **瞬时**。</item>
        /// </list>
        /// </summary>
        public static bool ShouldTransition(int oldIndex, int newIndex, int oldDepth, int newDepth, bool hasOld)
        {
            if (!hasOld) return false;
            if (oldDepth != newDepth) return false;
            if (oldIndex < 0 || newIndex < 0) return false;
            if (oldIndex == newIndex) return false;
            return Mathf.Abs(newIndex - oldIndex) <= 1;
        }

        /// <summary>线性插值（<paramref name="t"/> 会被钳到 0..1）。</summary>
        public static float ScaleAt(float from, float to, float t) =>
            Mathf.Lerp(from, to, Mathf.Clamp01(t));

        /// <summary>缓出（<c>1-(1-t)²</c>）：起步快、收尾稳，适合 0.18s 的短过渡。</summary>
        public static float EaseOutQuad(float t)
        {
            float clamped = Mathf.Clamp01(t);
            float inv = 1f - clamped;
            return 1f - inv * inv;
        }

        /// <summary>
        /// 旧格的缩小插值：从 <paramref name="from"/> 收到 <paramref name="to"/>，缓出。
        /// </summary>
        public static float ShrinkScale(float from, float to, float t) =>
            ScaleAt(from, to, EaseOutQuad(t));

        /// <summary>
        /// 新格的放大 + 回弹：从 <paramref name="from"/> 升到 <paramref name="peak"/>
        /// （在主过渡时间内），再落回 <paramref name="settleTo"/>。
        ///
        /// <paramref name="t"/> 是 0..1 的整段进度；峰值出现在 <see cref="OvershootPeakAt"/>。
        /// 峰值必大于终值（回弹），t=1 时严格等于终值。
        /// </summary>
        public static float OvershootScale(float from, float peak, float settleTo, float t)
        {
            float clamped = Mathf.Clamp01(t);
            if (clamped <= 0f) return from;
            if (clamped >= 1f) return settleTo;

            if (clamped < OvershootPeakAt)
                return ScaleAt(from, peak, EaseOutQuad(clamped / OvershootPeakAt));

            float tail = (clamped - OvershootPeakAt) / (1f - OvershootPeakAt);
            return ScaleAt(peak, settleTo, Mathf.SmoothStep(0f, 1f, tail));
        }

        /// <summary>由基准缩放与过冲倍率算出峰值（保证峰值严格大于基准）。</summary>
        public static float PeakFor(float baseScale, float overshootFactor) =>
            baseScale * Mathf.Max(1f, overshootFactor);
    }
}
