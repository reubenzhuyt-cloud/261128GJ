using System;
using System.Collections.Generic;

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
        }

        public bool Enter()
        {
            if (Profile.run != null || Profile.result != null) return false;
            var guid = Guid.NewGuid();
            Profile.run = new RunState {
                id = guid.ToString("N"), health = Profile.maxHealth, untilPlayer = 1 / Profile.attackSpeed,
                random = BitConverter.ToUInt32(guid.ToByteArray(), 0) | 1u
            };
            Spawn();
            Feedback = "进入裂隙";
            return true;
        }

        private void Spawn()
        {
            Profile.run.enemyHealth = Enemy.health;
            Profile.run.untilEnemy = 1;
        }

        // Attack clocks use event time so frame rate never changes the order of hits.
        public bool Advance(double seconds)
        {
            if (!(seconds > 0) || double.IsInfinity(seconds)) return false;
            bool changed = false;
            while (seconds > 0 && Profile.run != null)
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
                    int hit = Damage(Profile.attack, Enemy.defense, critical ? Profile.critDamagePercent : 100);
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
                    int hit = Damage(Enemy.attack, Profile.defense, 100);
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
            Add(run.bag, Enemy.drop, Enemy.quantity);
            Feedback = $"获得 {Rules.ItemName(Enemy.drop)} ×{Enemy.quantity}";
            if (++run.enemyIndex == Enemy.count)
            {
                run.enemyIndex = 0;
                if (++run.room == Rules.rooms.Length)
                {
                    Settle("boss");
                    return;
                }
            }
            Spawn();
        }

        private static void Add(Dictionary<string, int> inventory, string id, int count)
        {
            inventory.TryGetValue(id, out int held);
            inventory[id] = checked(held + count);
        }

        public bool Extract()
        {
            if (Profile.run == null) return false;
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
