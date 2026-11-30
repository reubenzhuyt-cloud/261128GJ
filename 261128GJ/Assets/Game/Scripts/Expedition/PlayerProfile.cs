using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace ExpeditionAnew
{
    [JsonObject(ItemRequired = Required.Always)]
    public sealed class RunState
    {
        public string id;
        public int room, enemyIndex, enemyHealth, health;
        public double untilPlayer, untilEnemy;
        public uint random;
        public Dictionary<string, int> bag = new();
    }

    [JsonObject(ItemRequired = Required.Always)]
    public sealed class RunResult
    {
        public string id, kind;
        public Dictionary<string, int> items;
    }

    [JsonObject(ItemRequired = Required.Always)]
    public sealed class PlayerProfile
    {
        public int version = 1;
        public int maxHealth = 1000, attack = 10, defense = 10;
        public int critPercent = 5, critDamagePercent = 120;
        public double attackSpeed = 1;
        public bool muted;
        public Dictionary<string, int> inventory = new(), facilities = new();
        [JsonProperty(Required = Required.AllowNull)] public RunState run;
        [JsonProperty(Required = Required.AllowNull)] public RunResult result;

        public void Validate(ExpeditionRules rules)
        {
            if (version != 1 || maxHealth <= 0 || attack <= 0 || defense < 0 || critPercent < 0 || critPercent > 100 ||
                critDamagePercent < 100 || !(attackSpeed > 0 && attackSpeed <= 100) || (run != null && result != null))
                throw new InvalidDataException("角色属性、版本或远征状态无效");
            ValidateCounts(inventory);
            ValidateCounts(facilities);
            if (result != null)
            {
                if (!Guid.TryParse(result.id, out _) || result.kind is not ("boss" or "defeat" or "extracted"))
                    throw new InvalidDataException("结算记录无效");
                ValidateCounts(result.items);
            }
            if (run == null) return;
            if (!Guid.TryParse(run.id, out _) || run.room < 0 || run.room >= rules.rooms.Length)
                throw new InvalidDataException("进行中的远征编号无效");
            var room = rules.rooms[run.room];
            if (run.enemyIndex < 0 || run.enemyIndex >= room.count || run.health <= 0 || run.health > maxHealth ||
                run.enemyHealth <= 0 || run.enemyHealth > room.health || run.random == 0 ||
                !(run.untilPlayer > 0 && run.untilPlayer <= 1 / attackSpeed) || !(run.untilEnemy > 0 && run.untilEnemy <= 1))
                throw new InvalidDataException("远征血量或计时无效");
            ValidateCounts(run.bag);
        }

        private static void ValidateCounts(Dictionary<string, int> entries)
        {
            if (entries == null || entries.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value < 0))
                throw new InvalidDataException("库存或设施记录无效");
        }
    }
}
