using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ExpeditionAnew.Bootstrap;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 王国币剥离验收：币是独立钱包余额（<see cref="PlayerProfile.coinBalance"/>），
/// 永不进 bag / warehouse / inventory，也不占背包格、不参与丢弃。
/// </summary>
public sealed class CoinWalletTests
{
    private const string Coin = "coin";

    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionCoin-" + Guid.NewGuid().ToString("N"));
        rules = AssetDatabase.LoadAssetAtPath<ExpeditionItemCatalog>("Assets/Data/Items/ExpeditionItemCatalog.asset")
            .LoadRules(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Rules/ExpeditionRules.json"));
        store = new ProfileStore(directory, rules);
        game = new ExpeditionGame(store.Load(), rules);
    }

    [TearDown]
    public void Cleanup()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    /// <summary>教程局杀一只怪：把第一只压到 1 血再走一个玩家攻击节拍。</summary>
    private RunState KillFirstTutorialEnemy()
    {
        Assert.That(game.Enter(), Is.True);
        var run = game.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.25;
        run.untilEnemy = 1;
        game.Advance(0.25);
        return run;
    }

    [Test]
    public void KillingAnEnemyPaysTheWalletAndKeepsCoinOutOfTheBag()
    {
        int before = game.Profile.coinBalance;
        var run = KillFirstTutorialEnemy();

        Assert.That(run.enemyIndex, Is.EqualTo(1), "第一只怪应已击杀。");
        Assert.That(game.Profile.coinBalance, Is.GreaterThan(before), "击杀必须给钱包加钱。");
        Assert.That(run.bag.ContainsKey(Coin), Is.False, "王国币不得进背包。");
        Assert.That(run.bagOrder, Does.Not.Contain(Coin), "背包顺序表也不得出现王国币。");
    }

    [Test]
    public void KillEventKeepsTheCoinSegmentButItIsNotAnInventoryItem()
    {
        int before = game.Profile.coinBalance;
        var run = KillFirstTutorialEnemy();

        var events = new List<CombatEvent>();
        game.CopyCombatEventsAfter(0, events);
        var kill = events.FirstOrDefault(e => e.Type == CombatEventType.EnemyKilled);
        Assert.That(kill.Type, Is.EqualTo(CombatEventType.EnemyKilled), "必须发出 EnemyKilled 事件。");
        Assert.That(kill.Detail, Does.Contain("coin×"), "跳字依赖的 coin×N 段必须保留。");

        int paid = game.Profile.coinBalance - before;
        int shown = int.Parse(kill.Detail.Split("coin×")[1].Split(' ')[0]);
        Assert.That(paid, Is.EqualTo(shown), "钱包入账必须与事件文案里的数量一致。");
        Assert.That(paid, Is.GreaterThan(0));
        Assert.That(run.bag.ContainsKey(Coin), Is.False);
    }

    [Test]
    public void ExtractionReturnsHomeWithNoCoinInInventory()
    {
        var run = KillFirstTutorialEnemy();
        run.atGate = true;
        run.room = rules.rooms.Length - 1;
        run.enemyHealth = 0;
        run.bag["mushroom"] = 2;
        run.bagOrder.Add("mushroom");
        int wallet = game.Profile.coinBalance;

        Assert.That(game.Extract(), Is.True);

        Assert.That(game.Profile.inventory.ContainsKey(Coin), Is.False, "撤离入仓后 inventory 不得含 coin。");
        Assert.That(game.Profile.inventory["mushroom"], Is.EqualTo(2), "实物战利品仍按原逻辑入仓。");
        Assert.That(game.Profile.coinBalance, Is.EqualTo(wallet), "撤离不得再动钱包（击杀时已入账）。");
    }

    [Test]
    public void LegacySaveWithCoinInInventoryTruncatesToEmptyWallet()
    {
        game.Profile.inventory["mushroom"] = 3;
        store.Save(game.Profile);

        string json = File.ReadAllText(store.PathName);
        Assert.That(json, Does.Contain("\"version\":2").Or.Contain("\"version\": 2"), "前提：新档版本号应为 2。");

        // 把版本降回 1，并往 inventory 对象里插一条 coin —— 等价于旧版本的存档文本。
        json = json.Replace("\"version\":2", "\"version\":1").Replace("\"version\": 2", "\"version\": 1");
        int inventory = json.IndexOf("\"inventory\"", StringComparison.Ordinal);
        Assert.That(inventory, Is.GreaterThanOrEqualTo(0), "前提：存档必须含 inventory 字段。");
        int brace = json.IndexOf('{', inventory);
        Assert.That(brace, Is.GreaterThan(inventory));
        json = json.Insert(brace + 1, "\"coin\":42,");
        Assert.That(json, Does.Contain("\"coin\":42"), "前提：伪造的旧档必须含 coin 条目。");
        File.WriteAllText(store.PathName, json);

        var loaded = store.Load();

        Assert.That(loaded.inventory.ContainsKey(Coin), Is.False, "旧档 coin 条目必须被移除。");
        Assert.That(loaded.inventory["mushroom"], Is.EqualTo(3), "其它物品必须保留。");
        Assert.That(loaded.coinBalance, Is.Zero, "旧档 coin 不得折算成钱包余额。");
        Assert.That(loaded.version, Is.EqualTo(PlayerProfile.CurrentVersion), "读入旧档后版本号必须升级。");
    }

