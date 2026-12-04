using System;
using System.Collections.Generic;
using System.Globalization;
using ExpeditionAnew.Core;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 策略侧拉栏允许出现的 UI 文案。数据层只给数值（预设名除外），中文名称集中在这里，
    /// 与 <see cref="UpgradeLabels"/> 同构：一处映射、可单测、绝不散落在各个视图里。
    ///
    /// 全部方法**纯函数**（不碰场景/时间/随机），EditMode 可直接断言。
    /// </summary>
    public static class StrategyLabels
    {
        /// <summary>预设意图：只在「名字 → 一句话取向」上加映射，名字本身仍来自 JSON。</summary>
        private static readonly Dictionary<string, string> PresetIntents = new(StringComparer.Ordinal)
        {
            { "保守", "物品一多就走" },
            { "均衡", "标准曲线" },
            { "激进", "快死才走" }
        };

        /// <summary>拾取偏好文案。0/1 = 不偏好（按价值），2/3/4 与 Gameplay 的加权口径一一对应。</summary>
        private static readonly string[] PickupNames = { "价值", "价值", "材料", "装备", "收集品" };

        /// <summary>装备损失容忍的三档（对应预设的 spareGear 1/2/3）。</summary>
        private static readonly string[] ToleranceTiers = { "低", "中", "高" };

        /// <summary><c>MaxFloor</c>：<c>目标层 ≤ 5</c>。</summary>
        public static string TargetFloor(int depth) =>
            "目标层 ≤ " + depth.ToString(CultureInfo.InvariantCulture);

        /// <summary><c>HpRetreatThreshold</c>：<c>血量硬线 35%</c>。</summary>
        public static string RetreatHealth(int percent) =>
            "血量硬线 " + percent.ToString(CultureInfo.InvariantCulture) + "%";

        /// <summary><c>SupplyThreshold</c>：<c>喝药阈值 50%</c>。</summary>
        public static string SupplyThreshold(int percent) =>
            "喝药阈值 " + percent.ToString(CultureInfo.InvariantCulture) + "%";

        /// <summary><c>PickupPriority</c>：<c>优先拾取 材料</c>。越界按 0 处理。</summary>
        public static string PickupPriority(int priority)
        {
            int index = Math.Clamp(priority, 0, PickupNames.Length - 1);
            return "优先拾取 " + PickupNames[index];
        }

        /// <summary><c>GearLossTolerance</c>：<c>装备损失容忍 中</c>。spareGear 越大越敢带备用装备。</summary>
        public static string GearLossTolerance(int spareGear)
        {
            int tier = spareGear <= 1 ? 0 : spareGear == 2 ? 1 : 2;
            return "装备损失容忍 " + ToleranceTiers[tier];
        }

        /// <summary>0..1 的比例换成整数百分比，例 <c>68%</c>。</summary>
        public static string Percent(double normalized)        {
            double clamped = double.IsNaN(normalized) ? 0 : Math.Clamp(normalized, 0.0, 1.0);
            return ((int)Math.Round(clamped * 100.0, MidpointRounding.AwayFromZero))
                .ToString(CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>读数行：<c>继续概率 68%</c>（供 <see cref="DecisionRateView"/> 与 MidPanel 共用）。</summary>
        public static string ProbabilityLine(double probability) => "继续概率 " + Percent(probability);

        /// <summary>
        /// 没有有效预测时的占位文案。绝不渲染成 <c>0%</c> —— 那会被读成「一定撤离」，
        /// 而实际只是「现在还没有进行中的远征」。保留 <c>%</c> 单位是为了让读数行
        /// 自解释成同一个单位（场景里的 PlayMode 断言也要求这一行带百分号）。
        /// </summary>
        public const string ProbabilityUnknown = "继续概率 --%";

        /// <summary>有效则给读数行，无效给占位（唯一判据是 <c>DecisionForecast.HasForecast</c>）。</summary>
        public static string ProbabilityLine(double probability, bool hasForecast) =>
            hasForecast ? ProbabilityLine(probability) : ProbabilityUnknown;

        /// <summary>首页小读数左侧的说明文案（与右侧百分比拼起来才是一句完整的话）。</summary>
        public const string RateLabel = "继续向前概率";

        /// <summary>
        /// 激活的下标归一化：三档（保守/均衡/激进）之外一律钳到 0（保守）。
        /// 唯一权威来源是 <c>P1Snapshot.PresetIndex</c>，UI 不另造「当前档」。
        /// </summary>
        public static int ActivePreset(int presetIndex, int count) =>
            count <= 0 ? 0 : Math.Clamp(presetIndex, 0, count - 1);

        /// <summary>预设意图；名字不在映射里时返回空串（摘要会自动省略这一段）。</summary>
        public static string PresetIntent(string presetName) =>
            !string.IsNullOrEmpty(presetName) && PresetIntents.TryGetValue(presetName, out var intent)
                ? intent
                : string.Empty;

        /// <summary>卡片摘要：<c>均衡 · 标准曲线 · 门槛 50%</c>。数值全部来自预设本身。</summary>
        public static string PresetSummary(RetreatPreset preset)
        {
            if (preset == null) return string.Empty;

            string intent = PresetIntent(preset.name);
            string threshold = "门槛 " + Percent(preset.threshold);
            if (string.IsNullOrEmpty(intent)) return preset.name + " · " + threshold;
            return preset.name + " · " + intent + " · " + threshold;
        }

        /// <summary>
        /// 卡片摘要的紧凑版（单卡视口下卡宽 ~100px，一行只放得下约 9 个中文字）：
        /// <c>标准曲线 · 门槛50%</c>。预设名已经在标题行，摘要不再重复。
        /// </summary>
        public static string PresetSummaryCompact(RetreatPreset preset)
        {
            if (preset == null) return string.Empty;

            string threshold = "门槛" + Percent(preset.threshold);
            string intent = PresetIntent(preset.name);
            return string.IsNullOrEmpty(intent) ? threshold : intent + " · " + threshold;
        }

        /// <summary>
        /// 决策理由行（只读，只在门后出现）：
        /// <c>继续：风险 0.42 &lt; 门槛 0.50</c> / <c>撤离：风险 0.55 ≥ 门槛 0.50</c>。
        /// 硬门槛理由（血量线 / 目标层）原样展示，它们没有「风险 vs 门槛」比较可言。
        /// <paramref name="decision"/> 为空串表示还没做过门后决策，返回空串（这一行整行隐藏）。
        /// </summary>
        public static string DecisionReason(float risk, float threshold, string decision)
        {
            if (string.IsNullOrEmpty(decision)) return string.Empty;
            if (decision.Contains("血量") || decision.Contains("已到达")) return decision;

            string riskText = Number(risk);
            string thresholdText = Number(threshold);
            bool retreat = decision.StartsWith("撤离", StringComparison.Ordinal);
            return retreat
                ? $"撤离：风险 {riskText} ≥ 门槛 {thresholdText}"
                : $"继续：风险 {riskText} < 门槛 {thresholdText}";
        }

        private static string Number(float value) =>
            (float.IsNaN(value) ? 0f : value).ToString("0.00", CultureInfo.InvariantCulture);
    }
}
