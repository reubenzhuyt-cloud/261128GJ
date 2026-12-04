using System;

namespace ExpeditionAnew.Core
{
    /// <summary>
    /// 自动决策的一次只读预测：把「当前风险 vs 预设门槛」换算成玩家可读的继续概率与理由。
    /// 纯数据，不含任何表现层引用；由 Gameplay 计算、UI 只读。
    /// </summary>
    public struct DecisionForecast
    {
        /// <summary>当前风险评分（0..1 附近的加权和，未截断）。</summary>
        public float Risk;

        /// <summary>当前预设的撤离门槛。</summary>
        public float Threshold;

        /// <summary>继续深入的概率（0..1，已截断）。</summary>
        public float ContinueProbability;

        /// <summary>最近一次决策理由文本；没有决策时为空串。</summary>
        public string Reason;

        /// <summary>本次预测使用的预设下标。</summary>
        public int PresetIndex;
    }

    /// <summary>
    /// 决策概率的纯函数。刻意放在 Core：Gameplay 算、UI 与测试都读同一份公式，
    /// 任何一侧都不允许再写一遍系数。
    /// </summary>
    public static class DecisionMath
    {
        /// <summary>风险正好等于门槛时的概率。</summary>
        public const double NeutralProbability = 0.5;

        /// <summary>
        /// 继续概率 = 0.5 + (门槛 - 风险) * 增益，截断到 [0,1]。
        /// 风险低于门槛（更安全）→ 概率大于 0.5；风险高于门槛 → 小于 0.5。
        /// </summary>
        public static float ContinueProbability(double threshold, double risk, double probabilityGain) =>
            (float)Math.Clamp(NeutralProbability + (threshold - risk) * probabilityGain, 0.0, 1.0);
    }
}
