using System;
using System.Collections.Generic;
using System.Linq;

namespace ExpeditionAnew
{
    public sealed partial class ExpeditionGame
    {
        private static readonly TimeSpan OpensAt = TimeSpan.FromHours(8);
        private static readonly TimeSpan ReturnsAt = TimeSpan.FromHours(18);

        public bool IsFormal => Profile.daily != null;
        public bool CanPrepare => IsFormal || (Profile.run == null && Profile.result == null);
        private ExpeditionDay Day => Profile.daily?.day;
        private RetreatPreset Preset => Rules.daily.presets[Profile.daily.preset];
        public int CombatHealth => Day?.maxHealth ?? Profile.maxHealth;
        private double CombatSpeed => Day?.attackSpeed ?? Profile.attackSpeed;
        public string EnemyName
        {
            get
            {
                if (!IsFormal) return Enemy.name;
                var run = Profile.run;
                if (run.room == Rules.rooms.Length - 1) return Rules.daily.bossName;
                var pools = Rules.daily.enemyPools;
                var pool = pools[Math.Min(pools.Length - 1, (run.depth - 1) / 5)];
                int index = (int)(((long)run.random + run.room * 3 + run.enemyIndex) % pool.Length);
                return pool[index];
            }
        }

        public int EnemyMaxHealth => IsFormal ? ScaledHealth(Rules, Profile.run.depth, Profile.run.room) :
            checked(Enemy.health * Profile.run.depth);
        public int TargetDepth => Profile.daily.targetDepth == 0 ? Preset.maxDepth : Profile.daily.targetDepth;
        public int RetreatHealth => Profile.daily.retreatHealth == 0 ? Preset.healthLine : Profile.daily.retreatHealth;
        public int MedicineHealth => Profile.daily.medicineHealth == 0 ? Preset.medicineLine : Profile.daily.medicineHealth;
        public int SpareGearCount => Profile.daily.spareGear < 0 ? Preset.spareGear : Profile.daily.spareGear;
        public int PotionsPerRun => Profile.daily.potionsPerRun < 0 ? Rules.daily.potionsPerRun : Profile.daily.potionsPerRun;
        public bool ClockWentBack(DateTimeOffset now) => IsFormal && now.UtcDateTime.Ticks < Profile.daily.simulatedThrough;

        public bool FinishTutorial(DateTimeOffset now)
        {
            if (IsFormal) return false;
            Profile.run = null;
            Profile.result = null;
            if (!Profile.equipped.ContainsKey("weapon") && Profile.inventory.GetValueOrDefault("g9") > 0)
                Equip("g9");
            Profile.daily = new DailyExpeditionState { simulatedThrough = now.UtcDateTime.Ticks };
            AdvanceDaily(now);
            return true;
        }

        public bool FinishTutorialRun()
        {
            if (IsFormal || Profile.run == null) return false;
            Settle("defeat");
            return true;
        }

        public bool ChangePreset(int index, DateTimeOffset now)
        {
            if (!IsFormal || index < 0 || index >= Rules.daily.presets.Length) return false;
            AdvanceDaily(now);
            var state = Profile.daily;
            state.preset = index;
            state.targetDepth = state.retreatHealth = state.medicineHealth = 0;
            state.pickupPriority = 0;
            state.spareGear = -1;
            return true;
        }

        public bool ChangePolicy(int depth, int retreat, int medicine, int pickup, int spare, DateTimeOffset now)
        {
            if (!IsFormal || depth < 1 || depth > 20 || retreat < 10 || retreat > 90 ||
                medicine < 10 || medicine > 90 || pickup < 0 || pickup > 4 || spare < 0 || spare > 5)
                return false;
            AdvanceDaily(now);
            var state = Profile.daily;
            state.targetDepth = depth;
            state.retreatHealth = retreat;
            state.medicineHealth = medicine;
            state.pickupPriority = pickup;
            state.spareGear = spare;
            return true;
        }

