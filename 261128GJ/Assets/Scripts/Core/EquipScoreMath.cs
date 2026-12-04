using System;
using System.Collections.Generic;

namespace ExpeditionAnew.Core
{
    /// <summary>
    /// 装备评分纯函数：六项属性各自乘以权重后求和，最后四舍五入成整数。
    ///
    /// 放在 Core 是为了让 Gameplay（快照）与 EditMode 用例共用同一份公式：权重由
    /// <see cref="EquipScoreTuning"/> 传入，任何权重都不在这里硬编码，也不依赖 UnityEngine。
    /// 与「战力」（装备 <c>value</c> 之和）是两个独立维度，不要互相替换。
    /// </summary>
    public static class EquipScoreMath
    {
        /// <summary>
        /// 单件装备评分。求和使用 <see cref="double"/>，最后按「四舍五入（.5 远离零）」取整，
        /// 并对 <see cref="int"/> 范围做钳制，避免极端权重溢出。空装备或空权重得 0。
        /// </summary>
        public static int Score(in ExpeditionRules.Item item, in EquipScoreTuning tuning)
        {
            if (item == null || tuning == null) return 0;
            double sum =
                item.value * Weight(tuning.value) +
                item.atk * Weight(tuning.atk) +
                item.def * Weight(tuning.def) +
                item.hp * Weight(tuning.hp) +
                item.speed * Weight(tuning.speed) +
                item.healing * Weight(tuning.healing);
            return Whole(sum);
        }

        /// <summary>
        /// 一整套装备的评分：逐件评分后累加（每件先取整再相加，保证结果与逐件展示一致、
        /// 与加总顺序无关），空集合返回 0。
        /// </summary>
        public static int Total(IEnumerable<ExpeditionRules.Item> items, in EquipScoreTuning tuning)
        {
            if (items == null) return 0;
            long total = 0;
            foreach (var item in items)
            {
                if (item == null) continue;
                total += Score(item, tuning);
                if (total >= int.MaxValue) return int.MaxValue;
                if (total <= int.MinValue) return int.MinValue;
            }
            return (int)total;
        }

        private static double Weight(double weight) =>
            weight > 0 && !double.IsNaN(weight) && !double.IsInfinity(weight) ? weight : 0;

        private static int Whole(double sum)
        {
            if (double.IsNaN(sum)) return 0;
            double rounded = Math.Round(sum, MidpointRounding.AwayFromZero);
            if (rounded >= int.MaxValue) return int.MaxValue;
            if (rounded <= int.MinValue) return int.MinValue;
            return (int)rounded;
        }
    }
}
