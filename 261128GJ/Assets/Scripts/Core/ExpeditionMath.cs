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

        public static double CritMultiplier(ExpeditionDay day) =>
            1 + day.critRate / 100.0 * (day.critDamage / 100.0 - 1);

        public static int WholeDamage(double damage, ref double remainder)
        {
            double value = Math.Min(int.MaxValue, Math.Max(1, damage) + remainder);
            int whole = (int)value;
            remainder = value - whole;
            return whole;
        }
    }
}