        public bool SetPotionLoad(int count)
        {
            if (!IsFormal || count < 0 || count > Rules.daily.bagCapacity) return false;
            Profile.daily.potionsPerRun = count;
            return true;
        }

        public bool BuyPotion()
        {
            if (!IsFormal || Profile.inventory.GetValueOrDefault("coin") < Rules.daily.potionPrice) return false;
            Take(Profile.inventory, "coin", Rules.daily.potionPrice);
            Add(Profile.inventory, "potion", 1);
            return true;
        }

        public bool Sell(string id)
        {
            if (!IsFormal || id == "coin" || !Rules.catalog.TryGetValue(id, out var item) || item.value <= 0 ||
                AvailableInventory(id) <= 0 || Profile.inventory.GetValueOrDefault("coin") > int.MaxValue - item.value)
                return false;
            Add(Profile.inventory, "coin", item.value);
            Take(Profile.inventory, id, 1);
            return true;
        }

        public bool AtFacilityLimit(string id)
        {
            int limit = id == "training" ? Rules.daily.trainingLevelLimit : Rules.daily.capacityLevelLimit;
            return (id == "bag" || id == "warehouse" || id == "training") &&
                Profile.facilities.GetValueOrDefault(id) >= limit;
        }

        public int AvailableInventory(string id)
        {
            int held = Profile.inventory.GetValueOrDefault(id);
            if (Day == null || Day.returned || !Rules.catalog.TryGetValue(id, out var item) || item.slot == null)
                return held;
            bool activeInStorage = Day.equipped.GetValueOrDefault(item.slot) == id &&
                Profile.equipped.GetValueOrDefault(item.slot) != id;
            return Math.Max(0, held - (activeInStorage ? 1 : 0));
        }

        // The saved cursor and rewards are written together. Both online ticking and login catch-up call this method.
        public bool AdvanceDaily(DateTimeOffset now)
        {
            if (!IsFormal || ClockWentBack(now)) return false;
            var state = Profile.daily;
            long utcNow = now.UtcDateTime.Ticks;
            int date = now.Year * 10000 + now.Month * 100 + now.Day;
            long start = new DateTimeOffset(now.Date + OpensAt, now.Offset).UtcDateTime.Ticks;
            long end = new DateTimeOffset(now.Date + ReturnsAt, now.Offset).UtcDateTime.Ticks;
            if (Day != null && Day.date > date) return false;

            bool changed = false;
            if (Day != null && Day.date < date && !Day.returned)
            {
                ReturnHome(state.simulatedThrough);
                changed = true;
            }
            if (utcNow < start || (Day?.date == date && Day.returned)) return changed;
            if (Day?.date != date && state.simulatedThrough >= end) return changed;
            long cursor = Math.Max(start, state.simulatedThrough);
            long until = Math.Min(utcNow, end);
            if (cursor < until || (utcNow >= start && utcNow < end && Day?.date != date))
            {
                if (Day?.date != date) BeginDay(date);
                if (Profile.run == null) StartFormalRun();

                double remaining = (until - cursor) / (double)TimeSpan.TicksPerSecond;
                while (remaining > 0)
                {
                    AdvanceCombat(ref remaining);
                    long eventAt = until - (long)Math.Round(remaining * TimeSpan.TicksPerSecond);
                    var run = Profile.run;
                    if (run.health == 0) RecordRun("defeat", "生命耗尽", eventAt);
                    else if (run.atGate)
                    {
                        string reason = RetreatReason(run);
                        if (reason != null) state.decision = reason;
                        if (reason == null)
                        {
                            RememberMoment(state.decision);
                            DescendAtGate();
                        }
                        else RecordRun("extracted", reason, eventAt);
                    }
                    else break;
                    if (Profile.run == null && (remaining > 0 || until < end)) StartFormalRun();
                }
                state.simulatedThrough = Math.Max(state.simulatedThrough, until);
                changed = true;
            }

            if (utcNow >= end && Day?.date == date && !Day.returned)
            {
                ReturnHome(end);
                state.simulatedThrough = Math.Max(state.simulatedThrough, end);
                changed = true;
            }
            return changed;
        }

