using System;
using System.IO;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 教程 → 正式的转换契约（结算表的两个按钮都走这一段）。
///
/// 回归背景：旧的结算收尾只做 <c>Acknowledge</c> + 自动开打，于是永远再开一趟教程，
/// 存档停在 <c>Profile.daily == null</c>，<c>RollDropId</c> / 83 条掉落池从未执行。
///
/// 这里锁三件事：
/// 1. <see cref="ExpeditionGame.FinishTutorial"/> 一次调用即建立日循环并**立刻开一趟正式远征**；
/// 2. 重复调用是幂等 no-op：不二次推进时间游标、不二次开趟、不换存档日期；
/// 3. 教程结算后转换，<c>Profile.result</c> 被清空且 <c>IsFormal</c> 为真（按钮路径的实际效果）。
/// </summary>
public sealed class FormalEntryTests
{
    private const string RulesPath = "Assets/Data/Rules/ExpeditionRules.json";
    private const string CatalogPath = "Assets/Data/Items/ExpeditionItemCatalog.asset";

    private static readonly DateTimeOffset Morning =
        new(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));

    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionFormal-" + Guid.NewGuid().ToString("N"));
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

    /// <summary>教程结算：留下一个待确认的 <c>Profile.result</c>，且仍是教程态。</summary>
    private void SettleTutorial()
    {
        Assert.That(game.Enter(), Is.True, "前置条件：教程态应能开一趟。");
        Assert.That(game.FinishTutorialRun(), Is.True);
        Assert.That(game.Profile.result, Is.Not.Null, "前置条件：教程结算应留下待确认结果。");
        Assert.That(game.Profile.run, Is.Null);
        Assert.That(game.IsFormal, Is.False, "前置条件：结算后仍是教程态。");
    }

    /// <summary>转换一次，等价于结算按钮里调用的 <c>FinishTutorial</c> 路径。</summary>
    private bool EnterFormal() => game.FinishTutorial(Morning);

    [Test]
    public void FinishTutorialCreatesTheDayLoopAndStartsAFormalRun()
    {
        SettleTutorial();

        Assert.That(EnterFormal(), Is.True);
        Assert.That(game.IsFormal, Is.True, "转换后必须进入正式局。");
        Assert.That(game.Profile.daily, Is.Not.Null, "必须建立日循环存档。");
        Assert.That(game.Profile.daily.day, Is.Not.Null, "BeginDay 必须已经建好当天记录。");
        Assert.That(game.Profile.daily.preset, Is.EqualTo(rules.daily.defaultPreset), "新档落在默认预设。");

        // 教程结算结果必须被转换流程清掉，否则 UI 会立刻再弹一次结算表。
        Assert.That(game.Profile.result, Is.Null, "转换必须清空教程结算结果。");
        Assert.That(game.Profile.run, Is.Not.Null, "转换必须立刻开一趟正式远征（FinishTutorial → AdvanceDaily → StartFormalRun）。");
        Assert.That(game.Profile.run.depth, Is.EqualTo(1));
        Assert.That(game.Profile.daily.day.date, Is.EqualTo(20261201));
    }

    /// <summary>
    /// 结算表被连点两次（或 Home 后再点 Restart）不得二次推进：第二次
    /// <c>FinishTutorial</c> 必须原样返回 false，游标与当天记录都不动。
    /// </summary>
    [Test]
    public void SecondTransitionIsANoOp()
    {
        SettleTutorial();
        Assert.That(EnterFormal(), Is.True);

        long cursor = game.Profile.daily.simulatedThrough;
        int date = game.Profile.daily.day.date;
        string runId = game.Profile.run.id;
        int reports = game.Profile.daily.day.reports.Count;
        int inventory = game.Profile.inventory.Count;

        Assert.That(EnterFormal(), Is.False, "重复转换必须被早退，不能二次 FinishTutorial。");

        Assert.That(game.Profile.daily.simulatedThrough, Is.EqualTo(cursor), "不得二次推进时间游标。");
        Assert.That(game.Profile.daily.day.date, Is.EqualTo(date), "不得二次 BeginDay。");
        Assert.That(game.Profile.run.id, Is.EqualTo(runId), "不得二次开趟。");
        Assert.That(game.Profile.daily.day.reports.Count, Is.EqualTo(reports), "不得产生新的战报。");
        Assert.That(game.Profile.inventory.Count, Is.EqualTo(inventory), "不得二次发放初始装备。");
    }

    /// <summary>
    /// 已经正式局时结算按钮不能把玩家踢回教程：转换早退，<c>Acknowledge</c> 照旧可用。
    /// </summary>
    [Test]
    public void AlreadyFormalSessionKeepsItsAcknowledgeBehaviour()
    {
        SettleTutorial();
        Assert.That(EnterFormal(), Is.True);

        // 正式局里结束一趟，留下 result（日结算表用的是 day.returned，不依赖 result）。
        Assert.That(game.Profile.result, Is.Null);
        Assert.That(game.Acknowledge(), Is.False, "没有待确认结果时 Acknowledge 必须是 no-op。");

        var day = game.Profile.daily.day;
        Assert.That(EnterFormal(), Is.False, "正式局不得再走一次教程转换。");
        Assert.That(game.Profile.daily.day, Is.SameAs(day), "正式局转换早退必须原样保留当天状态。");
        Assert.That(game.IsFormal, Is.True);
    }

    /// <summary>
    /// 教程结算 → 转换 → 正式局仍能正常推进（结算按钮之后 <c>AfterSettlement</c> 不会再开教程）。
    /// </summary>
    [Test]
    public void FormalRunAdvancesAfterTheSettlementTransition()
    {
        SettleTutorial();
        Assert.That(EnterFormal(), Is.True);
        var run = game.Profile.run;

        game.Profile.run.enemyHealth = 1;
        game.Profile.run.untilPlayer = 0.1;
        game.Profile.run.untilEnemy = 10;
        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(game.Profile.run, Is.Not.Null, "正式局必须仍在进行中（不是又回教程/结算）。");
        Assert.That(game.Profile.run, Is.SameAs(run), "必须是同一趟正式远征。");
        Assert.That(game.Profile.run.bag.ContainsKey("coin"), Is.False, "coin 不进背包。");
    }
}
