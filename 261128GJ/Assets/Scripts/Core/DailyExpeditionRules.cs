using System;
using System.IO;
using System.Linq;

namespace ExpeditionAnew.Core
{
    public sealed class RetreatPreset
    {
        public string name;
        public double difficulty, value, condition, supplies, threshold;
        public int healthLine, medicineLine, maxDepth, spareGear, lossPercent;
    }

    public sealed class ExpectedLoot
    {
        public int room, chance;
        public string item;
    }

    public sealed class DailyExpeditionRules
    {
        public int bagCapacity, warehouseCapacity, bagPerLevel, warehousePerLevel, capacityLevelLimit;
        public int trainingLevelLimit, initialSupplyLimit, potionsPerRun, potionPrice;
        public double trainingBonus, defenseConstant, floorGrowth, bossWeight, averageItemValue;
        public double[] roomScale;
        public string bossName;
        public string[][] enemyPools;
        public RetreatPreset[] presets;
        public ExpectedLoot[] secondaryDrops;

        internal void Validate(int roomCount, System.Collections.Generic.Dictionary<string, ExpeditionRules.Item> catalog)
        {
            if (bagCapacity <= 0 || warehouseCapacity <= 0 || bagPerLevel <= 0 || warehousePerLevel <= 0 ||
                capacityLevelLimit <= 0 || trainingLevelLimit <= 0 || initialSupplyLimit < 0 ||
                potionsPerRun < 0 || potionsPerRun > bagCapacity || potionPrice <= 0 ||
                !Positive(trainingBonus) || !Positive(defenseConstant) || !Positive(floorGrowth) ||
                !Positive(bossWeight) || !Positive(averageItemValue) ||
                roomScale == null || roomScale.Length != roomCount || roomScale.Any(x => !Positive(x)) ||
                string.IsNullOrWhiteSpace(bossName) || enemyPools == null || enemyPools.Length == 0 ||
                enemyPools.Any(pool => pool == null || pool.Length == 0 || pool.Any(string.IsNullOrWhiteSpace)) ||
                secondaryDrops == null || secondaryDrops.Any(x => x == null || x.room < 0 || x.room >= roomCount ||
                    x.chance <= 0 || x.chance > 100 || string.IsNullOrWhiteSpace(x.item) || !catalog.ContainsKey(x.item)) ||
                presets == null || presets.Length != 3 || presets.Any(Invalid))
                throw new InvalidDataException("正式远征规则无效。");
        }

        private static bool Positive(double number) => number > 0 && !double.IsInfinity(number);

        private static bool Invalid(RetreatPreset preset) =>
            preset == null || string.IsNullOrWhiteSpace(preset.name) ||
            new[] { preset.difficulty, preset.value, preset.condition, preset.supplies, preset.threshold }
                .Any(x => !(x >= 0 && x <= 1)) ||
            Math.Abs(preset.difficulty + preset.value + preset.condition + preset.supplies - 1) > 0.0001 ||
            preset.healthLine < 1 || preset.healthLine > 100 || preset.medicineLine < 1 || preset.medicineLine > 100 ||
            preset.maxDepth < 1 || preset.maxDepth > 20 || preset.spareGear < 0 || preset.spareGear > 5 ||
            preset.lossPercent < 0 || preset.lossPercent > 100;
    }
}