        private void BeginDay(int date)
        {
            var rules = Rules.daily;
            int training = Math.Min(rules.trainingLevelLimit, Profile.facilities.GetValueOrDefault("training"));
            double multiplier = 1 + training * rules.trainingBonus;
            var state = Profile.daily;
            var day = new ExpeditionDay {
                date = date,
                baseHealth = Profile.maxHealth,
                baseAttack = Profile.attack,
                baseDefense = Profile.defense,
                baseSpeed = Profile.attackSpeed,
                trainingMultiplier = multiplier,
                critRate = Profile.critPercent,
                critDamage = Profile.critDamagePercent,
                lossRandom = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0) | 1u,
                bagCapacity = rules.bagCapacity + rules.bagPerLevel * Math.Min(rules.capacityLevelLimit, Profile.facilities.GetValueOrDefault("bag")),
                warehouseCapacity = rules.warehouseCapacity + rules.warehousePerLevel * Math.Min(rules.capacityLevelLimit, Profile.facilities.GetValueOrDefault("warehouse")),
                equipped = new Dictionary<string, string>(Profile.equipped),
                potionsRemaining = Math.Min(rules.initialSupplyLimit, Profile.inventory.GetValueOrDefault("potion"))
            };
            state.previousDay = state.day;
            state.day = day;
            state.decision = null;
            if (day.potionsRemaining > 0) Take(Profile.inventory, "potion", day.potionsRemaining);
            day.potionLoad = PotionsPerRun;
            day.spares = ReserveSpares(SpareGearCount);
            UpdateCombatStats();
        }

        private Dictionary<string, int> ReserveSpares(int count)
        {
            var spares = new Dictionary<string, int>();
            foreach (var candidate in Profile.inventory
                .Where(x => x.Value > 0 && Rules.catalog.TryGetValue(x.Key, out var item) && item.slot != null)
                .OrderByDescending(x => Rules.catalog[x.Key].value).ThenBy(x => x.Key, StringComparer.Ordinal)
                .ToArray())
            {
                if (count == 0) break;
                int selected = Math.Min(candidate.Value, count);
                Add(spares, candidate.Key, selected);
                Take(Profile.inventory, candidate.Key, selected);
                count -= selected;
            }
            return spares;
        }

        private void UpdateCombatStats()
        {
            var gear = Day.equipped.Values.Select(id => Rules.catalog[id]).ToArray();
            Day.maxHealth = Whole((Day.baseHealth + gear.Sum(item => (double)item.hp)) * Day.trainingMultiplier);
            Day.attack = Whole((Day.baseAttack + gear.Sum(item => (double)item.atk)) * Day.trainingMultiplier);
            Day.defense = Whole((Day.baseDefense + gear.Sum(item => (double)item.def)) * Day.trainingMultiplier, 0);
            Day.attackSpeed = Math.Min(3, Day.baseSpeed * (1 + gear.Sum(item => item.speed)) * Day.trainingMultiplier);
        }

        private void StartFormalRun()
        {
            int potions = Math.Min(Day.potionLoad, Day.potionsRemaining);
            Day.potionsRemaining -= potions;
            Profile.daily.potionsAtStart = potions;
            StartRun(potions);
        }

        private void ReturnHome(long at)
        {
            if (Profile.run != null) RecordRun("cutoff", "18:00 归途结算 · 本趟未撤离", at);
            foreach (var pair in Day.warehouse) Add(Profile.inventory, pair.Key, pair.Value);
            foreach (var pair in Day.spares) Add(Profile.inventory, pair.Key, pair.Value);
            if (Day.potionsRemaining > 0) Add(Profile.inventory, "potion", Day.potionsRemaining);
            Day.received = new Dictionary<string, int>(Day.warehouse);
            Day.warehouse.Clear();
            Day.warehouseOrder.Clear();
            Day.spares.Clear();
            Day.potionsRemaining = 0;
            Day.returned = true;
        }

