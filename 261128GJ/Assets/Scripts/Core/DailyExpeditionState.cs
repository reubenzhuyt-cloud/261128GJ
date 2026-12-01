using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ExpeditionAnew.Core
{
    public sealed class ExpeditionDay
    {
        public int date, maxHealth, attack, defense, critRate, critDamage, bagCapacity, warehouseCapacity, potionsRemaining, potionLoad;
        public int baseHealth, baseAttack, baseDefense;
        public double attackSpeed, baseSpeed, trainingMultiplier;
        public uint lossRandom;
        public bool returned;
        public int discardedItems;
        public Dictionary<string, int> warehouse = new();
        public List<string> warehouseOrder = new();
        public Dictionary<string, int> received = new();
        public Dictionary<string, string> equipped = new();
        public Dictionary<string, int> spares = new();
        public Dictionary<string, int> dropRemainder = new();
        public List<ExpeditionReport> reports = new();
    }

    public sealed class ExpeditionReport
    {
        public int depth, room;
        public string kind, reason, lostGear;
        public long finishedAt;
        public Dictionary<string, int> items;
        public List<string> moments;
    }

    public sealed class DailyExpeditionState
    {
        public long simulatedThrough;
        public int preset = 1;
        public int targetDepth, retreatHealth, medicineHealth;
        public int pickupPriority;
        public int spareGear = -1;
        public int potionsPerRun = -1;
        public int potionsAtStart;
        public string decision;
        public ExpeditionDay day;
        public ExpeditionDay previousDay;

        internal void Validate(ExpeditionRules rules, RunState run)
        {
            if (simulatedThrough <= 0 || simulatedThrough > DateTime.MaxValue.Ticks ||
                preset < 0 || preset >= rules.daily.presets.Length ||
                targetDepth < 0 || targetDepth > 20 || retreatHealth < 0 || retreatHealth > 100 ||
                medicineHealth < 0 || medicineHealth > 100 || pickupPriority < 0 || pickupPriority > 4 ||
                spareGear < -1 || spareGear > 5 || potionsPerRun < -1 ||
                potionsPerRun > rules.daily.bagCapacity || potionsAtStart < 0 ||
                (run != null && (day == null || day.returned)))
                throw new InvalidDataException("每日远征存档无效。");
            ValidateDay(rules, day);
            ValidateDay(rules, previousDay);
        }

        private static void ValidateDay(ExpeditionRules rules, ExpeditionDay day)
        {
            if (day == null) return;
            if (day.date <= 0 || day.maxHealth <= 0 || day.attack <= 0 || day.defense < 0 ||
                day.baseHealth <= 0 || day.baseAttack <= 0 || day.baseDefense < 0 || !(day.baseSpeed > 0) ||
                !(day.trainingMultiplier >= 1) || day.lossRandom == 0 || day.potionLoad < 0 || day.critRate < 0 || day.critRate > 100 || day.critDamage < 100 ||
                !(day.attackSpeed > 0 && day.attackSpeed <= 3) || day.bagCapacity <= 0 ||
                day.warehouseCapacity <= 0 || day.potionsRemaining < 0 || day.discardedItems < 0 ||
                day.warehouse == null || day.received == null || day.equipped == null || day.spares == null ||
                day.dropRemainder == null || day.reports == null || day.warehouseOrder == null ||
                day.warehouseOrder.Count != day.warehouse.Count || !day.warehouseOrder.ToHashSet().SetEquals(day.warehouse.Keys) ||
                day.warehouse.Count > day.warehouseCapacity ||
                day.warehouse.Concat(day.received).Concat(day.spares).Any(x => x.Value <= 0 || !rules.catalog.ContainsKey(x.Key)) ||
                day.equipped.Any(x => !rules.catalog.ContainsKey(x.Value)) ||
                day.spares.Any(x => rules.catalog[x.Key].slot == null) ||
                day.dropRemainder.Any(x => x.Value < 0 || x.Value >= 100) ||
                day.reports.Any(x => x == null || x.items == null))
                throw new InvalidDataException("当天远征记录无效。");
        }
    }
}
