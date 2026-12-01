using System;
using System.Collections.Generic;
using System.Linq;

namespace ExpeditionAnew
{
    public sealed class ExpeditionGame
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
        }

        public bool Enter()
        {
            if (Profile.run != null || Profile.result != null) return false;
            var guid = Guid.NewGuid();
            Profile.run = new RunState {
                id = guid.ToString("N"), health = Profile.maxHealth, untilPlayer = 1 / Profile.attackSpeed,
                random = BitConverter.ToUInt32(guid.ToByteArray(), 0) | 1u
            };
            Profile.run.bag["potion"] = 3;
            Spawn();
            Feedback = "进入裂隙";
            return true;
        }

        private void Spawn()
        {
            Profile.run.enemyHealth = checked(Enemy.health * Profile.run.depth);
            Profile.run.untilEnemy = 1;
        }

        // Attack clocks use event time so frame rate never changes the order of hits.
        public bool Advance(double seconds)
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
                    run.untilPlayer = 1 / Profile.attackSpeed;
                    bool critical = Roll(run) < Profile.critPercent;
                    int hit = Damage(Attack, Enemy.defense, critical ? Profile.critDamagePercent : 100);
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
                    int hit = Damage(checked(Enemy.attack * run.depth), Defense, 100);
                    run.health = Math.Max(0, run.health - hit);
                    Feedback = step > 0 && run.untilPlayer == 1 / Profile.attackSpeed
                        ? $"{Feedback}   ·   受击  −{hit}" : $"受击  −{hit}";
                    if (run.health == 0) Settle("defeat");
                }
            }
            return changed;
        }

        // Prototype rule: subtract defense, then apply critical multiplier. Minimum 1 damage.
        private static int Damage(int attack, int defense, int percent) =>
            (int)Math.Min(int.MaxValue, Math.Max(1L, ((long)attack - defense) * percent / 100));

        private static uint Roll(RunState run)
        {
            uint x = run.random;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            run.random = x;
            return x % 100;
        }

        private void DefeatEnemy(RunState run)
        {
            int coins = 1 + (int)(Roll(run) % 5) + run.depth;
            Add(run.bag, "coin", coins);
            bool material = run.room == 4 || Roll(run) < Math.Min(100, 55 + run.depth * 10);
            if (material) Add(run.bag, Enemy.drop, Enemy.quantity);
            Feedback = $"+王国币 ×{coins}" + (material ? $"   +{Rules.ItemName(Enemy.drop)} ×{Enemy.quantity}" : "");
            if (++run.enemyIndex == Enemy.count)
            {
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
            while (run.health < Profile.maxHealth && run.bag.GetValueOrDefault("potion") > 0)
            {
                run.bag["potion"]--;
                run.health += Math.Min(Profile.maxHealth - run.health, Rules.catalog["potion"].healing);
                Feedback += $"   ·   自动使用{Rules.ItemName("potion")}";
            }
        }
        public bool Descend()
        {
            var run = Profile.run;
            if (run?.atGate != true || run.depth >= 100000) return false;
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
            if (Profile.run != null || Profile.result != null || !Rules.catalog.TryGetValue(id, out var item) ||
                item.slot == null || Profile.inventory.GetValueOrDefault(id) <= 0) return false;
            Unequip(item.slot);
            Profile.equipped[item.slot] = id;
            Profile.inventory[id]--;
            return true;
        }
        public bool Unequip(string slot)
        {
            if (Profile.run != null || Profile.result != null || !Profile.equipped.TryGetValue(slot, out var id)) return false;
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
            if (Profile.run?.atGate != true) return false;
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
            return Profile.run == null && Profile.result == null && offer != null &&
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
            if (!Rules.facilities.TryGetValue(id, out var offer) || !CanBuy(offer)) return false;
            Add(Profile.facilities, id, offer.amount);
            Profile.inventory[offer.material] -= offer.cost;
            return true;
        }
    }
}