        private void RecordRun(string kind, string reason, long at)
        {
            var run = Profile.run;
            string lostGear = kind == "defeat" ? LoseGear() : null;
            if (kind == "extracted")
                foreach (string id in run.bagOrder)
                    Day.discardedItems += Put(Day.warehouse, Day.warehouseOrder, Day.warehouseCapacity, id, run.bag[id], 0).count;

            Day.reports.Add(new ExpeditionReport { kind = kind, reason = reason, depth = run.depth, room = run.room,
                items = new Dictionary<string, int>(run.bag), finishedAt = at, lostGear = lostGear,
                moments = Day.reports.Count == 0 ? new List<string>(run.moments) { reason } : null });
            Profile.daily.decision = reason;
            Profile.lastOutcome = $"{run.depth}-{run.room + 1} · {reason}";
            Profile.run = null;
        }

        private string LoseGear()
        {
            var equipment = Day.equipped.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray();
            int count = equipment.Length + Day.spares.Values.Sum();
            if (count == 0 || Preset.lossPercent == 0 || NextLossDraw() >= Preset.lossPercent / 100.0) return null;
            int index = (int)(NextLossDraw() * count);
            if (index < equipment.Length)
            {
                var chosen = equipment[index];
                Day.equipped.Remove(chosen.Key);
                if (Profile.equipped.GetValueOrDefault(chosen.Key) == chosen.Value)
                    Profile.equipped.Remove(chosen.Key);
                else if (Profile.inventory.GetValueOrDefault(chosen.Value) > 0) Take(Profile.inventory, chosen.Value, 1);
                ReplaceLostGear(chosen.Key);
                UpdateCombatStats();
                return chosen.Value;
            }

            index -= equipment.Length;
            foreach (var spare in Day.spares.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (index < spare.Value)
                {
                    Take(Day.spares, spare.Key, 1);
                    return spare.Key;
                }
                index -= spare.Value;
            }
            return null;
        }

        private double NextLossDraw() => NextRandom(ref Day.lossRandom) / ((double)uint.MaxValue + 1);

        private void ReplaceLostGear(string slot)
        {
            // Today's loadout can only draw from the spares brought through the gate.
            string spare = Day.spares.Keys.Where(id => Rules.catalog[id].slot == slot)
                .OrderByDescending(id => Rules.catalog[id].value).ThenBy(id => id, StringComparer.Ordinal).FirstOrDefault();
            if (spare == null) return;
            Take(Day.spares, spare, 1);
            Day.equipped[slot] = spare;
            if (!Profile.equipped.ContainsKey(slot)) Profile.equipped[slot] = spare;
            else Add(Profile.inventory, spare, 1);
        }

        private string RetreatReason(RunState run)
        {
            double hp = run.health / (double)Day.maxHealth;
            if (hp * 100 < RetreatHealth) return $"撤离 · 血量低于 {RetreatHealth}%";
            if (run.depth >= TargetDepth) return $"撤离 · 已到达第 {TargetDepth} 层";
            int potions = run.bag.GetValueOrDefault("potion");
            double rating = Day.attack * Day.attackSpeed * CritMultiplier(Day) *
                (Day.maxHealth + (double)potions * Rules.catalog["potion"].healing) / 1000;
            double demand = FloorDifficulty(run.depth + 1);
            double difficulty = Math.Min(1, demand / rating / 2);
            double value = Math.Min(1, run.bag.Sum(x => (double)Rules.catalog[x.Key].value * x.Value) /
                (Day.bagCapacity * Rules.daily.averageItemValue));
            double condition = 1 - (0.6 * hp + 0.4 * Math.Min(1, rating / demand));
            double supplies = Profile.daily.potionsAtStart == 0 ? (potions > 0 ? 0 : 1) :
                1 - Math.Min(1, potions / (double)Profile.daily.potionsAtStart);
            double risk = Preset.difficulty * difficulty + Preset.value * value +
                Preset.condition * condition + Preset.supplies * supplies;
            string comparison = $"风险 {risk:0.00} / 门槛 {Preset.threshold:0.00}";
            if (risk >= Preset.threshold) return "撤离 · " + comparison;
            Profile.daily.decision = "继续深入 · " + comparison;
            return null;
        }

