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

    /// <summary>加权掉落池的一项：稳定物品 id + 正权重。抽取按权重占比，不按顺序。</summary>
    public sealed class DropPoolEntry
    {
        public string itemId;
        public int weight;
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

        /// <summary>
        /// 按房间深度（下标 = depth - 1，对应 rooms 的 5 间）分组的候选掉落池。
        /// 缺段（null）或某一组为空时回退到房间固定掉落 <c>Enemy.drop</c>，行为与扩展前一致。
        /// </summary>
        public DropPoolEntry[][] pools;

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

        /// <summary>
        /// 门后自动推进开关的默认值。默认 <c>true</c>：无人操作也能按概率推进（用户口径「自动推进默认开」）。
        /// 玩家可在策略侧拉栏里关闭；显式关闭后走 <c>RetreatReason</c> 的风险门槛硬判定。
        /// 实际取值由 <see cref="PlayerProfile.autoAdvance"/>（存档）覆盖，缺省才回落到这里。
        /// </summary>
        public bool autoAdvance = true;
    }

    /// <summary>
    /// 装备评分权重：装备评分 = 六项属性各自乘以权重后求和。权重只在这里（JSON 覆盖），
    /// 计算在 <see cref="EquipScoreMath"/>；不要在任何 C# 里硬编码另一份权重。
    /// 与「战力」（装备 <c>value</c> 之和）是两个独立维度，互不复用。
    /// </summary>
    public sealed class EquipScoreTuning
    {
        public double value = 1, atk = 10, def = 8, hp = 0.5, speed = 20, healing = 5;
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

        /// <summary>
        /// 新档默认预设下标（0 = 保守，1 = 均衡，2 = 激进）。真源在 JSON <c>daily.defaultPreset</c>；
        /// 旧档已存具体 <c>preset</c> 时以存档为准，不做迁移覆盖。
        /// </summary>
        public int defaultPreset = DailyExpeditionState.DefaultPreset;

        public ExpectedLoot[] secondaryDrops;

        // 新增分段：JSON 缺省时用类内默认值，行为与抽取前的字面量完全一致。
        public PolicyLimits policy = new PolicyLimits();
        public CombatTuning combat = new CombatTuning();
        public DropTuning drop = new DropTuning();
        public RatingTuning rating = new RatingTuning();
        public LootTuning loot = new LootTuning();
        public DecisionTuning decision = new DecisionTuning();
        public EquipScoreTuning equipScore = new EquipScoreTuning();

        /// <summary>JSON 缺段时补上默认实例，避免反序列化把新段留成 null。</summary>
        internal void ApplyDefaults()
        {
            policy ??= new PolicyLimits();
            combat ??= new CombatTuning();
            drop ??= new DropTuning();
            rating ??= new RatingTuning();
            loot ??= new LootTuning();
            decision ??= new DecisionTuning();
            equipScore ??= new EquipScoreTuning();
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
                defaultPreset < 0 || (presets != null && defaultPreset >= presets.Length) ||
                InvalidTuning())
                throw new InvalidDataException("正式远征规则无效。");
            ValidateDropPools(roomCount, catalog);
        }

        /// <summary>
        /// 加权掉落池校验：键必须恰好覆盖 rooms 的每一间；权重为正；<c>itemId</c> 必须能从 SO 目录解析。
        /// <c>pools</c> 整段缺失（null）视为关闭掉落池、回退房间固定掉落；某一组为空数组同样回退。
        /// </summary>
        private void ValidateDropPools(int roomCount, System.Collections.Generic.Dictionary<string, ExpeditionRules.Item> catalog)
        {
            if (drop.pools == null) return;
            if (drop.pools.Length != roomCount)
                throw new InvalidDataException($"掉落池分组必须恰好 {roomCount} 组（对应房间 1-{roomCount}）。");
            for (int i = 0; i < drop.pools.Length; i++)
            {
                var pool = drop.pools[i];
                if (pool == null) throw new InvalidDataException($"第 {i + 1} 间掉落池为空引用。");
                foreach (var entry in pool)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.itemId) || entry.weight <= 0)
                        throw new InvalidDataException($"第 {i + 1} 间掉落池条目无效：{entry?.itemId}");
                    if (!catalog.ContainsKey(entry.itemId))
                        throw new InvalidDataException($"第 {i + 1} 间掉落池引用了未知物品：{entry.itemId}");
                }
            }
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
            !(decision.probabilityGain >= 0f) || float.IsInfinity(decision.probabilityGain) ||
            !Weight(equipScore.value) || !Weight(equipScore.atk) || !Weight(equipScore.def) ||
            !Weight(equipScore.hp) || !Weight(equipScore.speed) || !Weight(equipScore.healing);

        /// <summary>评分权重必须是非负有限值；负权重会让高属性装备反而掉分。</summary>
        private static bool Weight(double weight) => weight >= 0 && !double.IsNaN(weight) && !double.IsInfinity(weight);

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
