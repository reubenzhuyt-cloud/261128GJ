using System;
using System.Collections.Generic;
using System.Linq;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.Gameplay
{
    public sealed partial class ExpeditionGame
    {
        /// <summary>事件队列上限：UI 每帧消费，旧事件只服务重连对齐，没必要无限增长。</summary>
        private const int MaxCombatEvents = 256;

        private readonly List<CombatEvent> combatEvents = new(MaxCombatEvents + 1);
        private long combatSequence;

        /// <summary>正式局补算（AdvanceDaily 一次推演数小时）时抑制逐条战斗日志，只留汇总。</summary>
        private bool suppressCombatLog;

        public PlayerProfile Profile { get; }
        public ExpeditionRules Rules { get; }
        public string Feedback { get; private set; } = "";
        public Encounter Enemy => Rules.rooms[Profile.run.room];

        /// <summary>已产生的事件总数（单调递增）。UI 用它作游标，可检测漏读。</summary>
        public long CombatSequence => combatSequence;

        /// <summary>把序号大于 <paramref name="sequence"/> 的事件按发生顺序复制到 <paramref name="into"/>。</summary>
        public void CopyCombatEventsAfter(long sequence, List<CombatEvent> into)
        {
            if (into == null) return;
            for (int i = 0; i < combatEvents.Count; i++)
                if (combatEvents[i].Sequence > sequence) into.Add(combatEvents[i]);
        }

        /// <summary>是否有比 <paramref name="sequence"/> 更新的事件。</summary>
        public bool HasCombatEventsAfter(long sequence) =>
            combatEvents.Count > 0 && combatEvents[combatEvents.Count - 1].Sequence > sequence;

        private void Emit(CombatEventType type, int targetIndex, int damage = 0, bool crit = false, bool killed = false,
            string detail = null)
        {
            var run = Profile.run;
            combatSequence++;
            var evt = CombatEvent.Create(combatSequence, type, targetIndex, damage, crit, killed,
                run == null ? 0 : Enemy.count - run.enemyIndex,
                run == null ? 0 : Enemy.count,
                run?.enemyHealth ?? 0, run == null ? 0 : EnemyMaxHealth,
                run?.health ?? CombatHealth, CombatHealth,
                run?.room ?? 0, run?.depth ?? 0, run?.enemyIndex ?? 0,
                run == null ? string.Empty : EnemyName, detail);

            combatEvents.Add(evt);
            if (combatEvents.Count > MaxCombatEvents) combatEvents.RemoveAt(0);
            if (!suppressCombatLog) GameLog.Combat(evt.Sequence, Describe(evt));
        }

        /// <summary>统一战斗日志文案：每条都能直接对账「谁被打、打了多少、还剩多少」。</summary>
        private string Describe(in CombatEvent evt)
        {
            switch (evt.Type)
            {
                case CombatEventType.RunStarted:
                    return $"开趟 seed={Profile.run?.random ?? 0} depth={evt.Depth} room={evt.Room + 1} " +
                           $"enemies={evt.EnemyCount} {evt.Detail}";
                case CombatEventType.EncounterStarted:
                    return $"进房 {evt.Depth}-{evt.Room + 1} {evt.RoomName} enemies={evt.EnemyCount} " +
                           $"hp={evt.EnemyMaxHp} {evt.Detail}";
                case CombatEventType.HeroAttacked:
                    return $"主角攻击 target={evt.TargetIndex} dmg={evt.Damage}{(evt.Crit ? " crit" : string.Empty)} " +
                           $"{evt.Detail} enemyHp={evt.EnemyHp}/{evt.EnemyMaxHp} killed={evt.Killed}";
                case CombatEventType.EnemyAttacked:
                    return $"怪物攻击 alive={evt.AliveCount} dmg={evt.Damage} heroHp={evt.HeroHp}/{evt.HeroMaxHp}";
                case CombatEventType.EnemyKilled:
                    return $"击杀 index={evt.TargetIndex} {evt.Detail}";
                case CombatEventType.RoomCleared:
                    return $"过关 {evt.Depth}-{evt.Room + 1} heroHp={evt.HeroHp}/{evt.HeroMaxHp}";
                case CombatEventType.Descended:
                    return $"下层 depth={evt.Depth} room={evt.Room + 1}";
                case CombatEventType.AtGate:
                    return $"到达首领门 depth={evt.Depth} heroHp={evt.HeroHp}/{evt.HeroMaxHp}";
                case CombatEventType.Settled:
                    return $"结算 {evt.Detail} depth={evt.Depth} room={evt.Room + 1}";
                case CombatEventType.PotionUsed:
                    return $"使用生命泉 healed={evt.Damage} heroHp={evt.HeroHp}/{evt.HeroMaxHp}";
                default:
                    return evt.Type.ToString();
            }
        }

        public ExpeditionGame(PlayerProfile profile, ExpeditionRules rules)
        {
            profile.Validate(rules);
            Profile = profile;
            Rules = rules;
            if (!profile.outfitted)
            {
                foreach (var item in rules.catalog.Where(p => p.Value.slot != null && p.Value.starter)) Add(profile.inventory, item.Key, 1);
                profile.outfitted = true;
            }
            if (!profile.starterSwordIssued && rules.catalog.ContainsKey("g9"))
            {
                if (profile.inventory.GetValueOrDefault("g9") == 0 && !profile.equipped.ContainsValue("g9"))
                    Add(profile.inventory, "g9", 1);
                profile.starterSwordIssued = true;
            }
        }

        public bool Enter()
        {
            if (IsFormal || Profile.run != null || Profile.result != null) return false;
            StartRun(Rules.daily.combat.startSupply);
            return true;
        }

        private void StartRun(int potions)
        {
            var guid = Guid.NewGuid();
            Profile.run = new RunState {
                id = guid.ToString("N"), health = CombatHealth, untilPlayer = 1 / CombatSpeed,
                random = BitConverter.ToUInt32(guid.ToByteArray(), 0) | 1u
            };
            Profile.expeditionCount++;
            if (potions > 0)
            {
                Profile.run.bag["potion"] = potions;
                Profile.run.bagOrder.Add("potion");
            }
            if (IsFormal) RememberMoment($"满血出发 · 生命泉 {potions} 瓶");
            HealBeforeRoom();
            Emit(CombatEventType.RunStarted, -1, detail: IsFormal ? $"策略={Preset.name}" : "教程");
            Spawn();
            Feedback = "进入裂隙";
        }

        private void Spawn()
        {
            Profile.run.enemyHealth = EnemyMaxHealth;
            Profile.run.untilEnemy = 1;
            if (IsFormal && Profile.run.enemyIndex == 0)
                RememberMoment($"{Profile.run.depth}-{Profile.run.room + 1} · 遭遇{EnemyName}");
            // 新怪入场即一个战斗节拍：UI 据此摆好槽位、重置血条，不必再靠快照 diff 推断。
            if (Profile.run.enemyIndex == 0)
                Emit(CombatEventType.EncounterStarted, 0,
                    detail: $"atk={ExpeditionMath.Whole(ExpeditionMath.ScaledAttack(Rules, Profile.run.depth, Profile.run.room))} " +
                            $"def={Enemy.defense}");
        }

        // Attack clocks use event time so frame rate never changes the order of hits.
        public bool Advance(double seconds)
        {
            return !IsFormal && AdvanceCombat(ref seconds);
        }

        private bool AdvanceCombat(ref double seconds)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds)) return false;
            bool changed = false;
            while (seconds > 0 && Profile.run != null && !Profile.run.atGate)
            {
                var run = Profile.run;
                double step = Math.Min(seconds, Math.Min(run.untilPlayer, run.untilEnemy));
                seconds -= step;
                run.untilPlayer -= step;
                run.untilEnemy -= step;
                if (run.untilPlayer <= 0)
                {
                    changed = true;
                    run.untilPlayer = 1 / CombatSpeed;
                    bool critical = !IsFormal && Roll(run) < Profile.critPercent;
                    int targetIndex = run.enemyIndex;
                    int enemyDefense = Enemy.defense;
                    int hit = IsFormal
                        ? ExpeditionMath.WholeDamage(Day.attack * Rules.daily.defenseConstant / (Enemy.defense + Rules.daily.defenseConstant) *
                            ExpeditionMath.CritMultiplier(Day, Rules.daily.combat.percentScale), ref run.attackRemainder, Rules.daily.combat.minDamage)
                        : Damage(Attack, Enemy.defense, critical ? Profile.critDamagePercent : Rules.daily.combat.normalDamagePercent);
                    run.enemyHealth = Math.Max(0, run.enemyHealth - hit);
                    bool killed = run.enemyHealth == 0;
                    Feedback = critical ? $"暴击  −{hit}" : $"命中  −{hit}";
                    if (killed)
                    {
                        // 致命击必须先作为 HeroAttacked 落到「被扣血的那只」上，再由 DefeatEnemy 推进目标；
                        // 顺序反了 UI 会把 Hit 播到下一个目标身上。
                        Emit(CombatEventType.HeroAttacked, targetIndex, hit, critical, true,
                            $"atk={(IsFormal ? Day.attack : Attack)} def={enemyDefense} min={Rules.daily.combat.minDamage}");
                        DefeatEnemy(run);
                        continue;
                    }

                    Emit(CombatEventType.HeroAttacked, targetIndex, hit, critical, false,
                        $"atk={(IsFormal ? Day.attack : Attack)} def={enemyDefense} min={Rules.daily.combat.minDamage}");
                }
                if (run.untilEnemy <= 0)
                {
                    changed = true;
                    run.untilEnemy = 1;
                    // Every living enemy in the room swings on this tick: the shared clock is in phase for all of them.
                    int alive = Enemy.count - run.enemyIndex;
                    if (alive > 0)
                    {
                        double each = ExpeditionMath.ScaledAttack(Rules, run.depth, run.room);
                        int hit = IsFormal
                            ? ExpeditionMath.WholeDamage(each * Rules.daily.defenseConstant / (Day.defense + Rules.daily.defenseConstant) * alive,
                                ref run.damageRemainder, Rules.daily.combat.minDamage)
                            : (int)Math.Min(int.MaxValue,
                                (long)Damage(ExpeditionMath.Whole(each), Defense, Rules.daily.combat.normalDamagePercent) * alive);
                        run.health = Math.Max(0, run.health - hit);
                        Feedback = step > 0 && run.untilPlayer == 1 / CombatSpeed
                            ? $"{Feedback}   ·   受击  −{hit}" : $"受击  −{hit}";
                        Emit(CombatEventType.EnemyAttacked, run.enemyIndex, hit,
                            detail: $"each={ExpeditionMath.Whole(each)} def={(IsFormal ? Day.defense : Defense)}");
                        if (run.health == 0 && !IsFormal) Settle("defeat");
                        if (run.health == 0) break;
                    }
                }
            }
            return changed;
        }

        // Ratio mitigation keeps high-DEF targets beatable; `percent` still scales the result (crit / normal).
        private int Damage(int attack, int defense, int percent)
        {
            double mitigated = attack * Rules.daily.defenseConstant / (defense + Rules.daily.defenseConstant);
            return (int)Math.Min(int.MaxValue,
                Math.Max(Rules.daily.combat.minDamage, mitigated * percent / Rules.daily.combat.percentScale));
        }

        private static uint Roll(RunState run) => NextRandom(ref run.random) % 100;

        private static uint NextRandom(ref uint state)
        {
            uint x = state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            state = x;
            return x;
        }

        private void DefeatEnemy(RunState run)
        {
            int deadIndex = run.enemyIndex;
            int coins = (IsFormal
                ? Rules.daily.drop.coinBase
                : Rules.daily.drop.coinTutorialBase + (int)(Roll(run) % Rules.daily.drop.coinTutorialRoll))
                + run.depth;
            int chance = run.room == 4
                ? Rules.daily.drop.bossChancePercent
                : Math.Min(Rules.daily.drop.maxChancePercent,
                    Rules.daily.drop.baseChancePercent + run.depth * Rules.daily.drop.chancePerDepthPercent);
            Feedback = $"+王国币 ×{coins}";
            string drops = $"coin×{coins}";
            // 王国币直接进钱包，不占背包格、不参与丢弃/搬运；掉落串仍保留 coin×N 供跳字使用。
            Profile.AddCoins(coins);
            if (IsFormal)
            {
                int count = ExpectedDrop(Enemy.drop, Enemy.quantity * chance);
                if (count > 0)
                {
                    string dropped = RollDropId(run, Enemy.drop);
                    Feedback += $"   +{Rules.ItemName(dropped)} ×{count}";
                    drops += $" {dropped}×{count}";
                    AppendDiscard(Put(run.bag, run.bagOrder, Day.bagCapacity, dropped, count, Profile.daily.pickupPriority));
                }
                ApplySecondaryDrops(run);
            }
            else
            {
                if (run.room == Rules.rooms.Length - 1 || Roll(run) < chance)
                {
                    Add(run.bag, Enemy.drop, Enemy.quantity);
                    Feedback += $"   +{Rules.ItemName(Enemy.drop)} ×{Enemy.quantity}";
                    drops += $" {Enemy.drop}×{Enemy.quantity}";
                }
            }

            // 死亡事件在目标推进之前发出，index 是「死掉的那只」，UI 据此移除正确槽位。
            Emit(CombatEventType.EnemyKilled, deadIndex, detail: drops);

            if (++run.enemyIndex == Enemy.count)
            {
                if (IsFormal) RememberMoment($"{run.depth}-{run.room + 1} 通关 · 剩余生命 {run.health}");
                run.enemyIndex = 0;
                if (run.room == Rules.rooms.Length - 1)
                {
                    run.atGate = true;
                    Feedback = "首领已击败，请选择下一步";
                    Emit(CombatEventType.RoomCleared, -1, detail: "boss");
                    Emit(CombatEventType.AtGate, -1);
                    return;
                }
                Emit(CombatEventType.RoomCleared, -1);
                run.room++;
                HealBeforeRoom();
            }
            Spawn();
        }

        private void HealBeforeRoom()
        {
            var run = Profile.run;
            int line = IsFormal ? MedicineHealth : 100;
            while ((long)run.health * 100 < (long)CombatHealth * line &&
                run.bag.GetValueOrDefault("potion") > 0)
            {
                Take(run.bag, "potion", 1);
                if (IsFormal && !run.bag.ContainsKey("potion")) run.bagOrder.Remove("potion");
                int healed = Math.Min(CombatHealth - run.health, Rules.catalog["potion"].healing);
                run.health += healed;
                Feedback += $"   ·   自动使用{Rules.ItemName("potion")}";
                if (IsFormal) RememberMoment($"使用生命泉 · 生命恢复至 {run.health}");
                // 每喝一瓶一个节拍：UI 播一次喝药动画。顺序必须在血量变化之后，
                // 这样事件里的 HeroHp 已经是喝药后的值。
                Emit(CombatEventType.PotionUsed, -1, healed, detail: $"healed={healed}");
            }
        }
        public bool Descend() => !IsFormal && DescendAtGate();

        private bool DescendAtGate()
        {
            var run = Profile.run;
            if (run?.atGate != true || run.depth >= Rules.daily.combat.depthLimit) return false;
            run.depth++;
            run.room = run.enemyIndex = 0;
            run.atGate = false;
            // 先落 Descended 再喝药：事件顺序是 UI 的状态机依据，下层节拍必须先到。
            Emit(CombatEventType.Descended, -1);
            HealBeforeRoom();
            Spawn();
            return true;
        }
        // 只读战斗查询：UI 层据此绘制血条/房间名，不改任何状态、不做规则计算。
        public int EnemyIndex => Profile.run?.enemyIndex ?? 0;
        public int EnemyCount => Profile.run == null ? 0 : Enemy.count;
        public int EnemyHp => Profile.run?.enemyHealth ?? 0;
        public int EnemyMaxHp => Profile.run == null ? 0 : EnemyMaxHealth;
        public int HeroHp => Profile.run?.health ?? CombatHealth;
        public int HeroMaxHp => CombatHealth;
        public int RoomIndex => Profile.run?.room ?? 0;
        public int RoomCount => Rules.rooms.Length;
        public string RoomName => Profile.run == null ? string.Empty : Enemy.name;
        public float AttackInterval => CombatSpeed > 0 ? (float)(1 / CombatSpeed) : 1f;
        public bool AtGate => Profile.run?.atGate == true;
        public int ExpeditionCount => Profile.expeditionCount;

        public int Power => Profile.equipped.Values.Sum(id => Rules.catalog[id].value);
        public int Attack => Profile.attack + Profile.equipped.Values.Sum(id => Rules.catalog[id].atk);
        public int Defense => Profile.defense + Profile.equipped.Values.Sum(id => Rules.catalog[id].def);
        public bool Equip(string id)
        {
            if (!CanPrepare || !Rules.catalog.TryGetValue(id, out var item) ||
                item.slot == null || AvailableInventory(id) <= 0) return false;
            Unequip(item.slot);
            Profile.equipped[item.slot] = id;
            Take(Profile.inventory, id, 1);
            return true;
        }
        public bool Unequip(string slot)
        {
            if (!CanPrepare || !Profile.equipped.TryGetValue(slot, out var id)) return false;
            Add(Profile.inventory,id,1);
            return Profile.equipped.Remove(slot);
        }

        private static void Add(Dictionary<string, int> inventory, string id, int count)
        {
            inventory.TryGetValue(id, out int held);
            inventory[id] = checked(held + count);
        }

        public bool Extract()
        {
            if (IsFormal || Profile.run?.atGate != true) return false;
            Settle("extracted");
            return true;
        }

        private void Settle(string kind)
        {
            var run = Profile.run;
            var inventory = new Dictionary<string, int>(Profile.inventory);
            if (kind != "defeat")
                foreach (var pair in run.bag) Add(inventory, pair.Key, pair.Value);
            Profile.inventory = inventory;
            Profile.result = new RunResult { id = run.id, kind = kind, items = run.bag };
            Profile.lastOutcome = $"{run.depth}-{run.room + 1} · " + (kind == "defeat" ? "远征失败" : "成功撤离");
            // 事件必须在 run 置空前发：结算事件要带上结束时的 depth/房间/血量。
            Emit(CombatEventType.Settled, -1, detail: kind);
            Profile.run = null;
        }

        public bool Acknowledge()
        {
            if (Profile.result == null) return false;
            Profile.result = null;
            return true;
        }

        /// <summary>
        /// 购买校验。**不**用 <see cref="CanPrepare"/> 门控：设计口径是「全程可调整策略、
        /// 升级能力与藏身处」，升级只在下一天远征（<c>BeginDay</c>）时生效；把升级绑到
        /// 「不在远征中」会让门后等待与结算弹层期间所有按钮静默失效（材料不减、属性不涨）。
        /// 装备/补给配置仍由 <see cref="CanPrepare"/> 单独门控。
        /// </summary>
        public bool CanBuy(Purchase offer)
        {
            return offer != null && !string.IsNullOrEmpty(offer.material) &&
                Profile.inventory.TryGetValue(offer.material, out int held) && held >= offer.cost;
        }

        public bool Upgrade(string target)
        {
            var offer = Array.Find(Rules.upgrades, p => p.target == target);
            if (!CanBuy(offer)) return false;
            switch (target)
            {
                case "health": Profile.maxHealth = checked(Profile.maxHealth + offer.amount); break;
                case "attack": Profile.attack = checked(Profile.attack + offer.amount); break;
                case "defense": Profile.defense = checked(Profile.defense + offer.amount); break;
                default: return false;
            }
            Profile.inventory[offer.material] -= offer.cost;
            return true;
        }

        public bool Build(string id)
        {
            if (!Rules.facilities.TryGetValue(id, out var offer) || !CanBuy(offer) || AtFacilityLimit(id)) return false;
            Add(Profile.facilities, id, offer.amount);
            Profile.inventory[offer.material] -= offer.cost;
            return true;
        }
    }
}