        private double FloorDifficulty(int depth)
        {
            double total = 0;
            for (int i = 0; i < Rules.rooms.Length; i++)
            {
                int count = Rules.rooms[i].count;
                double room = (double)ScaledHealth(Rules, depth, i) * ScaledAttack(depth, i) * count * count * count / 1000;
                total += i == Rules.rooms.Length - 1 ? room * Rules.daily.bossWeight : room;
            }
            return Math.Max(0.01, total);
        }

        internal static int ScaledHealth(ExpeditionRules rules, int depth, int room) =>
            Whole(rules.rooms[room].health * (1 + (depth - 1) * rules.daily.floorGrowth) * rules.daily.roomScale[room]);

        private double ScaledAttack(int depth, int room) => Rules.rooms[room].attack * (1 + (depth - 1) * Rules.daily.floorGrowth);

        private static double CritMultiplier(ExpeditionDay day) => 1 + day.critRate / 100.0 * (day.critDamage / 100.0 - 1);
        private static int Whole(double value, int minimum = 1) => (int)Math.Min(int.MaxValue, Math.Max(minimum, Math.Round(value)));

        private static int WholeDamage(double damage, ref double remainder)
        {
            double value = Math.Min(int.MaxValue, Math.Max(1, damage) + remainder);
            int whole = (int)value;
            remainder = value - whole;
            return whole;
        }

        private int ExpectedDrop(string id, int hundredths)
        {
            int total = Day.dropRemainder.GetValueOrDefault(id) + hundredths;
            Day.dropRemainder[id] = total % 100;
            return total / 100;
        }

        private void ApplySecondaryDrops(RunState run)
        {
            foreach (var drop in Rules.daily.secondaryDrops)
            {
                if (drop.room != run.room) continue;
                int count = ExpectedDrop(drop.item, drop.chance);
                if (count == 0) continue;
                Feedback += $"   +{Rules.ItemName(drop.item)} ×{count}";
                AppendDiscard(Put(run.bag, run.bagOrder, Day.bagCapacity, drop.item, count, Profile.daily.pickupPriority));
            }
        }

        private void RememberMoment(string message)
        {
            if (Day.reports.Count == 0 && Profile.run.moments.Count < 24) Profile.run.moments.Add(message);
        }

        private void AppendDiscard((string id, int count) discarded)
        {
            if (discarded.count != 0) Feedback += $"   ·   丢弃 {Rules.ItemName(discarded.id)} ×{discarded.count}";
        }

        // Inventory and the grid share one slot per item ID. Compare complete stacks before replacing one.
        private (string id, int count) Put(Dictionary<string, int> slots, List<string> order, int capacity, string id, int count, int priority)
        {
            if (slots.ContainsKey(id) || slots.Count < capacity)
            {
                if (!slots.ContainsKey(id)) order.Add(id);
                Add(slots, id, count);
                return default;
            }

            string cheapest = order.OrderBy(key => PickupValue(key, slots[key], priority)).First();
            int quantity = slots[cheapest];
            if (PickupValue(id, count, priority) <= PickupValue(cheapest, quantity, priority)) return (id, count);
            slots.Remove(cheapest);
            order.Remove(cheapest);
            slots.Add(id, count);
            order.Add(id);
            return (cheapest, quantity);
        }

        private double PickupValue(string id, int count, int priority)
        {
            var item = Rules.catalog[id];
            bool preferred = priority == 2 && item.type == "材料" ||
                priority == 3 && item.slot != null || priority == 4 && item.type == "收集品";
            return (double)item.value * count * (preferred ? 2 : 1);
        }

        private static void Take(Dictionary<string, int> items, string id, int count)
        {
            int remaining = items[id] - count;
            if (remaining == 0) items.Remove(id);
            else items[id] = remaining;
        }
    }
}
