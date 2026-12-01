using System;
using System.Collections.Generic;
using ExpeditionAnew.Core;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI;

namespace ExpeditionAnew.Bootstrap
{
    /// <summary>
    /// 纯映射：把 Gameplay 状态 + 规则目录翻成 UI 层的快照结构。
    /// 不做规则计算、不缓存、不触碰 Unity 生命周期，方便单测。
    /// </summary>
    internal static class SnapshotMapper
    {
        public static P1View.P1Snapshot BuildP1(ExpeditionGame game, DateTime now)
        {
            var profile = game.Profile;
            var state = profile.daily;
            var day = state?.day;
            var run = profile.run;
            List<MobSpec> mobs = run == null ? new List<MobSpec>() : Mobs(game, run);
            List<ItemEntry> bag = run == null ? new List<ItemEntry>() : Items(run.bag, game.Rules);
            List<ItemEntry> warehouse =
                Items(day == null ? null : day.returned ? day.received : day.warehouse, game.Rules);

            return new P1View.P1Snapshot
            {
                Clock = now,
                Gold = profile.inventory.GetValueOrDefault(Coin),
                Crystal = profile.inventory.GetValueOrDefault(Crystal),
                Earnings = run == null ? 0 : BagValue(run.bag, game.Rules),

                // 规则没有「每大关多少层」，章节交给 StageStatusBar 的下限钳制，这里不编造章节数。
                Chapter = 0,
                Floor = run?.depth ?? 1,
                Room = run?.room ?? 0,
                Rooms = game.Rules.rooms.Length,

                HeroHp = run?.health ?? game.CombatHealth,
                HeroMaxHp = game.CombatHealth,

                Mobs = mobs,
                TargetMob = run?.enemyIndex ?? 0,

                BagItems = bag,
                WarehouseItems = warehouse,

                Status = game.Feedback,
                DecisionReason = state?.decision ?? string.Empty,
                ShowNextFloor = run?.atGate == true && !game.IsFormal,
                ShowExtract = run?.atGate == true && !game.IsFormal,
                Running = run != null
            };
        }

        public static P2Snapshot BuildP2(ExpeditionGame game)
        {
            var profile = game.Profile;
            var rules = game.Rules;

            return new P2Snapshot
            {
                power = game.Power,
                gold = profile.inventory.GetValueOrDefault(Coin),
                slots = Slots(profile, rules),
                attributes = Attributes(profile, game, rules),
                facilities = Facilities(profile, rules),
                gear = Gear(profile, rules),
                materials = Materials(profile, rules)
            };
        }

        public static List<ItemEntry> Items(IReadOnlyDictionary<string, int> counts, ExpeditionRules rules)
        {
            var entries = new List<ItemEntry>();
            if (counts == null || rules?.catalog == null) return entries;
            foreach (var pair in counts)
            {
                if (pair.Value <= 0) continue;
                var entry = ItemEntry.From(pair.Key, pair.Value, rules);
                if (entry.IsValid) entries.Add(entry);
            }
            return entries;
        }

        public static List<MobSpec> Mobs(ExpeditionGame game, RunState run)
        {
            var specs = new List<MobSpec>();
            var rooms = game.Rules.rooms;
            if (run == null || run.room < 0 || run.room >= rooms.Length) return specs;

            int count = Math.Max(1, rooms[run.room].count);
            int maxHp = game.EnemyMaxHealth;
            bool boss = run.room == rooms.Length - 1;
            string name = game.EnemyName;
            for (int i = 0; i < count; i++)
                specs.Add(new MobSpec(name, i == run.enemyIndex ? run.enemyHealth : maxHp, maxHp, boss));
            return specs;
        }

        public static SettlementData TutorialSettlement(RunResult result, ExpeditionRules rules)
        {
            bool success = result != null && result.kind != Defeat;
            string description = success ? "本趟战利品已存入长期库存" : "本趟战利品已失去，装备按当前难度判定损失";
            return new SettlementData(success, null, description, Items(result?.items, rules), null, 0);
        }

