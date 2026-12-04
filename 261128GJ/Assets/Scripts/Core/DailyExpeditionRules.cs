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

    /// <summary>决策策略输入的合法区间。改动会直接放宽/收紧 ChangePolicy 的校验。</summary>
    public sealed class PolicyLimits
    {
        public int maxDepth = 20, minHealth = 10, maxHealth = 90, maxPickupPriority = 4, maxSpareGear = 5;
    }

    /// <summary>战斗基础常量：攻速上限、深度上限、百分比刻度与起始补给。</summary>
    public sealed class CombatTuning
    {
        public int attackSpeedCap = 3, depthLimit = 100000, percentScale = 100, minDamage = 1;
        public int normalDamagePercent = 100, startSupply = 3;
    }

    /// <summary>掉落概率曲线：房间掉落率 = base + depth * perDepth，封顶 max；首领固定 boss。</summary>
    public sealed class DropTuning
    {
        public int baseChancePercent = 55, chancePerDepthPercent = 10, maxChancePercent = 100, bossChancePercent = 100;

        /// <summary>正式远征每只怪的王国币基数（再加 depth）。</summary>
        public int coinBase = 3;

        /// <summary>教学远征的王国币基数与随机范围（1 + 0..4）。</summary>
        public int coinTutorialBase = 1, coinTutorialRoll = 5;
    }

    /// <summary>风险评分公式常量（RetreatReason / FloorDifficulty）。</summary>
    public sealed class RatingTuning
    {
        public double potionHpDivisor = 1000, difficultyDivisor = 2, hpWeight = 0.6, ratingWeight = 0.4;
        public double floorDivisor = 1000, minFloorDifficulty = 0.01;
    }

    /// <summary>拾取与战报记录常量。</summary>
    public sealed class LootTuning
    {
        public int maxMoments = 24, preferenceMultiplier = 2;
    }

    /// <summary>自动决策展示常量：风险与门槛之差换算成继续概率时的增益。</summary>
    public sealed class DecisionTuning
    {
        public float probabilityGain = 2f;
    }

    public sealed class DailyExpeditionRules
    {
        // 容量默认值：JSON 缺省时用这里的值，与 UI 网格的兜底容量一致（背包 50 / 仓库 1000）。
        public int bagCapacity = StorageCapacityDefaults.Bag;
        public int warehouseCapacity = StorageCapacityDefaults.Warehouse;
        public int bagPerLevel, warehousePerLevel, capacityLevelLimit;
        public int trainingLevelLimit, initialSupplyLimit, potionsPerRun, potionPrice;
        public double trainingBonus, defenseConstant, floorGrowth, bossWeight, averageItemValue;
        public double[] roomScale;
        public string bossName;
        public string[][] enemyPools;
        public RetreatPreset[] presets;
        public ExpectedLoot[] secondaryDrops;

        // 新增分段：JSON 缺省时用类内默认值，行为与抽取前的字面量完全一致。
        public PolicyLimits policy = new PolicyLimits();
        public CombatTuning combat = new CombatTuning();
        public DropTuning drop = new DropTuning();
        public RatingTuning rating = new RatingTuning();
        public LootTuning loot = new LootTuning();
        public DecisionTuning decision = new DecisionTuning();

        /// <summary>JSON 缺段时补上默认实例，避免反序列化把新段留成 null。</summary>
        internal void ApplyDefaults()
        {
            policy ??= new PolicyLimits();
            combat ??= new CombatTuning();
            drop ??= new DropTuning();
            rating ??= new RatingTuning();
            loot ??= new LootTuning();
            decision ??= new DecisionTuning();
        }

        internal void Validate(int roomCount, System.Collections.Generic.Dictionary<string, ExpeditionRules.Item> catalog)
        {
            ApplyDefaults();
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
                presets == null || presets.Length != 3 || presets.Any(Invalid) ||
                InvalidTuning())
                throw new InvalidDataException("正式远征规则无效。");
        }

        private bool InvalidTuning() =>
            policy.maxDepth < 1 || policy.minHealth < 0 || policy.maxHealth > 100 || policy.minHealth >= policy.maxHealth ||
            policy.maxPickupPriority < 0 || policy.maxSpareGear < 0 ||
            combat.attackSpeedCap <= 0 || combat.depthLimit < 1 || combat.percentScale <= 0 ||
            combat.minDamage < 0 || combat.normalDamagePercent <= 0 || combat.startSupply < 0 ||
            drop.baseChancePercent < 0 || drop.chancePerDepthPercent < 0 || drop.maxChancePercent <= 0 ||
            drop.bossChancePercent < 0 || drop.bossChancePercent > 100 ||
            drop.coinBase < 0 || drop.coinTutorialBase < 0 || drop.coinTutorialRoll <= 0 ||
            !Positive(rating.potionHpDivisor) || !Positive(rating.difficultyDivisor) ||
            !Positive(rating.floorDivisor) || rating.hpWeight < 0 || rating.ratingWeight < 0 ||
            rating.minFloorDifficulty < 0 ||
            loot.maxMoments < 0 || loot.preferenceMultiplier < 0 ||
            !(decision.probabilityGain >= 0f) || float.IsInfinity(decision.probabilityGain);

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
