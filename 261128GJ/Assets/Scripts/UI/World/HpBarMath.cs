using System.Globalization;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 血条的全部纯计算：颜色分段、延迟条追及、数字格式。刻意不碰任何 Unity 对象，
    /// 便于在 EditMode 里直接断言，也让 <see cref="BattleStageView"/> 只剩「把结果写进场景节点」。
    ///
    /// 分段只用两个断点（行业惯例，三档以上会变噪声）：
    /// <list type="bullet">
    /// <item>ratio &gt; 0.50 → 绿</item>
    /// <item>0.25 &lt; ratio &lt;= 0.50 → 黄</item>
    /// <item>ratio &lt;= 0.25 → 红</item>
    /// </list>
    /// </summary>
    public static class HpBarMath
    {
        /// <summary>绿色段下限（不含）。</summary>
        public const float HealthyThreshold = 0.50f;

        /// <summary>红色段上限（含）。</summary>
        public const float CriticalThreshold = 0.25f;

        /// <summary>受伤后延迟条停留时间：这段时间里 trail 不动，之后才开始追平。</summary>
        public const float TrailHoldSeconds = 0.5f;

        /// <summary>延迟条追平的速度刻度（每秒收敛的比例），0.55 约等于 0.3–0.6s 的缓出。</summary>
        public const float TrailCatchUpSpeed = 6f;

        /// <summary>把血量换算成 0..1；<paramref name="max"/> 非法时视为满血。</summary>
        public static float Ratio(int current, int max)
        {
            if (max <= 0) return 1f;
            if (current <= 0) return 0f;
            if (current >= max) return 1f;
            return current / (float)max;
        }

        /// <summary>分段颜色：&gt;50% 绿、25–50% 黄、&lt;=25% 红。</summary>
        public static Color ColorForRatio(float ratio, Color healthy, Color caution, Color critical)
        {
            if (ratio <= CriticalThreshold) return critical;
            if (ratio <= HealthyThreshold) return caution;
            return healthy;
        }

        /// <summary>低血（&lt;=25%）才脉动；回到阈值以上立即停止。</summary>
        public static bool ShouldPulse(float ratio) => ratio <= CriticalThreshold;

        /// <summary>
        /// 延迟条的幽灵值推进。
        ///
        /// 规则（对齐业界 ghost bar 行为）：
        /// <list type="bullet">
        /// <item>trail &lt;= target（回血 / 首次对齐）→ **立即**跟上，不保留延迟。</item>
        /// <item>trail &gt; target（掉血）→ 先冻结 <see cref="TrailHoldSeconds"/>，之后指数收敛。</item>
        /// </list>
        /// 连续受击不会重置已有的 trail：只要 trail 仍高于新 target，它就继续停在原处，
        /// 因此「几次快攻」会累积成一块更大的浅色区，而不是每击都从上一格重新起跳。
        ///
        /// **注意**：这个值只驱动浅色层的**亮度衰减**，不再直接决定它的宽度 ——
        /// 渲染层（`BattleStageView.WriteTrail`）让浅色段恒为满宽，只要没满血就可见。
        /// </summary>
        /// <param name="trail">上一帧的幽灵值（0..1）。</param>
        /// <param name="target">真实血量比例（0..1）。</param>
        /// <param name="deltaSeconds">本帧时长。</param>
        /// <param name="holdElapsed">当前这一轮掉血已经冻结了多久；被本函数推进。</param>
        public static float TrailStep(float trail, float target, float deltaSeconds, ref float holdElapsed)
        {
            if (trail <= target)
            {
                holdElapsed = 0f;
                return target;
            }

            if (holdElapsed < TrailHoldSeconds)
            {
                holdElapsed += Mathf.Max(0f, deltaSeconds);
                return trail;
            }

            // 指数收敛：越接近目标越慢，和 cubic-bezier 缓出观感一致且无需曲线资产。
            float t = 1f - Mathf.Exp(-TrailCatchUpSpeed * Mathf.Max(0f, deltaSeconds));
            float next = Mathf.Lerp(trail, target, t);
            if (next - target < 0.001f) return target;
            return next;
        }

        /// <summary>满血时 trail 与 fill 重合，直接隐藏以免出现杂边。</summary>
        public static bool ShouldShowTrail(float trail, float fill) => trail > fill + 0.001f;

        /// <summary>
        /// 延迟条是否必须可见：**只要血条没满就必须可见**（这是「丢了血」的持续可读信号），
        /// 与幽灵值是否已追平无关。满血（缺口 &lt; <paramref name="epsilon"/>）才隐藏，避免与填充重合出现杂边。
        /// </summary>
        public static bool TrailVisibleFor(float ratio, float epsilon = 0.01f) => ratio < 1f - epsilon;

        /// <summary>数字文案：<c>182/240</c>。负数与过量伤害都钳到 0，current 不超过 max。</summary>
        public static string Text(int current, int max)
        {
            int safeMax = Mathf.Max(0, max);
            int safeCurrent = Mathf.Clamp(current, 0, safeMax);
            return safeCurrent.ToString(CultureInfo.InvariantCulture) + "/" +
                   safeMax.ToString(CultureInfo.InvariantCulture);
        }
    }
}
