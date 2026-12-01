using System;
using System.Collections.Generic;
using System.Linq;
using ExpeditionAnew.Core;

namespace ExpeditionAnew.Gameplay
{
    public sealed partial class ExpeditionGame
    {
        public PlayerProfile Profile { get; }
        public ExpeditionRules Rules { get; }
        public string Feedback { get; private set; } = "";
        public Encounter Enemy => Rules.rooms[Profile.run.room];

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
            if (potions > 0)
            {
                Profile.run.bag["potion"] = potions;
                Profile.run.bagOrder.Add("potion");
            }
            if (IsFormal) RememberMoment($"满血出发 · 生命泉 {potions} 瓶");
            Spawn();
            Feedback = "进入裂隙";
        }

        private void Spawn()
        {
            Profile.run.enemyHealth = EnemyMaxHealth;
            Profile.run.untilEnemy = 1;
            if (IsFormal && Profile.run.enemyIndex == 0)
                RememberMoment($"{Profile.run.depth}-{Profile.run.room + 1} · 遭遇{EnemyName}");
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
                    int hit = IsFormal
                        ? ExpeditionMath.WholeDamage(Day.attack * ExpeditionMath.CritMultiplier(Day, Rules.daily.combat.percentScale), ref run.attackRemainder)
                        : Damage(Attack, Enemy.defense, critical ? Profile.critDamagePercent : Rules.daily.combat.normalDamagePercent);
                    run.enemyHealth = Math.Max(0, run.enemyHealth - hit);
                    Feedback = critical ? $"暴击  −{hit}" : $"命中  −{hit}";
                    if (run.enemyHealth == 0)
                    {
                        DefeatEnemy(run);
                        continue;
                    }
                }
                if (run.untilEnemy <= 0)
                {
                    changed = true;
                    run.untilEnemy = 1;
                    int hit = IsFormal
                        ? ExpeditionMath.WholeDamage(ExpeditionMath.ScaledAttack(Rules, run.depth, run.room) * Rules.daily.defenseConstant /
                            (Day.defense + Rules.daily.defenseConstant), ref run.damageRemainder, Rules.daily.combat.minDamage)
                        : Damage(checked(Enemy.attack * run.depth), Defense, Rules.daily.combat.normalDamagePercent);
                    run.health = Math.Max(0, run.health - hit);
                    Feedback = step > 0 && run.untilPlayer == 1 / CombatSpeed
                        ? $"{Feedback}   ·   受击  −{hit}" : $"受击  −{hit}";
                    if (run.health == 0 && !IsFormal) Settle("defeat");
                    if (run.health == 0) break;
                }
            }
            return changed;
        }

        // Prototype rule: subtract defense, then apply critical multiplier. Minimum damage comes from rules.
        private int Damage(int attack, int defense, int percent) =>
            (int)Math.Min(int.MaxValue,
                Math.Max(Rules.daily.combat.minDamage, ((long)attack - defense) * percent / Rules.daily.combat.percentScale));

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
            int coins = (IsFormal
                ? Rules.daily.drop.coinBase
                : Rules.daily.drop.coinTutorialBase + (int)(Roll(run) % Rules.daily.drop.coinTutorialRoll))
                + run.depth;
            int chance = run.room == 4
                ? Rules.daily.drop.bossChancePercent
                : Math.Min(Rules.daily.drop.maxChancePercent,
                    Rules.daily.drop.baseChancePercent + run.depth * Rules.daily.drop.chancePerDepthPercent);
            Feedback = $"+王国币 ×{coins}";
            if (IsFormal)
            {
                AppendDiscard(Put(run.bag, run.bagOrder, Day.bagCapacity, "coin", coins, Profile.daily.pickupPriority));
                int count = ExpectedDrop(Enemy.drop, Enemy.quantity * chance);
                if (count > 0)
                {
                    Feedback += $"   +{Rules.ItemName(Enemy.drop)} ×{count}";
                    AppendDiscard(Put(run.bag, run.bagOrder, Day.bagCapacity, Enemy.drop, count, Profile.daily.pickupPriority));
                }
                ApplySecondaryDrops(run);
            }
            else
            {
                Add(run.bag, "coin", coins);
                if (run.room == Rules.rooms.Length - 1 || Roll(run) < chance)
                {
                    Add(run.bag, Enemy.drop, Enemy.quantity);
                    Feedback += $"   +{Rules.ItemName(Enemy.drop)} ×{Enemy.quantity}";
                }
            }
            if (++run.enemyIndex == Enemy.count)
            {
                if (IsFormal) RememberMoment($"{run.depth}-{run.room + 1} 通关 · 剩余生命 {run.health}");
                run.enemyIndex = 0;
                if (run.room == Rules.rooms.Length - 1)
                {
                    run.atGate = true;
                    Feedback = "首领已击败，请选择下一步";
                    return;
                }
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
                run.health += Math.Min(CombatHealth - run.health, Rules.catalog["potion"].healing);
                Feedback += $"   ·   自动使用{Rules.ItemName("potion")}";
                if (IsFormal) RememberMoment($"使用生命泉 · 生命恢复至 {run.health}");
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
            HealBeforeRoom();
            Spawn();
            return true;
        }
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
            Profile.run = null;
        }

        public bool Acknowledge()
        {
            if (Profile.result == null) return false;
            Profile.result = null;
            return true;
        }

        public bool CanBuy(Purchase offer)
        {
            return CanPrepare && offer != null &&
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