    [Test]
    public void LegacyCoinInRunBagIsStrippedAndNotConverted()
    {
        var profile = new PlayerProfile { version = 1 };
        profile.inventory[Coin] = 5;
        profile.run = new RunState
        {
            id = Guid.NewGuid().ToString("N"), health = 1000, untilPlayer = 1, untilEnemy = 1, enemyHealth = 1
        };
        profile.run.bag[Coin] = 9;
        profile.run.bagOrder.Add(Coin);

        profile.Validate(rules);

        Assert.That(profile.run.bag.ContainsKey(Coin), Is.False);
        Assert.That(profile.run.bagOrder, Does.Not.Contain(Coin), "bagOrder 必须与 bag 的键集合保持一致。");
        Assert.That(profile.coinBalance, Is.Zero);
        Assert.That(profile.version, Is.EqualTo(PlayerProfile.CurrentVersion));
    }

    [Test]
    public void FullBagNeverDiscardsCoinBecauseCoinIsNotInTheBag()
    {
        var now = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));
        Assert.That(game.FinishTutorial(now), Is.True);
        var run = game.Profile.run;
        var day = game.Profile.daily.day;

        // 用不同 id 的实物把每格填满（Put 只在「同类堆叠 / 有空位」时才免丢弃）。
        var ids = rules.catalog.Keys.Where(id => id != Coin && id != "potion").ToArray();
        int fill = day.bagCapacity - run.bag.Count;
        foreach (string id in ids)
        {
            if (fill <= 0) break;
            if (run.bag.ContainsKey(id)) continue;
            run.bag[id] = 1;
            run.bagOrder.Add(id);
            fill--;
        }

        Assert.That(run.bag.Count, Is.EqualTo(day.bagCapacity), "前提：背包已存满。");
        Assert.That(run.bag.ContainsKey(Coin), Is.False, "前提：coin 从不在背包里。");
        int before = game.Profile.coinBalance;

        run.room = 0;
        run.enemyIndex = 0;
        run.enemyHealth = 1;
        run.untilPlayer = 0.1;
        run.untilEnemy = 10;
        for (int i = 1; i <= 5 && game.Profile.run == run; i++) game.AdvanceDaily(now.AddSeconds(i));

        Assert.That(game.Profile.coinBalance, Is.GreaterThan(before), "背包满时击杀仍必须入账钱包。");
        Assert.That(run.bag.ContainsKey(Coin), Is.False, "coin 不能因为背包满而被丢进背包。");
        Assert.That(day.warehouse.ContainsKey(Coin), Is.False, "归途仓库也不得出现 coin。");
    }

    [Test]
    public void BuyingPotionsAndSellingItemsMoveTheWalletBalance()
    {
        var now = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));
        Assert.That(game.FinishTutorial(now), Is.True);

        game.Profile.coinBalance = rules.daily.potionPrice - 1;
        Assert.That(game.BuyPotion(), Is.False, "余额不足时不得买药。");
        Assert.That(game.Profile.coinBalance, Is.EqualTo(rules.daily.potionPrice - 1), "失败不得扣款。");

        game.Profile.coinBalance = rules.daily.potionPrice;
        int potions = game.Profile.inventory.GetValueOrDefault("potion");
        Assert.That(game.BuyPotion(), Is.True);
        Assert.That(game.Profile.coinBalance, Is.Zero, "买药扣的必须是钱包余额。");
        Assert.That(game.Profile.inventory["potion"], Is.EqualTo(potions + 1));
        Assert.That(game.Profile.inventory.ContainsKey(Coin), Is.False, "买药不得生成 coin 物品。");

        game.Profile.inventory["mushroom"] = 1;
        int wallet = game.Profile.coinBalance;
        Assert.That(game.Sell("mushroom"), Is.True);
        Assert.That(game.Profile.coinBalance, Is.EqualTo(wallet + rules.catalog["mushroom"].value),
            "出售收入必须进钱包。");
        Assert.That(game.Profile.inventory.ContainsKey(Coin), Is.False, "出售不得生成 coin 物品。");
    }

    [Test]
    public void SnapshotReadsTheWalletAndNeverListsCoinAsAnItem()
    {
        game.Profile.coinBalance = 0;
        game.Profile.inventory[Coin] = 7;      // 故意注入残留条目
        game.Profile.inventory["mushroom"] = 2;
        var now = DateTime.Now;

        var p1 = SnapshotMapper.BuildP1(game, now);
        Assert.That(p1.Gold, Is.EqualTo(game.Profile.coinBalance), "P1.Gold 必须直接来自钱包余额。");

        var items = SnapshotMapper.Items(game.Profile.inventory, rules);
        Assert.That(items.Any(x => x.Id == Coin), Is.False, "Items() 不得把 coin 当作物品条目。");
        Assert.That(items.Any(x => x.Id == "mushroom"), Is.True, "其它物品仍必须正常返回。");

        game.Profile.coinBalance = 123;
        Assert.That(SnapshotMapper.BuildP2(game).gold, Is.EqualTo(123), "P2.gold 同样读钱包余额。");
        Assert.That(SnapshotMapper.BuildP1(game, now).Gold, Is.EqualTo(123));
    }

    [Test]
    public void WalletBalanceSurvivesSaveAndReload()
    {
        game.Profile.coinBalance = 321;
        store.Save(game.Profile);
        var reloaded = store.Load();
        Assert.That(reloaded.coinBalance, Is.EqualTo(321));
        Assert.That(reloaded.inventory.ContainsKey(Coin), Is.False);
    }
}
