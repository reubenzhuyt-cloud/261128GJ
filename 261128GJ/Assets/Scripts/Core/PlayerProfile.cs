using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace ExpeditionAnew.Core
{
    [JsonObject(ItemRequired = Required.Always)]
    public sealed class RunState
    {
        [JsonProperty(Required = Required.Default)] public int depth = 1;
        [JsonProperty(Required = Required.Default)] public bool atGate;
        public string id;
        public int room, enemyIndex, enemyHealth, health;
        public double untilPlayer, untilEnemy;
        [JsonProperty(Required = Required.Default)] public double attackRemainder, damageRemainder;
        [JsonProperty(Required = Required.Default)] public uint random;
        public Dictionary<string, int> bag = new();
        [JsonProperty(Required = Required.Default)] public List<string> bagOrder = new();
        [JsonProperty(Required = Required.Default)] public List<string> moments = new();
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
        /// <summary>存档版本：2 起王国币改为独立钱包字段，背包/仓库不再持有 coin。</summary>
        public const int CurrentVersion = 2;

        private const string CoinId = "coin";

        [JsonProperty(Required = Required.Default)] public Dictionary<string,string> equipped = new();
        [JsonProperty(Required = Required.Default)] public bool outfitted;
        [JsonProperty(Required = Required.Default)] public DailyExpeditionState daily;
        [JsonProperty(Required = Required.Default)] public bool starterSwordIssued;
        /// <summary>王国币余额。独立于 <see cref="inventory"/>，不占背包格、不进仓库。</summary>
        [JsonProperty(Required = Required.Default)] public int coinBalance;
        public int version = CurrentVersion;
        public int maxHealth = 1000, attack = 10, defense = 10;
        public int critPercent = 5, critDamagePercent = 120;
        public double attackSpeed = 1;
        public bool muted;
        /// <summary>新档默认音乐音量 0.8；旧档显式写过 0 的继续保留 0。</summary>
        [JsonProperty(Required = Required.Default)] public float musicVolume = 0.8f;

        /// <summary>新档默认开音效；旧档显式写过 false 的继续保留 false。</summary>
        [JsonProperty(Required = Required.Default)] public bool soundEffects = true;
        [JsonProperty(Required = Required.Default)] public bool vibration = true;

        /// <summary>
        /// 门后自动推进开关。用可空类型区分「旧档没写过这个字段」(null → 回落
        /// <c>daily.decision.autoAdvance</c>) 与「玩家显式关掉」(false)，否则旧档会被误读成关闭。
        /// </summary>
        [JsonProperty(Required = Required.Default, NullValueHandling = NullValueHandling.Ignore)]
        public bool? autoAdvance;
        /// <summary>累计发起的远征次数，用于 UI 显示 "远征编号: loop N"。0 表示还没开始过。</summary>
        [JsonProperty(Required = Required.Default)] public int expeditionCount;
        [JsonProperty(Required = Required.Default)] public string lastOutcome;
        public Dictionary<string, int> inventory = new(), facilities = new();
        [JsonProperty(Required = Required.AllowNull)] public RunState run;
        [JsonProperty(Required = Required.AllowNull)] public RunResult result;

        public void Validate(ExpeditionRules rules)
        {
            // 存档 v2 起王国币改为独立钱包（coinBalance）：v1 档里的 coin 条目直接丢弃，
            // 不折算成余额（余额从 0 开始），避免「背包币」与「钱包余额」两套账并存。
            if (version == 1) version = CurrentVersion;
            StripCoin(inventory, null);
            StripCoin(run?.bag, run?.bagOrder);
            StripCoin(result?.items, null);
            StripCoinFromDay(daily?.day);
            StripCoinFromDay(daily?.previousDay);
            if (equipped != null && inventory != null && rules.catalog.TryGetValue("g8", out var legacy) &&
                legacy.slot == "weapon" && equipped.TryGetValue("off", out var itemId) && itemId == "g8")
            {
                if (!equipped.TryAdd("weapon", itemId))
                    inventory[itemId] = checked(inventory.GetValueOrDefault(itemId) + 1);
                equipped.Remove("off");
            }
            if (version != CurrentVersion || coinBalance < 0 || maxHealth <= 0 || attack <= 0 || defense < 0 || critPercent < 0 || critPercent > 100 ||
                critDamagePercent < 100 || !(attackSpeed > 0 && attackSpeed <= 100) || (run != null && result != null))
                throw new InvalidDataException("角色属性、版本或远征状态无效");
            if (equipped == null || equipped.Any(p => !rules.catalog.TryGetValue(p.Value, out var item) || item.slot != p.Key))
                throw new InvalidDataException("装备记录无效");
            ValidateCounts(inventory);
            ValidateCounts(facilities);
            if (result != null)
            {
                if (!Guid.TryParse(result.id, out _) || result.kind is not ("boss" or "defeat" or "extracted"))
                    throw new InvalidDataException("结算记录无效");
                ValidateCounts(result.items);
            }
            daily?.Validate(rules, run);
            if (run == null) return;
            if (run.random == 0) run.random = DeriveSeed(run);
            if (!Guid.TryParse(run.id, out _) || run.room < 0 || run.room >= rules.rooms.Length)
                throw new InvalidDataException("进行中的远征编号无效");
            var room = rules.rooms[run.room];
            var day = daily?.day;
            int healthLimit = day?.maxHealth ?? maxHealth;
            // Tutorial speed is capped by CombatSpeed, so the timer bound must use the same capped value.
            double speed = day?.attackSpeed ?? Math.Min(rules.daily.combat.attackSpeedCap, attackSpeed);
            // Both modes spawn via ScaledHealth now, so the timer/health bounds must use it too.
            long enemyLimit = ExpeditionMath.ScaledHealth(rules, run.depth, run.room);
            if (run.enemyIndex < 0 || run.enemyIndex >= room.count || run.health <= 0 || run.health > healthLimit ||
                run.depth < 1 || (day != null && run.depth > 20) || (run.atGate ? run.room != 4 || run.enemyHealth != 0 : run.enemyHealth <= 0) || run.enemyHealth > enemyLimit ||
                !(run.untilPlayer > 0 && run.untilPlayer <= 1 / speed) || !(run.untilEnemy >= (run.atGate ? 0 : double.Epsilon) && run.untilEnemy <= 1))
                throw new InvalidDataException("远征血量或计时无效");
            if (!(run.attackRemainder >= 0 && run.attackRemainder < 1 &&
                run.damageRemainder >= 0 && run.damageRemainder < 1))
                throw new InvalidDataException("远征期望伤害记录无效");
            ValidateCounts(run.bag);
            RepairBagOrder(run);
            if (day != null && (run.moments == null ||
                run.bagOrder.Count != run.bag.Count || !run.bagOrder.ToHashSet().SetEquals(run.bag.Keys) ||
                run.bag.Count > day.bagCapacity || run.bag.Any(x => x.Value == 0 || !rules.catalog.ContainsKey(x.Key))))
                throw new InvalidDataException("正式远征背包无效。");
        }

        /// <summary>王国币唯一入账入口：钳到 int 上限，负值忽略。</summary>
        public void AddCoins(int amount)
        {
            if (amount <= 0) return;
            coinBalance = (int)Math.Min(int.MaxValue, (long)coinBalance + amount);
        }

        /// <summary>王国币唯一出账入口；余额不足时原样返回 false，不出现负余额。</summary>
        public bool TrySpendCoins(int amount)
        {
            if (amount < 0 || coinBalance < amount) return false;
            coinBalance -= amount;
            return true;
        }

        // 重播种必须确定性：同一份存档重复加载要得到同一串战斗随机数。
        // string.GetHashCode() 每进程随机化，跨进程不稳定，因此手写 FNV-1a。
        private static uint DeriveSeed(RunState run)
        {
            unchecked
            {
                uint hash = 2166136261u;
                if (!string.IsNullOrEmpty(run.id))
                    foreach (char c in run.id)
                        hash = (hash ^ c) * 16777619u;
                hash = (hash ^ (uint)run.depth) * 16777619u;
                hash = (hash ^ (uint)run.room) * 16777619u;
                hash = (hash ^ (uint)run.enemyIndex) * 16777619u;
                return hash | 1u;
            }
        }

        /// <summary>
        /// 自愈 <see cref="RunState.bagOrder"/>：教程局只写 <c>bag</c> 不写顺序表，旧档还出现过
        /// 「bag 有 4 项、order 只有 1 项」的错位。顺序表只是一份用于满包丢弃排序的视图，
        /// 缺项/多项/重复一律以 <c>bag</c> 的键为准重建（保留已有顺序，其余按键名补尾），
        /// 否则进正式局后第一次存档就会因「正式远征背包无效」被判坏档。
        /// </summary>
        private static void RepairBagOrder(RunState run)
        {
            run.bag ??= new Dictionary<string, int>();
            if (run.bagOrder == null)
            {
                run.bagOrder = new List<string>(run.bag.Keys);
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            int write = 0;
            for (int i = 0; i < run.bagOrder.Count; i++)
            {
                string id = run.bagOrder[i];
                if (id == null || !run.bag.ContainsKey(id) || !seen.Add(id)) continue;
                run.bagOrder[write++] = id;
            }
            run.bagOrder.RemoveRange(write, run.bagOrder.Count - write);
            foreach (string id in run.bag.Keys)
                if (seen.Add(id)) run.bagOrder.Add(id);
        }

        private static void ValidateCounts(Dictionary<string, int> entries)
        {
            if (entries == null || entries.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value < 0))
                throw new InvalidDataException("库存或设施记录无效");
        }

        /// <summary>移除 coin 条目（不给余额加钱）。<paramref name="order"/> 非空时同步剔除顺序表。</summary>
        private static void StripCoin(Dictionary<string, int> entries, List<string> order)
        {
            if (entries == null) return;
            entries.Remove(CoinId);
            order?.Remove(CoinId);
        }

        private static void StripCoinFromDay(ExpeditionDay day)
        {
            if (day == null) return;
            StripCoin(day.warehouse, day.warehouseOrder);
            StripCoin(day.received, null);
        }
    }
}
