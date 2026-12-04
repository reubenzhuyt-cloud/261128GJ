using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 掉落池 / 升级扣材料 / 旧档兼容的回归用例。
///
/// 覆盖三条曾经断掉的链路：
/// 1. 规则加载后 <c>daily.drop.pools</c> 必须真的被填充（不是空段 → 回退房间固定掉落）；
/// 2. 正式局击杀必须从**池**里抽 id 并进入 <c>run.bag</c>，多样性明显大于房间固定 3 种；
/// 3. 升级必须是「成功扣 cost 且属性/设施 +amount，失败一个都不改」，且在远征进行中、
///    门后等待、结算弹层期间同样可买（升级不受 <c>CanPrepare</c> 门控）；
/// 4. 旧档 <c>bag</c> 有物品但 <c>bagOrder</c> 缺项/整段缺失时，读档必须自愈而不是判坏档或丢物品。
/// </summary>
public sealed class DropUpgradeRegressionTests
{
    private const string RulesPath = "Assets/Data/Rules/ExpeditionRules.json";
    private const string CatalogPath = "Assets/Data/Items/ExpeditionItemCatalog.asset";

    private static readonly DateTimeOffset Morning = new(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));

    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionDropUpgrade-" + Guid.NewGuid().ToString("N"));
        rules = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>(CatalogPath)
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath));
        store = new ProfileStore(directory, rules);
        game = new ExpeditionGame(store.Load(), rules);
    }

    [TearDown]
    public void Cleanup()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    // ------------------------------------------------------------------ 1. 规则加载

    [Test]
    public void LoadedRulesCarryEveryDropPoolGroup()
    {
        var tuning = rules.daily.drop;
        Assert.That(tuning, Is.Not.Null, "Parsed daily section must not be null.");
        Assert.That(tuning.pools, Is.Not.Null,
            "daily.drop.pools must survive Parse (an empty pools segment silently falls back to room drops).");
        Assert.That(tuning.pools.Length, Is.EqualTo(rules.rooms.Length), "One pool group per room.");

        int entries = tuning.pools.Sum(pool => pool.Length);
        int distinct = tuning.pools.SelectMany(pool => pool).Select(x => x.itemId).Distinct().Count();
        Assert.That(entries, Is.EqualTo(83), "Rules JSON ships 83 pool entries; fewer means the segment was dropped.");
        Assert.That(distinct, Is.EqualTo(74), "83 entries must collapse to 74 distinct item ids.");
        Assert.That(distinct, Is.GreaterThan(rules.rooms.Length),
            "Pool must not degrade to the 5 fixed room drops.");
    }

    // ------------------------------------------------------------------ 2. 掉落 → bag

    /// <summary>进入正式局并把掉落门控强制成 100%。</summary>
    private void EnterFormalWithCertainDrops()
    {
        Assert.That(game.FinishTutorial(Morning), Is.True, "Precondition: tutorial hand-off must enter formal mode.");
        rules.daily.drop.baseChancePercent = 100;
        rules.daily.drop.chancePerDepthPercent = 0;
        Assert.That(game.Profile.run, Is.Not.Null);
    }

    [Test]
    public void FormalKillsFillTheBagFromThePoolsNotTheRoomDrop()
    {
        EnterFormalWithCertainDrops();

        var dropped = new HashSet<string>();
        for (int i = 0; i < 40; i++)
        {
            var run = game.Profile.run;
            if (run == null) break;
            run.enemyHealth = 1;
            run.untilPlayer = 0.1;
            run.untilEnemy = 10;
            game.AdvanceDaily(Morning.AddSeconds(i + 1));

            var events = new List<CombatEvent>();
            game.CopyCombatEventsAfter(0, events);
            foreach (var evt in events.Where(e => e.Type == CombatEventType.EnemyKilled))
            {
                Assert.That(evt.Detail, Does.Contain("coin×"), "The coin segment the floating text consumes must stay.");
                string id = FirstDroppedId(evt.Detail);
                if (id == null) continue;
                dropped.Add(id);
                Assert.That(WasRecorded(game, id), Is.True,
                    $"Dropped id '{id}' must reach run.bag (or the day warehouse once the run is staged at 18:00).");
            }
        }

        Assert.That(dropped.Count, Is.GreaterThan(3),
            "Formal drops must cover more than the three fixed tutorial drops; got " + string.Join(",", dropped));
        var poolIds = rules.daily.drop.pools.SelectMany(pool => pool).Select(x => x.itemId).ToHashSet();
        Assert.That(dropped.All(poolIds.Contains), Is.True, "Every formal drop must come from daily.drop.pools.");
    }

    /// <summary>
    /// 掉落 id 是否真的进了「背包链路」：还在本趟 <c>run.bag</c> 里，或这趟已结算因而被
    /// <c>RecordRun</c> 搬进当日 <c>day.warehouse</c>（正式局撤离/归途的正常去向）。
    /// </summary>
    private bool WasRecorded(ExpeditionGame target, string id)
    {
        var run = target.Profile.run;
        if (run != null && run.bag.TryGetValue(id, out int inBag) && inBag > 0) return true;
        var day = target.Profile.daily?.day;
        return day != null && day.warehouse.TryGetValue(id, out int stored) && stored > 0;
    }

    /// <summary>
    /// 旧档 <c>daily == null</c>（教程局）只掉房间固定 3 种 + 王国币 —— 这是设计口径，不是池没加载。
    /// 本用例把这条口径锁住，避免以后又把它误判成「掉落表没生效」。
    /// </summary>
    [Test]
    public void TutorialModeIsTheOnlyPlaceThatDropsJustThreeKinds()
    {
        rules.daily.drop.baseChancePercent = 100;
        rules.daily.drop.chancePerDepthPercent = 0;
        Assert.That(game.IsFormal, Is.False);
        Assert.That(game.Enter(), Is.True);

        var dropped = new HashSet<string>();
        for (int i = 0; i < 40; i++)
        {
            var run = game.Profile.run;
            if (run == null) break;
            run.enemyHealth = 1;
            run.untilPlayer = 0.25;
            run.untilEnemy = 1;
            game.Advance(0.25);

            var events = new List<CombatEvent>();
            game.CopyCombatEventsAfter(0, events);
            foreach (var evt in events.Where(e => e.Type == CombatEventType.EnemyKilled))
            {
                string id = FirstDroppedId(evt.Detail);
                if (id != null) dropped.Add(id);
            }
        }

        var fixedDrops = rules.rooms.Select(room => room.drop).ToHashSet();
        Assert.That(dropped, Is.Not.Empty);
        Assert.That(dropped.IsSubsetOf(fixedDrops), Is.True,
            "Tutorial drops are the per-room fixed drops, never the pools: " + string.Join(",", dropped));
        Assert.That(dropped.Count, Is.LessThanOrEqualTo(3));
    }

    private static string FirstDroppedId(string detail)
    {
        foreach (string part in detail.Split(' '))
        {
            if (string.IsNullOrWhiteSpace(part)) continue;
            int mark = part.IndexOfAny(new[] { '×', 'x', 'X', '*' });
            string id = mark <= 0 ? part.Trim() : part[..mark].Trim();
            if (id.Length > 0 && id != "coin") return id;
        }
        return null;
    }

    // ------------------------------------------------------------------ 3. 升级扣材料

    [TestCase("attack")]
    [TestCase("defense")]
    [TestCase("health")]
    public void UpgradeSpendsTheExactCostAndRaisesOnlyThatStat(string target)
    {
        var offer = Array.Find(rules.upgrades, p => p.target == target);
        Assert.That(offer, Is.Not.Null);

        game.Profile.inventory[offer.material] = offer.cost + 2;
        int attack = game.Profile.attack, defense = game.Profile.defense, health = game.Profile.maxHealth;

        Assert.That(game.Upgrade(target), Is.True, $"Upgrade('{target}') must succeed when materials suffice.");

        Assert.That(game.Profile.inventory[offer.material], Is.EqualTo(2), "Successful upgrade must deduct exactly cost.");
        Assert.That(game.Profile.attack, Is.EqualTo(target == "attack" ? attack + offer.amount : attack));
        Assert.That(game.Profile.defense, Is.EqualTo(target == "defense" ? defense + offer.amount : defense));
        Assert.That(game.Profile.maxHealth, Is.EqualTo(target == "health" ? health + offer.amount : health));
    }

    [Test]
    public void FailedUpgradeChangesNothing()
    {
        var offer = Array.Find(rules.upgrades, p => p.target == "attack");
        game.Profile.inventory[offer.material] = offer.cost - 1;
        int attack = game.Profile.attack;
        int held = game.Profile.inventory[offer.material];

        Assert.That(game.Upgrade("attack"), Is.False, "Insufficient materials must be rejected.");

        Assert.That(game.Profile.attack, Is.EqualTo(attack), "A rejected upgrade must not raise the stat.");
        Assert.That(game.Profile.inventory[offer.material], Is.EqualTo(held), "A rejected upgrade must not deduct materials.");
        Assert.That(game.Upgrade("no_such_target"), Is.False);
    }

    /// <summary>
    /// 回归：升级曾被 <c>CanPrepare</c> 门控（= 不在远征中），导致门后等待、结算弹层、
    /// 远征进行中点击升级全部静默失效。设计口径是全程可升级，只在下一天远征生效。
    /// </summary>
    [Test]
    public void UpgradeStillWorksAtBossGateAndWhileSettling()
    {
        var offer = Array.Find(rules.upgrades, p => p.target == "attack");

        game.Enter();
        var run = game.Profile.run;
        run.room = rules.rooms.Length - 1;
        run.enemyIndex = 0;
        run.enemyHealth = 0;
        run.atGate = true;
        game.Profile.inventory[offer.material] = offer.cost;
        int before = game.Profile.attack;

        Assert.That(game.AtGate, Is.True);
        Assert.That(game.Upgrade("attack"), Is.True, "Upgrade must not be blocked while waiting at the boss gate.");
        Assert.That(game.Profile.attack, Is.EqualTo(before + offer.amount));
        Assert.That(game.Profile.inventory[offer.material], Is.Zero);

        Assert.That(game.Extract(), Is.True);
        Assert.That(game.Profile.result, Is.Not.Null, "Precondition: settlement is pending.");
        game.Profile.inventory[offer.material] = offer.cost;
        Assert.That(game.Upgrade("attack"), Is.True, "Upgrade must not be blocked while a settlement waits for confirmation.");
    }

    [Test]
    public void BuildFacilitySpendsCostAndRaisesLevel()
    {
        var pair = rules.facilities.First();
        string id = pair.Key;
        Purchase offer = pair.Value;

        game.Profile.inventory[offer.material] = offer.cost - 1;
        Assert.That(game.Build(id), Is.False, "Insufficient materials must be rejected.");
        Assert.That(game.Profile.facilities.GetValueOrDefault(id), Is.Zero);
        Assert.That(game.Profile.inventory[offer.material], Is.EqualTo(offer.cost - 1));

        game.Profile.inventory[offer.material] = offer.cost + 1;
        Assert.That(game.Build(id), Is.True);
        Assert.That(game.Profile.facilities[id], Is.EqualTo(offer.amount));
        Assert.That(game.Profile.inventory[offer.material], Is.EqualTo(1), "Successful build must deduct exactly cost.");
    }

    // ------------------------------------------------------------------ 4. 旧档兼容

    /// <summary>旧档原型：<c>daily</c> 缺失、<c>bag</c> 有 4 类实物但完全没有 <c>bagOrder</c>。</summary>
    private const string LegacySaveTemplate =
        "{\"version\":2,\"maxHealth\":1040,\"attack\":27,\"defense\":25,\"critPercent\":5,\"critDamagePercent\":120," +
        "\"attackSpeed\":1.0,\"muted\":false,\"inventory\":{\"mushroom\":4,\"crystal\":2},\"facilities\":{}," +
        "\"equipped\":{},\"run\":{\"id\":\"{id}\",\"room\":0,\"enemyIndex\":0,\"enemyHealth\":18,\"health\":1040," +
        "\"untilPlayer\":1.0,\"untilEnemy\":1.0,\"bag\":{\"potion\":1,\"mushroom\":6,\"crystal\":7,\"eternity\":2}}," +
        "\"result\":null}";

    private void WriteLegacySave()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(store.PathName, LegacySaveTemplate.Replace("{id}", Guid.NewGuid().ToString("N")));
    }

    [Test]
    public void LegacySaveWithMissingBagOrderLoadsAndRepairsItself()
    {
        WriteLegacySave();

        PlayerProfile loaded = store.Load();
        Assert.That(loaded.run, Is.Not.Null, "Legacy save with a live run must still load.");
        Assert.That(loaded.run.bagOrder, Is.Not.Null, "Repair must materialise bagOrder.");
        Assert.That(loaded.run.bagOrder.OrderBy(x => x),
            Is.EquivalentTo(loaded.run.bag.Keys.OrderBy(x => x)),
            "Repaired bagOrder must cover exactly the bag keys.");
        Assert.That(loaded.run.bag.Count, Is.EqualTo(4), "Repair must not drop bag items.");
    }

    [Test]
    public void LegacySaveStillDropsAndUpgradesAfterRepair()
    {
        WriteLegacySave();
        var resumed = new ExpeditionGame(store.Load(), rules);

        // 升级：材料就在旧档里，必须能扣。
        var offer = Array.Find(rules.upgrades, p => p.target == "attack");
        int attack = resumed.Profile.attack;
        Assert.That(resumed.Upgrade("attack"), Is.True, "Legacy save must be able to spend its materials.");
        Assert.That(resumed.Profile.attack, Is.EqualTo(attack + offer.amount));
        Assert.That(resumed.Profile.inventory["mushroom"], Is.EqualTo(3));

        // 掉落：进入正式局后，池内 id 必须能进 bag。
        Assert.That(resumed.FinishTutorial(Morning), Is.True);
        rules.daily.drop.baseChancePercent = 100;
        rules.daily.drop.chancePerDepthPercent = 0;
        var run = resumed.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.1;
        run.untilEnemy = 10;
        resumed.AdvanceDaily(Morning.AddSeconds(1));

        var events = new List<CombatEvent>();
        resumed.CopyCombatEventsAfter(0, events);
        var kill = events.FirstOrDefault(e => e.Type == CombatEventType.EnemyKilled);
        Assert.That(kill.Type, Is.EqualTo(CombatEventType.EnemyKilled));
        string id = FirstDroppedId(kill.Detail);
        Assert.That(id, Is.Not.Null);
        Assert.That(resumed.Profile.run.bag.ContainsKey(id), Is.True,
            "Pool drop must reach the bag on a repaired legacy save.");
    }

    /// <summary>
    /// 以前 <c>bag</c> 与 <c>bagOrder</c> 必须「键集合完全相等」才通过校验，旧档写包时漏更新
    /// <c>bagOrder</c> 就会在存档时被判坏档；这里锁住「自愈而不是丢物品/抛异常」。
    /// </summary>
    [Test]
    public void DriftedBagOrderIsRepairedInsteadOfRejected()
    {
        WriteLegacySave();
        var resumed = new ExpeditionGame(store.Load(), rules);
        Assert.That(resumed.FinishTutorial(Morning), Is.True, "Drift only matters once the formal bag invariants apply.");

        resumed.Profile.run.bag["wood"] = 3;   // written without touching bagOrder (legacy write path)
        resumed.Profile.run.bag["ore"] = 1;
        Assert.That(resumed.Profile.run.bagOrder, Does.Not.Contain("wood"),
            "Precondition: the order table is deliberately out of sync with the bag.");

        Assert.DoesNotThrow(() => store.Save(resumed.Profile),
            "Saving must repair the drifted order instead of rejecting the profile as corrupt.");

        var reloaded = store.Load();
        Assert.That(reloaded.run, Is.Not.Null);
        Assert.That(reloaded.run.bag["wood"], Is.EqualTo(3), "Repair must not drop items.");
        Assert.That(reloaded.run.bag["ore"], Is.EqualTo(1));
        Assert.That(reloaded.run.bagOrder.OrderBy(x => x),
            Is.EquivalentTo(reloaded.run.bag.Keys.OrderBy(x => x)));
    }

    /// <summary>
    /// 仓库顺序表与背包顺序表同族问题：旧档 <c>warehouse</c> 有物但 <c>warehouseOrder</c> 缺项时，
    /// 以前整份存档会在 <c>ValidateDay</c> 被判坏档。这里锁住自愈。
    /// </summary>
    [Test]
    public void DriftedWarehouseOrderIsRepairedInsteadOfRejected()
    {
        Assert.That(game.FinishTutorial(Morning), Is.True);
        var day = game.Profile.daily.day;
        day.warehouse["mushroom"] = 5;
        day.warehouse["ore"] = 2;
        day.warehouseOrder.Clear();

        Assert.DoesNotThrow(() => game.Profile.Validate(rules),
            "A drifted warehouse order must be repaired rather than rejected as a corrupt profile.");
        Assert.That(day.warehouseOrder.OrderBy(x => x), Is.EquivalentTo(day.warehouse.Keys.OrderBy(x => x)));
    }

    // ------------------------------------------------------------------ 5. 确定性
    [Test]
    public void SameSeedProducesTheSameDropSequence()
    {
        Assert.That(game.FinishTutorial(Morning), Is.True);
        store.Save(game.Profile);
        rules.daily.drop.baseChancePercent = 100;
        rules.daily.drop.chancePerDepthPercent = 0;

        var first = new ExpeditionGame(store.Load(), rules);
        var second = new ExpeditionGame(store.Load(), rules);
        var firstKills = new List<string>();
        var secondKills = new List<string>();

        for (int i = 1; i <= 6; i++)
        {
            firstKills.AddRange(ForceKill(first, Morning.AddSeconds(i)));
            secondKills.AddRange(ForceKill(second, Morning.AddSeconds(i)));
        }

        Assert.That(firstKills, Is.Not.Empty);
        Assert.That(secondKills, Is.EqualTo(firstKills), "Same save + same sequence must reproduce the same drops.");
        Assert.That(second.Profile.run.bag, Is.EqualTo(first.Profile.run.bag));
        Assert.That(second.Profile.daily.day.dropRandom, Is.EqualTo(first.Profile.daily.day.dropRandom));
    }

    private static List<string> ForceKill(ExpeditionGame target, DateTimeOffset at)
    {
        var run = target.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.1;
        run.untilEnemy = 10;
        target.AdvanceDaily(at);

        var events = new List<CombatEvent>();
        target.CopyCombatEventsAfter(0, events);
        return events.Where(e => e.Type == CombatEventType.EnemyKilled).Select(e => e.Detail).ToList();
    }
}
