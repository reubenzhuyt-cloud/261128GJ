using System;

namespace ExpeditionAnew.Core
{
    public static class ExpeditionMath
    {
        public static int Whole(double value, int minimum = 1) =>
            (int)Math.Min(int.MaxValue, Math.Max(minimum, Math.Round(value)));

        public static int ScaledHealth(ExpeditionRules rules, int depth, int room) =>
            Whole(rules.rooms[room].health * (1 + (depth - 1) * rules.daily.floorGrowth) * rules.daily.roomScale[room]);

        public static double ScaledAttack(ExpeditionRules rules, int depth, int room) =>
            rules.rooms[room].attack * (1 + (depth - 1) * rules.daily.floorGrowth);

        /// <summary>
        /// 暴击倍率。`percentScale` 由调用方从 Rules.daily.combat.percentScale 传入，
        /// Core 数学保持纯函数，不读取规则对象。
        /// </summary>
        public static double CritMultiplier(ExpeditionDay day, double percentScale = 100) =>
            1 + day.critRate / percentScale * (day.critDamage / percentScale - 1);

        /// <summary>
        /// 把期望伤害累加成整数。`minimum` 由调用方从 Rules.daily.combat.minDamage 传入，
        /// 保证 Core 数学不内嵌平衡常量。
        /// </summary>
        public static int WholeDamage(double damage, ref double remainder, int minimum = 1)
        {
            double value = Math.Min(int.MaxValue, Math.Max(minimum, damage) + remainder);
            int whole = (int)value;
            remainder = value - whole;
            return whole;
        }
    }
}
