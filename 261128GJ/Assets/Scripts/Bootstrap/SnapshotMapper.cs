using System;
using System.Collections.Generic;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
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
            var bag = run == null ? new List<ItemEntry>() : Items(run.bag, game.Rules);
            List<ItemEntry> warehouse =
                Items(day == null ? null : day.returned ? day.received : day.warehouse, game.Rules);
            // 概率与预设下标同源：都由 Gameplay 的只读预测给出，映射层不重算公式。
            var forecast = game.Evaluate(now);

            return new P1View.P1Snapshot
            {
                Clock = now,
                Gold = profile.coinBalance,
                Crystal = profile.inventory.GetValueOrDefault(Crystal),
                Earnings = run == null ? 0 : BagValue(run.bag, game.Rules),

                // depth 就是大关号（1 基），Chapter 与 Floor 同源：StageBar 的「第 N 大关 · N-R」
                // 与进度标签的「N-1..N-5」必须来自同一个数，否则两行会自相矛盾。
                Chapter = run?.depth ?? 1,
                Floor = run?.depth ?? 1,
                Room = run?.room ?? 0,
                Rooms = game.Rules.rooms.Length,

                HeroHp = run?.health ?? game.CombatHealth,
                HeroMaxHp = game.CombatHealth,

                EnemyHp = game.EnemyHp,
                EnemyMaxHp = game.EnemyMaxHp,
                EnemyIndex = game.EnemyIndex,
                EnemyCount = game.EnemyCount,
                RoomName = game.RoomName,
                AttackInterval = game.AttackInterval,
                AtGate = game.AtGate,
                ExpeditionCount = game.ExpeditionCount,

                BagItems = bag,
                WarehouseItems = warehouse,

                DecisionReason = state?.decision ?? string.Empty,
                ShowNextFloor = run?.atGate == true && !game.IsFormal,
                ShowExtract = run?.atGate == true && !game.IsFormal,
                Running = run != null,
                ContinueProbability = forecast.ContinueProbability,
                HasForecast = forecast.HasForecast,
                PresetIndex = forecast.PresetIndex
            };
        }

        public static P2Snapshot BuildP2(ExpeditionGame game)
        {
            var profile = game.Profile;
            var rules = game.Rules;

            return new P2Snapshot
            {
                power = game.Power,
                equipScore = EquipScore(profile, rules),
                gold = profile.coinBalance,
                slots = Slots(profile, rules),
                attributes = Attributes(profile, game, rules),
                facilities = Facilities(profile, game, rules),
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
                if (pair.Value <= 0 || IsWalletOnly(pair.Key)) continue;
                var entry = ItemEntry.From(pair.Key, pair.Value, rules);
                if (entry.IsValid) entries.Add(entry);
            }
            return entries;
        }

        /// <summary>王国币是钱包余额而非物品：即便旧档残留 coin 条目也绝不进背包/仓库列表。</summary>
        private static bool IsWalletOnly(string id) => string.Equals(id, Coin, StringComparison.Ordinal);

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
                    slots.Add(new EquipmentSlotData(i, slot, slot, ItemIconIndex.GetThumb(id), true, item.value));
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

        /// <summary>
        /// 当前穿戴（5 个槽位）的装备评分总和。槽位只认 <c>item.slot == slot</c> 的真实装备，
        /// 权重来自 <c>daily.equipScore</c>，公式在 <see cref="EquipScoreMath"/>。
        /// 与 <see cref="ExpeditionGame.Power"/>（value 之和）是两个独立维度，互不覆盖。
        /// </summary>
        private static int EquipScore(PlayerProfile profile, ExpeditionRules rules)
        {
            var equipped = new List<ExpeditionRules.Item>(EquipDollView.SlotIds.Length);
            for (int i = 0; i < EquipDollView.SlotIds.Length; i++)
            {
                string slot = EquipDollView.SlotIds[i];
                if (profile.equipped != null && profile.equipped.TryGetValue(slot, out var id) &&
                    rules.catalog.TryGetValue(id, out var item) && item.slot == slot)
                    equipped.Add(item);
            }
            return EquipScoreMath.Total(equipped, rules.daily.equipScore);
        }

        private static Dictionary<string, int> Materials(PlayerProfile profile, ExpeditionRules rules)
        {
            var materials = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in profile.inventory)
            {
                if (pair.Value <= 0 || IsWalletOnly(pair.Key) || !rules.catalog.ContainsKey(pair.Key)) continue;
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

        /// <summary>
        /// 藏身处设施卡。<c>atLimit</c> 直接问 Gameplay 的 <see cref="ExpeditionGame.AtFacilityLimit"/>
        /// —— 上限规则只有那一份（训练场用 trainingLevelLimit，其余用 capacityLevelLimit），
        /// 映射层不得再抄一遍，否则界面与 <c>Build</c> 的守卫必然分叉。
        /// </summary>
        private static List<UpgradeCardData> Facilities(PlayerProfile profile, ExpeditionGame game, ExpeditionRules rules)
        {
            var cards = new List<UpgradeCardData>();
            if (rules.facilities == null) return cards;
            foreach (var pair in rules.facilities)
            {
                var offer = pair.Value;
                if (offer == null) continue;
                int level = profile.facilities.GetValueOrDefault(pair.Key);
                cards.Add(new UpgradeCardData(pair.Key, offer.target, string.Empty, null, level,
                    level, level + 1, 0, rules.ItemName(offer.material), offer.cost,
                    pair.Key, game != null && game.AtFacilityLimit(pair.Key)));
            }
            return cards;
        }

        private const string Coin = "coin";
        private const string Crystal = "crystal";
        private const string Defeat = "defeat";
    }
}
