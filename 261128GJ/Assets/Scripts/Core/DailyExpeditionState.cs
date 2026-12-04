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
        /// <summary>
        /// 加权掉落池的独立随机流游标。0 表示还没播种，首次抽取时按 <see cref="date"/> 确定性派生
        /// （不能用 <c>Guid</c>/<c>UnityEngine.Random</c>，否则在线与离线补算会分叉）。
        /// 与 <see cref="lossRandom"/> 一样持久化，跨存档重载保持不变。
        /// </summary>
        public uint dropRandom;
        /// <summary>
        /// 门后自动决策的独立随机流游标。与 <see cref="dropRandom"/> 一样按日期确定性播种、
        /// 持久化，但**用不同盐派生**，因此同一步的决策抽样不会改变掉落结果，反之亦然。
        /// 0 表示还没播种，首次抽样时惰性派生。
        /// </summary>
        public uint decisionRandom;
        public bool returned;
        public int discardedItems;
        public Dictionary<string, int> warehouse = new();
        public List<string> warehouseOrder = new();
        public Dictionary<string, int> received = new();
        public Dictionary<string, string> equipped = new();
        public Dictionary<string, int> spares = new();
        public Dictionary<string, int> dropRemainder = new();
        public List<ExpeditionReport> reports = new();

        /// <summary>
        /// 掉落池的确定性播种：同一日期、同一基础属性的存档必须得到同一串抽取值。
        /// 与 <c>PlayerProfile.DeriveSeed</c> 同族的手写 FNV-1a（不用 <c>string.GetHashCode()</c>，
        /// 它每进程随机化，会破坏跨进程复现）。
        /// </summary>
        public static uint DeriveDropSeed(int date, int baseAttack, int bagCapacity)
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ (uint)date) * 16777619u;
                hash = (hash ^ (uint)baseAttack) * 16777619u;
                hash = (hash ^ (uint)bagCapacity) * 16777619u;
                return hash | 1u;
            }
        }

        /// <summary>
        /// 门后自动决策随机流的确定性播种：与 <see cref="DeriveDropSeed"/> 同族 FNV-1a，
        /// 但混入不同盐，保证两条流在同一步各自独立、互不推进对方的游标。
        /// </summary>
        public static uint DeriveDecisionSeed(int date, int baseAttack, int bagCapacity)
        {
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ (uint)date) * 16777619u;
                hash = (hash ^ (uint)baseAttack) * 16777619u;
                hash = (hash ^ (uint)bagCapacity) * 16777619u;
                hash = (hash ^ 0x9E3779B9u) * 16777619u;
                hash = (hash ^ 0x85EBCA6Bu) * 16777619u;
                return hash | 1u;
            }
        }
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
        /// <summary>
        /// 新档默认预设：0 = 保守（v2 §3.2.4 的「先稳后进」口径）。
        /// 旧档已存具体 <c>preset</c> 时以存档为准，不做迁移覆盖。
        /// </summary>
        public const int DefaultPreset = 0;

        public long simulatedThrough;
        /// <summary>
        /// 默认预设下标：0 = 保守。新档（以及 JSON 未显式给出该字段的旧档）走这里；
        /// 旧档若已写入具体下标则按存档值保留，不做覆盖。
        /// </summary>
        public int preset = DefaultPreset;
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
            RepairWarehouseOrder(day);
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

        /// <summary>
        /// 自愈 <see cref="ExpeditionDay.warehouseOrder"/>：与 <c>PlayerProfile</c> 的 <c>bagOrder</c> 同族，
        /// 它只是满仓丢弃排序用的视图。旧档/异常写包出现过「warehouse 有物、order 缺项」，
        /// 严格相等会把它判成坏档并阻断整个存档。这里按 <c>warehouse</c> 的键重建
        /// （保留已有顺序，其余按键名补尾）。
        /// </summary>
        private static void RepairWarehouseOrder(ExpeditionDay day)
        {
            day.warehouse ??= new Dictionary<string, int>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var repaired = new List<string>(day.warehouse.Count);
            if (day.warehouseOrder != null)
                foreach (string id in day.warehouseOrder)
                    if (id != null && day.warehouse.ContainsKey(id) && seen.Add(id)) repaired.Add(id);
            foreach (string id in day.warehouse.Keys)
                if (seen.Add(id)) repaired.Add(id);
            day.warehouseOrder = repaired;
        }
    }
}
