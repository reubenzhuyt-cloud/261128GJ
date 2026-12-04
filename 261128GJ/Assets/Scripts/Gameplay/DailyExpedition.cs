using System;
using System.Collections.Generic;
using System.Linq;
using ExpeditionAnew.Core;

namespace ExpeditionAnew.Gameplay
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
        private double CombatSpeed => Math.Min(Rules.daily.combat.attackSpeedCap, Day?.attackSpeed ?? Profile.attackSpeed);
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

        public int EnemyMaxHealth => ExpeditionMath.ScaledHealth(Rules, Profile.run.depth, Profile.run.room);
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
            Profile.daily = new DailyExpeditionState {
                simulatedThrough = now.UtcDateTime.Ticks,
                preset = Rules.daily.defaultPreset
            };
            AdvanceDaily(now);
            return true;
        }

        public bool FinishTutorialRun()
        {
            if (IsFormal || Profile.run == null) return false;
            Settle("defeat");
            return true;
        }

        /// <summary>门后自动推进的**生效值**：存档里写过就以存档为准，否则回落规则默认。</summary>
        public bool AutoAdvanceEnabled => Profile.autoAdvance ?? Rules.daily.decision.autoAdvance;

        /// <summary>
        /// 切换门后自动推进。只写存档字段（下次 <c>Save</c> 落盘），不改规则对象，
        /// 因此同一进程里多次切换不会污染共享的 <see cref="Rules"/>。返回是否有变化。
        /// </summary>
        public bool SetAutoAdvance(bool enabled)
        {
            if (Profile.autoAdvance == enabled) return false;
            Profile.autoAdvance = enabled;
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
            var policy = Rules.daily.policy;
            if (!IsFormal || depth < 1 || depth > policy.maxDepth ||
                retreat < policy.minHealth || retreat > policy.maxHealth ||
                medicine < policy.minHealth || medicine > policy.maxHealth ||
                pickup < 0 || pickup > policy.maxPickupPriority ||
                spare < 0 || spare > policy.maxSpareGear)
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
            if (!IsFormal || Profile.coinBalance < Rules.daily.potionPrice) return false;
            if (!Profile.TrySpendCoins(Rules.daily.potionPrice)) return false;
            Add(Profile.inventory, "potion", 1);
            return true;
        }

        public bool Sell(string id)
        {
            if (!IsFormal || id == "coin" || !Rules.catalog.TryGetValue(id, out var item) || item.value <= 0 ||
                AvailableInventory(id) <= 0 || Profile.coinBalance > int.MaxValue - item.value)
                return false;
            Profile.AddCoins(item.value);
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
                        string reason = GateDecision(run);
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
                // 损失流仍用 Guid：它只影响表现层损失，不参与在线-离线一致性对账。
                lossRandom = BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0) | 1u,
                bagCapacity = rules.bagCapacity + rules.bagPerLevel * Math.Min(rules.capacityLevelLimit, Profile.facilities.GetValueOrDefault("bag")),
                warehouseCapacity = rules.warehouseCapacity + rules.warehousePerLevel * Math.Min(rules.capacityLevelLimit, Profile.facilities.GetValueOrDefault("warehouse")),
                equipped = new Dictionary<string, string>(Profile.equipped),
                potionsRemaining = Math.Min(rules.initialSupplyLimit, Profile.inventory.GetValueOrDefault("potion"))
            };
            SeedDailyStreams(day);
            state.previousDay = state.day;
            state.day = day;
            state.decision = null;
            if (day.potionsRemaining > 0) Take(Profile.inventory, "potion", day.potionsRemaining);
            day.potionLoad = PotionsPerRun;
            day.spares = ReserveSpares(SpareGearCount);
            UpdateCombatStats();
        }

        /// <summary>
        /// 两条按日期确定性播种的随机流的**唯一**播种口径：日期 / 当日基础攻击 / 当日背包容量。
        /// <see cref="BeginDay"/> 与旧档惰性回退都走这里，因此「同一天、同 baseAttack、同 bagCapacity」
        /// 的新档与旧档首趟抽取必然一致（背包设施升级后 <c>Day.bagCapacity</c> 与
        /// <c>rules.bagCapacity</c> 不同，任一侧各写一份派生就会分叉）。只补零值游标，已播种的不动。
        /// 两条流用各自的盐区分（<c>DeriveDropSeed</c> / <c>DeriveDecisionSeed</c>），互不干扰。
        /// </summary>
        private static void SeedDailyStreams(ExpeditionDay day)
        {
            if (day.dropRandom == 0)
                day.dropRandom = ExpeditionDay.DeriveDropSeed(day.date, day.baseAttack, day.bagCapacity);
            if (day.decisionRandom == 0)
                day.decisionRandom = ExpeditionDay.DeriveDecisionSeed(day.date, day.baseAttack, day.bagCapacity);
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
            Day.maxHealth = ExpeditionMath.Whole((Day.baseHealth + gear.Sum(item => (double)item.hp)) * Day.trainingMultiplier);
            Day.attack = ExpeditionMath.Whole((Day.baseAttack + gear.Sum(item => (double)item.atk)) * Day.trainingMultiplier);
            Day.defense = ExpeditionMath.Whole((Day.baseDefense + gear.Sum(item => (double)item.def)) * Day.trainingMultiplier, 0);
            Day.attackSpeed = Math.Min(Rules.daily.combat.attackSpeedCap, Day.baseSpeed * (1 + gear.Sum(item => item.speed)) * Day.trainingMultiplier);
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
            // 王国币已在击杀时进钱包，从不进 bag/warehouse，因此这里的搬运循环天然只含实物物品。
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
                // bag 里的实物逐件搬进仓库；王国币已进钱包（ExpeditionGame.DefeatEnemy），不会出现在这里。
                foreach (string id in run.bagOrder)
                    Day.discardedItems += Put(Day.warehouse, Day.warehouseOrder, Day.warehouseCapacity, id, run.bag[id], 0).count;

            Day.reports.Add(new ExpeditionReport { kind = kind, reason = reason, depth = run.depth, room = run.room,
                items = new Dictionary<string, int>(run.bag), finishedAt = at, lostGear = lostGear,
                moments = Day.reports.Count == 0 ? new List<string>(run.moments) { reason } : null });
            Profile.daily.decision = reason;
            Profile.lastOutcome = $"{run.depth}-{run.room + 1} · {reason}";
            // 正式局的结算也要进事件流，UI 才能在归途/失败时收到与教程局同样形状的一个节拍。
            Emit(CombatEventType.Settled, -1, detail: $"{kind} {reason}");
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
            string hard = HardRetreatReason(run);
            if (hard != null) return hard;
            var score = RiskScore(run, Preset);
            string comparison = $"风险 {score.risk:0.00} / 门槛 {score.threshold:0.00}";
            if (score.risk >= score.threshold) return "撤离 · " + comparison;
            Profile.daily.decision = "继续深入 · " + comparison;
            return null;
        }

        /// <summary>血量线与目标层是硬门槛，概率抽样不得越过它们。</summary>
        private string HardRetreatReason(RunState run)
        {
            if (run.health / (double)Day.maxHealth * 100 < RetreatHealth) return $"撤离 · 血量低于 {RetreatHealth}%";
            if (run.depth >= TargetDepth) return $"撤离 · 已到达第 {TargetDepth} 层";
            return null;
        }

        /// <summary>
        /// 门后的实际决策：<c>daily.decision.autoAdvance</c> 为 <c>false</c> 时原样走
        /// <see cref="RetreatReason"/>（风险 >= 门槛即撤离，行为与引入开关前完全一致）；
        /// 为 <c>true</c> 时按 <see cref="DecisionMath.ContinueProbability"/> 的概率用
        /// <see cref="ExpeditionDay.decisionRandom"/> 做一次确定性抽样决定继续/撤离。
        ///
        /// 硬门槛（血量线、目标层）两条路径都先判定，抽样只替换「风险 vs 门槛」这一档比较。
        /// 决策文案与 <see cref="RetreatReason"/> 同源，不另造第二套。
        /// </summary>
        private string GateDecision(RunState run)
        {
            if (!AutoAdvanceEnabled) return RetreatReason(run);
            string hard = HardRetreatReason(run);
            if (hard != null) return hard;

            var score = RiskScore(run, Preset);
            string comparison = $"风险 {score.risk:0.00} / 门槛 {score.threshold:0.00}";
            double probability = DecisionMath.ContinueProbability(
                score.threshold, score.risk, Rules.daily.decision.probabilityGain);
            SeedDailyStreams(Day);
            double sample = NextRandom(ref Day.decisionRandom) / ((double)uint.MaxValue + 1);
            if (!DecisionMath.ShouldContinue(probability, sample)) return "撤离 · " + comparison;
            Profile.daily.decision = "继续深入 · " + comparison;
            return null;
        }

        /// <summary>
        /// 只读决策预测：与 <see cref="RetreatReason"/> 共用同一份风险评分，但**不推进时间、不写存档、
        /// 不修改 decision**，供 UI 展示「当前继续概率」。
        /// 只有正式局且存在进行中的远征时 <see cref="DecisionForecast.HasForecast"/> 才为真；
        /// 其余情况概率的 0 只是缺省值，UI 必须按无效处理（否则会被读成「0% 一定撤离」）。
        /// </summary>
        public DecisionForecast Evaluate(DateTime now)
        {
            if (!IsFormal) return default;
            var state = Profile.daily;
            int index = Math.Clamp(state.preset, 0, Rules.daily.presets.Length - 1);
            var preset = Rules.daily.presets[index];
            var forecast = new DecisionForecast
            {
                PresetIndex = index,
                Threshold = (float)preset.threshold,
                Reason = state.decision ?? string.Empty
            };

            var run = Profile.run;
            if (run == null || Day == null) return forecast;

            forecast.Risk = (float)RiskScore(run, preset).risk;
            forecast.ContinueProbability = DecisionMath.ContinueProbability(
                preset.threshold, forecast.Risk, Rules.daily.decision.probabilityGain);
            forecast.HasForecast = true;
            return forecast;
        }

        /// <summary>
        /// 风险评分（撤离/继续的唯一口径）。<see cref="RetreatReason"/> 与 <see cref="Evaluate"/> 都只走这里，
        /// 任何一侧都不允许复制公式。
        /// </summary>
        private (double risk, double threshold) RiskScore(RunState run, RetreatPreset preset)
        {
            double hp = run.health / (double)Day.maxHealth;
            int potions = run.bag.GetValueOrDefault("potion");
            var ratingTuning = Rules.daily.rating;
            double rating = Day.attack * Day.attackSpeed * ExpeditionMath.CritMultiplier(Day, Rules.daily.combat.percentScale) *
                (Day.maxHealth + (double)potions * Rules.catalog["potion"].healing) / ratingTuning.potionHpDivisor;
            double demand = FloorDifficulty(run.depth + 1);
            double difficulty = Math.Min(1, demand / rating / ratingTuning.difficultyDivisor);
            double value = Math.Min(1, run.bag.Sum(x => (double)Rules.catalog[x.Key].value * x.Value) /
                (Day.bagCapacity * Rules.daily.averageItemValue));
            double condition = 1 - (ratingTuning.hpWeight * hp + ratingTuning.ratingWeight * Math.Min(1, rating / demand));
            // 补给百分比以「本趟实际带了多少」为分母。旧档可能从未写过 potionsAtStart（0），
            // 此时回落规则起始补给并至少取 1，避免把「没初始化」误读成「补给耗尽 = 1」。
            double baseline = Profile.daily.potionsAtStart > 0
                ? Profile.daily.potionsAtStart
                : Math.Max(1, Rules.daily.combat.startSupply);
            double supplies = 1 - Math.Min(1, potions / baseline);
            double risk = preset.difficulty * difficulty + preset.value * value +
                preset.condition * condition + preset.supplies * supplies;
            return (risk, preset.threshold);
        }

        private double FloorDifficulty(int depth)
        {
            double total = 0;
            for (int i = 0; i < Rules.rooms.Length; i++)
            {
                int count = Rules.rooms[i].count;
                double room = (double)ExpeditionMath.ScaledHealth(Rules, depth, i) *
                    ExpeditionMath.ScaledAttack(Rules, depth, i) * count * count * count / Rules.daily.rating.floorDivisor;
                total += i == Rules.rooms.Length - 1 ? room * Rules.daily.bossWeight : room;
            }
            return Math.Max(Rules.daily.rating.minFloorDifficulty, total);
        }

        private int ExpectedDrop(string id, int hundredths)
        {
            int total = Day.dropRemainder.GetValueOrDefault(id) + hundredths;
            Day.dropRemainder[id] = total % 100;
            return total / 100;
        }

        /// <summary>
        /// 掉落门控通过后的取物：优先在 <c>daily.drop.pools</c> 里按当前房间（下标 = <c>run.room</c>）
        /// 按权重抽一件；池整段缺失、该间池为空、或抽出非法下标时回退房间固定掉落
        /// <paramref name="fallback"/>，即扩展前的单件行为。
        ///
        /// 随机数来自 <see cref="ExpeditionDay.dropRandom"/> 这条**按日期确定性播种**的 xorshift 流：
        /// 不读 <c>run.random</c>（它由 <c>Guid</c> 播种，跨趟会分叉），也不用
        /// <c>UnityEngine.Random</c>，因此同一存档的在线推进与离线补算必然同序同结果。
        /// 只在门控通过后消耗一次，未掉落不推进游标。
        /// </summary>
        private string RollDropId(RunState run, string fallback)
        {
            var pools = Rules.daily.drop.pools;
            if (pools == null || run.room < 0 || run.room >= pools.Length) return fallback;
            var pool = pools[run.room];
            if (pool == null || pool.Length == 0) return fallback;

            SeedDailyStreams(Day);
            uint draw = NextRandom(ref Day.dropRandom);
            int index = DropMath.Pick(DropMath.Weights(pool), draw);
            return index < 0 || index >= pool.Length ? fallback : pool[index].itemId;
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
            if (Day.reports.Count == 0 && Profile.run.moments.Count < Rules.daily.loot.maxMoments) Profile.run.moments.Add(message);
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
            return (double)item.value * count * (preferred ? Rules.daily.loot.preferenceMultiplier : 1);
        }

        private static void Take(Dictionary<string, int> items, string id, int count)
        {
            int remaining = items[id] - count;
            if (remaining == 0) items.Remove(id);
            else items[id] = remaining;
        }
    }
}
