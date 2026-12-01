using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace ExpeditionAnew.Core
{
    [JsonObject(ItemRequired = Required.Always)]
    public sealed class Encounter
    {
        public string name, drop;
        public int count, health, attack, defense, quantity;
    }

    [JsonObject(ItemRequired = Required.Always)]
    public sealed class Purchase
    {
        public string target, material;
        public int cost, amount;
    }

    [JsonObject(ItemRequired = Required.Always)]
    public sealed class ExpeditionRules
    {
        [Serializable]
        public sealed class Item
        {
            public string name, glyph, rarity, type, description, slot;
            public int value, atk, def, healing, hp;
            public double speed;
            public bool starter;
        }
        [JsonIgnore] public Dictionary<string, Item> catalog { get; private set; }
        public Encounter[] rooms;
        public Purchase[] upgrades;
        public Dictionary<string, Purchase> facilities;
        public DailyExpeditionRules daily;

        public static ExpeditionRules Parse(string json, Dictionary<string, Item> catalog)
        {
            var rules = JsonConvert.DeserializeObject<ExpeditionRules>(json);
            int[] counts = { 2, 2, 3, 3, 1 };
            if (rules == null || rules.rooms.Length != counts.Length)
                throw new InvalidDataException("远征房间配置不完整");
            rules.catalog = catalog ?? throw new InvalidDataException("缺少物品目录");
            foreach (var pair in rules.catalog)
            {
                var item = pair.Value;
                if (item == null || string.IsNullOrWhiteSpace(item.name) || item.value < 0 ||
                    item.atk < 0 || item.def < 0 || item.healing < 0 || item.hp < 0 || !(item.speed >= 0 && item.speed <= 3) || string.IsNullOrWhiteSpace(pair.Key))
                    throw new InvalidDataException($"物品配置无效：{pair.Key}");
            }
            foreach (string id in new[] { "coin", "potion" })
                if (!rules.catalog.ContainsKey(id)) throw new InvalidDataException($"缺少物品配置：{id}");
            if (rules.catalog["potion"].healing <= 0)
                throw new InvalidDataException("生命泉的回复量必须大于零");
            for (int i = 0; i < counts.Length; i++)
            {
                var room = rules.rooms[i];
                if (room == null || room.count != counts[i] || room.health <= 0 || room.attack < 0 ||
                    room.defense < 0 || room.quantity <= 0 || string.IsNullOrWhiteSpace(room.name) ||
                    string.IsNullOrWhiteSpace(room.drop) || !rules.catalog.ContainsKey(room.drop))
                    throw new InvalidDataException($"房间 1-{i + 1} 的怪物或掉落配置无效");
            }
            var targets = new HashSet<string>();
            foreach (var purchase in rules.upgrades)
            {
                rules.ValidatePurchase(purchase);
                if (!targets.Add(purchase.target) ||
                    (purchase.target, purchase.material) is not (("attack","mushroom") or ("defense","crystal") or ("health","eternity")))
                    throw new InvalidDataException("材料和目标属性的配置无效");
            }
            foreach (var facility in rules.facilities.Values) rules.ValidatePurchase(facility);
            if (rules.daily == null) throw new InvalidDataException("缺少正式远征规则。");
            rules.daily.Validate(counts.Length, catalog);
            return rules;
        }

        private void ValidatePurchase(Purchase purchase)
        {
            if (purchase == null || string.IsNullOrWhiteSpace(purchase.material) || !catalog.ContainsKey(purchase.material) || purchase.cost <= 0 || purchase.amount <= 0 ||
                string.IsNullOrWhiteSpace(purchase.target)) throw new InvalidDataException("升级配置无效");
        }

        public string ItemName(string id) => catalog.TryGetValue(id, out var item) ? item.name : id;
    }
}