        public static SettlementData DaySettlement(ExpeditionDay day, ExpeditionRules rules)
        {
            IReadOnlyList<ItemEntry> items = Items(day?.received, rules);
            int created = day == null ? 0 : day.reports.Count;
            string description = day == null
                ? "当日没有远征记录"
                : $"当日 {created} 趟 · 归途自动入仓 {items.Count} 类";
            return new SettlementData(true, null, description, items,
                LostGear(day?.reports, rules), 0);
        }

        private static IReadOnlyList<string> LostGear(IReadOnlyList<ExpeditionReport> reports, ExpeditionRules rules)
        {
            var names = new List<string>();
            if (reports == null) return names;
            foreach (var report in reports)
                if (report != null && !string.IsNullOrEmpty(report.lostGear)) names.Add(rules.ItemName(report.lostGear));
            return names;
        }

        private static int BagValue(IReadOnlyDictionary<string, int> bag, ExpeditionRules rules)
        {
            if (bag == null || rules?.catalog == null) return 0;
            long total = 0;
            foreach (var pair in bag)
                if (rules.catalog.TryGetValue(pair.Key, out var item)) total += (long)item.value * pair.Value;
            return (int)Math.Min(int.MaxValue, Math.Max(0, total));
        }

        private static List<EquipmentSlotData> Slots(PlayerProfile profile, ExpeditionRules rules)
        {
            var slots = new List<EquipmentSlotData>(EquipDollView.SlotIds.Length);
            for (int i = 0; i < EquipDollView.SlotIds.Length; i++)
            {
                string slot = EquipDollView.SlotIds[i];
                if (profile.equipped != null && profile.equipped.TryGetValue(slot, out var id) &&
                    rules.catalog.TryGetValue(id, out var item) && item.slot == slot)
                    slots.Add(new EquipmentSlotData(i, slot, slot, null, true, item.value));
                else
                    slots.Add(EquipmentSlotData.Empty(i, slot, slot));
            }
            return slots;
        }

        private static List<ItemEntry> Gear(PlayerProfile profile, ExpeditionRules rules)
        {
            var entries = new List<ItemEntry>();
            foreach (var pair in profile.inventory)
            {
                if (pair.Value <= 0 || !rules.catalog.TryGetValue(pair.Key, out var item) || item.slot == null) continue;
                var entry = ItemEntry.From(pair.Key, pair.Value, rules);
                if (entry.IsValid) entries.Add(entry);
            }
            entries.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return entries;
        }

        private static Dictionary<string, int> Materials(PlayerProfile profile, ExpeditionRules rules)
        {
            var materials = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in profile.inventory)
            {
                if (pair.Value <= 0 || !rules.catalog.ContainsKey(pair.Key)) continue;
                materials[rules.ItemName(pair.Key)] = profile.inventory[pair.Key];
            }
            return materials;
        }

        private static List<UpgradeCardData> Attributes(PlayerProfile profile, ExpeditionGame game, ExpeditionRules rules)
        {
            var cards = new List<UpgradeCardData>();
            if (rules.upgrades == null) return cards;
            foreach (var offer in rules.upgrades)
            {
                if (offer == null) continue;
                int? current = offer.target switch
                {
                    "health" => profile.maxHealth,
                    "attack" => game.Attack,
                    "defense" => game.Defense,
                    _ => null
                };
                if (current is not int value) continue;
                cards.Add(new UpgradeCardData(offer.target, offer.target, string.Empty, null, 0,
                    value, checked(value + offer.amount), 0, rules.ItemName(offer.material), offer.cost));
            }
            return cards;
        }

        private static List<UpgradeCardData> Facilities(PlayerProfile profile, ExpeditionRules rules)
        {
            var cards = new List<UpgradeCardData>();
            if (rules.facilities == null) return cards;
            foreach (var pair in rules.facilities)
            {
                var offer = pair.Value;
                if (offer == null) continue;
                int level = profile.facilities.GetValueOrDefault(pair.Key);
                cards.Add(new UpgradeCardData(pair.Key, offer.target, string.Empty, null, level,
                    level, level + 1, 0, rules.ItemName(offer.material), offer.cost));
            }
            return cards;
        }

        private const string Coin = "coin";
        private const string Crystal = "crystal";
        private const string Defeat = "defeat";
    }
}
