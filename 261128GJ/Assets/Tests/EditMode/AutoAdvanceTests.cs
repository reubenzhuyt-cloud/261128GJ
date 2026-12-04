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
/// 门后自动推进（<c>daily.decision.autoAdvance</c>）的验收：
///
/// 1. <see cref="DecisionMath.ShouldContinue"/> 的边界与钳制；
/// 2. 开关默认 <c>false</c> 时门后仍是「风险 vs 门槛」硬判定，不消费决策流；
/// 3. 开关 <c>true</c> 时按 <see cref="ExpeditionDay.decisionRandom"/> 的确定性抽样继续/撤离；
/// 4. 同一存档同序列两次推进同结果，在线逐拍与离线一次补算同结果；
/// 5. 决策流与掉落流互不干扰。
/// </summary>
public sealed class AutoAdvanceTests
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
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionAuto-" + Guid.NewGuid().ToString("N"));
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

    /// <summary>丢弃当前临时存档，换一个全新的空档重建游戏（用于「同状态两种配置」的对照）。</summary>
    private void Reload()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionAuto-" + Guid.NewGuid().ToString("N"));
        store = new ProfileStore(directory, rules);
        game = new ExpeditionGame(store.Load(), rules);
    }

    private static string RawRules => AssetDatabase.LoadAssetAtPath<TextAsset>(RulesPath).text;

    private int LastRoom => rules.rooms.Length - 1;

    // ------------------------------------------------------------------ 纯函数

    [Test]
    public void ZeroProbabilityAlwaysRetreats()
    {
        foreach (double sample in new[] { 0.0, 0.25, 0.5, 0.999, 1.0 })
            Assert.That(DecisionMath.ShouldContinue(0.0, sample), Is.False, $"p=0 恒撤离（sample={sample}）。");
        Assert.That(DecisionMath.ShouldContinue(-3.0, 0.0), Is.False, "负概率钳成 0 后恒撤离。");
    }

    [Test]
    public void FullProbabilityAlwaysContinues()
    {
        foreach (double sample in new[] { 0.0, 0.25, 0.5, 0.999, 1.0 })
            Assert.That(DecisionMath.ShouldContinue(1.0, sample), Is.True, $"p=1 恒继续（sample={sample}）。");
        Assert.That(DecisionMath.ShouldContinue(7.0, 1.0), Is.True, "越界概率钳成 1 后恒继续。");
    }

    [Test]
    public void SampleStrictlyBelowProbabilityContinues()
    {
        Assert.That(DecisionMath.ShouldContinue(0.5, 0.0), Is.True);
        Assert.That(DecisionMath.ShouldContinue(0.5, 0.4999), Is.True);
        Assert.That(DecisionMath.ShouldContinue(0.5, 0.5), Is.False, "sample == p 必须撤离（严格小于）。");
        Assert.That(DecisionMath.ShouldContinue(0.5, 0.5001), Is.False);
        Assert.That(DecisionMath.ShouldContinue(1.0 / 3, 0.33333), Is.True);
    }

    [Test]
    public void OutOfRangeSamplesAreClamped()
    {
        Assert.That(DecisionMath.ShouldContinue(0.5, -100.0), Is.True, "负样本钳成 0，落在概率内侧。");
        Assert.That(DecisionMath.ShouldContinue(0.5, 100.0), Is.False, "超 1 样本钳成 1，落在概率外侧。");
        Assert.That(DecisionMath.ShouldContinue(0.5, double.NaN), Is.False, "NaN 必须走确定性的一侧，不抛错。");
    }

    // ------------------------------------------------------------------ JSON / DTO

    [Test]
    public void RulesExposeAutoAdvanceOnByDefault()
    {
        Assert.That(rules.daily.decision, Is.Not.Null, "daily.decision 段必须存在。");
        Assert.That(rules.daily.decision.autoAdvance, Is.True,
            "用户口径：自动推进默认开启，否则无人操作时永远停在门后。");
        Assert.That(RawRules, Does.Contain("\"autoAdvance\": true"), "开关必须落在 JSON 里，不能硬编码。");
    }

    [Test]
    public void MissingAutoAdvanceFallsBackToOn()
    {
        string json = RawRules.Replace(", \"autoAdvance\": true", string.Empty);
        var parsed = ExpeditionRules.Parse(json, rules.catalog);
        Assert.That(parsed.daily.decision.autoAdvance, Is.True, "缺键必须回退 Core 默认（开），旧 JSON 不会被拒绝。");
    }

    // ------------------------------------------------------------------ 存档开关

    /// <summary>新档没写过该字段 → 生效值取规则默认（开）。</summary>
    [Test]
    public void NewProfileInheritsTheRulesDefault()
    {
        Assert.That(game.Profile.autoAdvance, Is.Null, "新档不得预写这个字段，否则规则默认永远读不到。");
        Assert.That(game.AutoAdvanceEnabled, Is.True, "新档生效值 = 规则默认（开）。");
    }

    /// <summary>显式关闭后立刻生效，且落盘后跨进程仍是关闭（不被规则默认覆盖）。</summary>
    [Test]
    public void ExplicitChoicePersistsAcrossReload()
    {
        Assert.That(game.SetAutoAdvance(false), Is.True, "首次切换应报告有变化。");
        Assert.That(game.AutoAdvanceEnabled, Is.False);
        Assert.That(game.SetAutoAdvance(false), Is.False, "值没变时不重复写盘。");

        store.Save(game.Profile);
        var reloaded = new ExpeditionGame(store.Load(), rules);

        Assert.That(reloaded.Profile.autoAdvance, Is.False, "显式关闭必须落盘，不能被默认值盖掉。");
        Assert.That(reloaded.AutoAdvanceEnabled, Is.False);
    }

    /// <summary>反向同样成立：关 → 开后落盘仍是开。</summary>
    [Test]
    public void ReEnablingPersistsToo()
    {
        game.SetAutoAdvance(false);
        store.Save(game.Profile);
        var reloaded = new ExpeditionGame(store.Load(), rules);

        Assert.That(reloaded.AutoAdvanceEnabled, Is.False);
        Assert.That(reloaded.SetAutoAdvance(true), Is.True);
        store.Save(reloaded.Profile);

        Assert.That(new ExpeditionGame(store.Load(), rules).AutoAdvanceEnabled, Is.True);
    }

    /// <summary>
    /// 旧档 JSON 里没有 <c>autoAdvance</c> 键时反序列化成 null（= 回落规则默认），
    /// 而不是 false。这是「默认开」能对旧档生效的唯一前提。
    /// </summary>
    [Test]
    public void LegacyProfileWithoutTheFieldFallsBackToTheRulesDefault()
    {
        store.Save(game.Profile);
        string json = File.ReadAllText(store.PathName);

        // 新档本来就不写这个键（null 不序列化），这里显式确认一次。
        Assert.That(json, Does.Not.Contain("\"autoAdvance\":false"));
        Assert.That(json, Does.Not.Contain("\"autoAdvance\": false"));
        var legacy = store.Load();
        Assert.That(legacy.autoAdvance, Is.Null);
        Assert.That(new ExpeditionGame(legacy, rules).AutoAdvanceEnabled, Is.EqualTo(rules.daily.decision.autoAdvance));
    }

    /// <summary>存档开关真的影响门后决策：显式关闭时回到风险门槛硬判定。</summary>
    [Test]
    public void SavedOffSwitchOverridesTheRulesDefault()
    {
        game.SetAutoAdvance(false);
        var run = ArmedGate(2, autoAdvance: true); // 规则是「开」，存档说「关」
        Assert.That(game.ChangePreset(1, Morning), Is.True);
        rules.daily.presets[1].threshold = 0.0;   // 风险恒 >= 门槛 → 硬判定必撤离
        game.Profile.daily.day.decisionRandom = SeedsWhere(belowHalf: true, count: 1)[0];

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(ReportKinds().Single(), Is.EqualTo("extracted"),
            "存档显式关闭时必须走门槛硬判定，即使规则默认是开。");
        Assert.That(run, Is.Not.SameAs(game.Profile.run));
    }

    [Test]
    public void DecisionStreamIsSaltedApartFromTheDropStream()
    {
        // 显式期望值：把派生公式钉死，避免「同入参自比」这种恒真断言。
        const uint expectedDrop = 0x1464CD51u;
        const uint expectedDecision = 0xE56AFBE1u;
        Assert.That(ExpeditionDay.DeriveDropSeed(20261201, 10, 50), Is.EqualTo(expectedDrop));
        Assert.That(ExpeditionDay.DeriveDecisionSeed(20261201, 10, 50), Is.EqualTo(expectedDecision));
        Assert.That(expectedDecision, Is.Not.EqualTo(expectedDrop), "两条随机流必须不同盐。");
        Assert.That(ExpeditionDay.DeriveDropSeed(20261201, 10, 52), Is.EqualTo(0x1A64D6C3u));
        Assert.That(ExpeditionDay.DeriveDecisionSeed(20261201, 10, 52), Is.EqualTo(0xAFE359FFu));

        // 输入必须真的参与派生：换日期 / 换 baseAttack / 换 bagCapacity 都要换种子。
        Assert.That(ExpeditionDay.DeriveDropSeed(20261202, 10, 50), Is.Not.EqualTo(expectedDrop));
        Assert.That(ExpeditionDay.DeriveDropSeed(20261201, 11, 50), Is.Not.EqualTo(expectedDrop));
        Assert.That(ExpeditionDay.DeriveDecisionSeed(20261201, 10, 52), Is.Not.EqualTo(expectedDecision));
    }

    // ------------------------------------------------------------------ 随机流工具

    private static uint NextRandom(uint state)
    {
        uint x = state;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        return x;
    }

    /// <summary>给定种子下第 <paramref name="skip"/> 次抽取的 [0,1) 样本。</summary>
    private static double SampleAt(uint seed, int skip = 0)
    {
        uint state = seed;
        for (int i = 0; i < skip; i++) state = NextRandom(state);
        return NextRandom(state) / ((double)uint.MaxValue + 1);
    }

    /// <summary>找出 <paramref name="count"/> 个「首次抽样落在指定一侧」的不同种子。</summary>
    private static uint[] SeedsWhere(bool belowHalf, int count)
    {
        var found = new List<uint>();
        for (uint seed = 1; seed < 200000 && found.Count < count; seed++)
            if (SampleAt(seed) < 0.5 == belowHalf) found.Add(seed);
        Assert.That(found.Count, Is.EqualTo(count), "找不到足够种子。");
        return found.ToArray();
    }

    /// <summary>首次抽样在内侧、第二次在外侧的种子（用于证伪「决策流被掉落挤位」）。</summary>
    private static uint SeedInsideThenOutside()
    {
        for (uint seed = 1; seed < 200000; seed++)
            if (SampleAt(seed) < 0.5 && SampleAt(seed, 1) >= 0.5) return seed;
        Assert.Fail("找不到「先内后外」的种子。");
        return 0;
    }

    // ------------------------------------------------------------------ 门后状态

    /// <summary>
    /// 进入正式局并把当前远征压到门后：给定深度、满血、无战利品。
    /// 教程收尾当天已在推进中，因此不会再 <c>BeginDay</c>，手写的种子不会被播种覆盖。
    /// </summary>
    private RunState ArmedGate(int depth, bool autoAdvance)
    {
        Assert.That(game.FinishTutorial(Morning), Is.True, "前置条件：教程收尾后应进入正式局。");
        rules.daily.decision.autoAdvance = autoAdvance;
        var run = game.Profile.run;
        Assert.That(run, Is.Not.Null, "前置条件：正式局应有进行中的远征。");
        run.depth = depth;
        run.room = LastRoom;
        run.enemyIndex = 0;
        run.atGate = true;
        run.enemyHealth = 0;
        run.health = game.Profile.daily.day.maxHealth;
        run.untilEnemy = 0;
        run.bag.Clear();
        run.bagOrder.Clear();
        return run;
    }

    private List<string> ReportKinds() => game.Profile.daily.day.reports.Select(x => x.kind).ToList();

    // ------------------------------------------------------------------ 开关关闭：旧行为

    [Test]
    public void DisabledSwitchFollowsTheRiskThresholdAndIgnoresTheDecisionStream()
    {
        var seeds = SeedsWhere(belowHalf: true, count: 2);

        // 门槛压到 0 → 风险恒不低于是门槛，旧路径必须撤离。
        ArmedGate(2, autoAdvance: false);
        Assert.That(game.ChangePreset(1, Morning), Is.True);
        rules.daily.presets[1].threshold = 0.0;
        game.Profile.daily.day.decisionRandom = seeds[0];
        game.AdvanceDaily(Morning.AddSeconds(1));
        string firstDecision = game.Profile.daily.decision;
        var firstKinds = ReportKinds();
        uint firstCursor = game.Profile.daily.day.decisionRandom;

        Reload();
        ArmedGate(2, autoAdvance: false);
        Assert.That(game.ChangePreset(1, Morning), Is.True);
        rules.daily.presets[1].threshold = 0.0;
        game.Profile.daily.day.decisionRandom = seeds[1];
        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(firstKinds.Single(), Is.EqualTo("extracted"), "门槛 <= 风险时必须撤离（旧行为）。");
        Assert.That(ReportKinds(), Is.EqualTo(firstKinds), "关闭开关时结果不得依赖决策种子。");
        Assert.That(game.Profile.daily.decision, Is.EqualTo(firstDecision), "决策文案必须逐字一致。");
        Assert.That(firstCursor, Is.EqualTo(seeds[0]), "关闭开关时不得消耗决策游标。");
        Assert.That(game.Profile.daily.day.decisionRandom, Is.EqualTo(seeds[1]), "关闭开关时不得消耗决策游标。");
    }

    [Test]
    public void DisabledSwitchContinuesBelowTheThreshold()
    {
        ArmedGate(2, autoAdvance: false);
        Assert.That(game.ChangePreset(1, Morning), Is.True);
        rules.daily.presets[1].threshold = 1.0;
        game.Profile.daily.day.decisionRandom = SeedsWhere(belowHalf: false, count: 1)[0];

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(ReportKinds(), Is.Empty, "风险低于门槛时必须继续深入，与抽样无关。");
        Assert.That(game.Profile.run.depth, Is.EqualTo(3));
        Assert.That(game.Profile.daily.decision, Does.StartWith("继续深入 · "));
    }

    [Test]
    public void DisabledSwitchStillHonorsHardGates()
    {
        ArmedGate(10, autoAdvance: false);
        Assert.That(game.ChangePreset(2, Morning), Is.True);

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(ReportKinds().Single(), Is.EqualTo("extracted"));
        Assert.That(game.Profile.daily.decision, Does.Contain("已到达第"));
    }

    // ------------------------------------------------------------------ 开关打开：抽样

    [Test]
    public void EnabledSwitchContinuesWhenTheSampleIsBelowProbability()
    {
        var run = ArmedGate(2, autoAdvance: true);
        Assert.That(game.ChangePreset(2, Morning), Is.True);
        // gain = 0 → 继续概率恒 0.5，判定完全由种子决定。
        rules.daily.decision.probabilityGain = 0f;
        game.Profile.daily.day.decisionRandom = SeedsWhere(belowHalf: true, count: 1)[0];

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(ReportKinds(), Is.Empty, "样本 < p 时必须继续深入，而不是结算本趟。");
        Assert.That(run, Is.SameAs(game.Profile.run), "继续深入必须留在同一趟远征上。");
        Assert.That(game.Profile.run.depth, Is.EqualTo(3), "继续深入 = 深度 +1。");
        Assert.That(game.Profile.run.atGate, Is.False);
        Assert.That(game.Profile.daily.decision, Does.StartWith("继续深入 · "), "继续文案与旧路径同源。");
    }

    [Test]
    public void EnabledSwitchExtractsWhenTheSampleReachesProbability()
    {
        ArmedGate(2, autoAdvance: true);
        Assert.That(game.ChangePreset(2, Morning), Is.True);
        rules.daily.decision.probabilityGain = 0f;
        game.Profile.daily.day.decisionRandom = SeedsWhere(belowHalf: false, count: 1)[0];

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(ReportKinds().Single(), Is.EqualTo("extracted"), "样本 >= p 时必须撤离结算。");
        Assert.That(game.Profile.daily.decision, Does.StartWith("撤离 · "), "撤离文案与旧路径同源。");
    }

    [Test]
    public void SamplingReplacesTheThresholdVerdictButKeepsTheCopySource()
    {
        // 门槛压到 0：旧路径必撤离；gain=0 + 内侧样本时新路径必继续。
        ArmedGate(2, autoAdvance: true);
        Assert.That(game.ChangePreset(1, Morning), Is.True);
        rules.daily.presets[1].threshold = 0.0;
        rules.daily.decision.probabilityGain = 0f;
        game.Profile.daily.day.decisionRandom = SeedsWhere(belowHalf: true, count: 1)[0];

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(ReportKinds(), Is.Empty, "打开开关后门槛判定被抽样替换。");
        Assert.That(game.Profile.daily.decision, Does.StartWith("继续深入 · 风险 "), "文案必须与 RetreatReason 同源。");
    }

    [Test]
    public void EnabledSwitchConsumesTheDecisionCursorOnce()
    {
        ArmedGate(2, autoAdvance: true);
        Assert.That(game.ChangePreset(2, Morning), Is.True);
        rules.daily.decision.probabilityGain = 0f;
        uint seed = SeedsWhere(belowHalf: true, count: 1)[0];
        game.Profile.daily.day.decisionRandom = seed;

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(game.Profile.daily.day.decisionRandom, Is.EqualTo(NextRandom(seed)),
            "每次门后决策抽样恰好消耗一次游标。");
    }

    [Test]
    public void EnabledSwitchStillHonorsHardGates()
    {
        ArmedGate(10, autoAdvance: true);
        Assert.That(game.ChangePreset(2, Morning), Is.True);
        rules.daily.decision.probabilityGain = 0f;
        game.Profile.daily.day.decisionRandom = SeedsWhere(belowHalf: true, count: 1)[0];

        game.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(ReportKinds().Single(), Is.EqualTo("extracted"), "超过目标层必须撤离，抽样不得越过硬门槛。");
        Assert.That(game.Profile.daily.decision, Does.Contain("已到达第"));
    }

    [Test]
    public void ProbabilityIsNeutralWhenGainIsZero()
    {
        ArmedGate(2, autoAdvance: true);
        rules.daily.decision.probabilityGain = 0f;
        Assert.That(game.Evaluate(Morning.DateTime).ContinueProbability, Is.EqualTo(0.5f),
            "gain=0 时继续概率正好中性。");
    }

    // ------------------------------------------------------------------ 两条流互不干扰

    [Test]
    public void GateDecisionNeverTouchesTheDropStreamOrTheBag()
    {
        game.FinishTutorial(Morning);
        rules.daily.decision.autoAdvance = true;
        rules.daily.decision.probabilityGain = 0f;
        Assert.That(game.ChangePreset(2, Morning), Is.True);
        var run = game.Profile.run;
        run.depth = 2;
        run.room = LastRoom;
        run.enemyIndex = 0;
        run.atGate = true;
        run.enemyHealth = 0;
        run.untilEnemy = 0;
        run.health = game.Profile.daily.day.maxHealth;
        store.Save(game.Profile);

        // 两个不同决策种子、都落在「继续」一侧：除决策流以外的一切都必须逐项相同，
        // 若决策抽样曾共用掉落游标，两局会在掉落/背包/金币上分叉。
        var seeds = SeedsWhere(belowHalf: true, count: 2);

        var first = new ExpeditionGame(store.Load(), rules);
        first.Profile.daily.day.decisionRandom = seeds[0];
        first.AdvanceDaily(Morning.AddSeconds(1));

        var second = new ExpeditionGame(store.Load(), rules);
        second.Profile.daily.day.decisionRandom = seeds[1];
        second.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(first.Profile.run, Is.Not.Null, "前置条件：两个种子都应继续深入。");
        Assert.That(second.Profile.run, Is.Not.Null, "前置条件：两个种子都应继续深入。");
        Assert.That(first.Profile.daily.day.dropRandom, Is.EqualTo(second.Profile.daily.day.dropRandom),
            "决策抽样不得推进掉落游标。");
        Assert.That(first.Profile.run.depth, Is.EqualTo(second.Profile.run.depth));
        Assert.That(first.Profile.run.bag, Is.EquivalentTo(second.Profile.run.bag), "决策抽样不得改动背包。");
        Assert.That(first.Profile.coinBalance, Is.EqualTo(second.Profile.coinBalance));
        Assert.That(first.Profile.daily.day.decisionRandom, Is.Not.EqualTo(second.Profile.daily.day.decisionRandom),
            "两条决策种子各自只推进自己的游标。");
    }

    [Test]
    public void DropsDoNotShiftTheGateDecisionSample()
    {
        // 决策种子首次抽样在内侧、第二次在外侧：若掉落曾共用这条流，判定会被翻到撤离。
        uint seed = SeedInsideThenOutside();

        Assert.That(game.FinishTutorial(Morning), Is.True);
        rules.daily.decision.autoAdvance = true;
        rules.daily.decision.probabilityGain = 0f;
        Assert.That(game.ChangePreset(2, Morning), Is.True);
        rules.daily.drop.baseChancePercent = 100;
        rules.daily.drop.chancePerDepthPercent = 0;

        // 先在房间里打一次必杀，消耗一次（或多次）掉落抽样。
        var run = game.Profile.run;
        run.enemyHealth = 1;
        run.untilPlayer = 0.1;
        run.untilEnemy = 10;
        game.AdvanceDaily(Morning.AddSeconds(1));
        Assert.That(game.Profile.daily.day.dropRandom, Is.Not.Zero, "前置条件：掉落游标应已被播种。");

        var atGate = game.Profile.run;
        Assert.That(atGate, Is.Not.Null, "前置条件：打完这间应仍在进行中的远征里。");
        atGate.depth = 2;
        atGate.room = LastRoom;
        atGate.enemyIndex = 0;
        atGate.atGate = true;
        atGate.enemyHealth = 0;
        atGate.health = game.Profile.daily.day.maxHealth;
        atGate.untilEnemy = 0;
        game.Profile.daily.day.decisionRandom = seed;

        game.AdvanceDaily(Morning.AddSeconds(2));

        Assert.That(ReportKinds(), Is.Empty, "掉落抽样不得挤掉门后决策的第 1 次抽样。");
        Assert.That(game.Profile.run.depth, Is.EqualTo(3));
    }

    // ------------------------------------------------------------------ 旧档升级一致性

    /// <summary>
    /// 背包设施升级后 <c>day.bagCapacity</c> ≠ <c>rules.bagCapacity</c>。旧档的两条游标是 0，
    /// 首趟抽取走惰性播种；新档走 <c>BeginDay</c>。两者必须用同一份输入（day 上的值）派生，
    /// 否则同一逻辑状态会抽出不同序列。
    /// </summary>
    [Test]
    public void LegacySaveWithUpgradedBagSeedsTheSameFirstDraws()
    {
        rules.daily.drop.baseChancePercent = 100;
        rules.daily.drop.chancePerDepthPercent = 0;
        rules.daily.decision.probabilityGain = 0f;

        game.Profile.facilities["bag"] = 3;
        Assert.That(game.FinishTutorial(Morning), Is.True, "前置条件：教程收尾后应进入正式局。");
        var day = game.Profile.daily.day;
        Assert.That(day.bagCapacity, Is.GreaterThan(rules.daily.bagCapacity), "前置条件：背包设施必须已升级。");

        // 新档：BeginDay 已播种，输入必须是 day 上的值。
        Assert.That(day.dropRandom, Is.EqualTo(
            ExpeditionDay.DeriveDropSeed(day.date, day.baseAttack, day.bagCapacity)));
        Assert.That(day.decisionRandom, Is.EqualTo(
            ExpeditionDay.DeriveDecisionSeed(day.date, day.baseAttack, day.bagCapacity)));
        Assert.That(day.dropRandom, Is.Not.EqualTo(
                ExpeditionDay.DeriveDropSeed(day.date, day.baseAttack, rules.daily.bagCapacity)),
            "播种输入不得是 rules.bagCapacity，那样旧档惰性回退会与新档分叉。");

        store.Save(game.Profile);
        var fresh = new ExpeditionGame(store.Load(), rules);
        var legacy = new ExpeditionGame(store.Load(), rules);
        // 旧档模拟：两条游标都是 0（Phase A/C 之前写入的档）。
        legacy.Profile.daily.day.dropRandom = 0;
        legacy.Profile.daily.day.decisionRandom = 0;

        ArmForcedKill(fresh);
        ArmForcedKill(legacy);
        fresh.AdvanceDaily(Morning.AddSeconds(1));
        legacy.AdvanceDaily(Morning.AddSeconds(1));

        Assert.That(legacy.Profile.daily.day.dropRandom, Is.EqualTo(fresh.Profile.daily.day.dropRandom),
            "旧档与新档首趟掉落流游标必须同步。");
        Assert.That(legacy.Profile.run.bag, Is.EquivalentTo(fresh.Profile.run.bag), "首趟掉落结果必须一致。");
        Assert.That(legacy.Profile.coinBalance, Is.EqualTo(fresh.Profile.coinBalance));

        // 再让两局各做一次门后决策：决策流也必须落在同一游标上。
        rules.daily.decision.autoAdvance = true;
        foreach (var target in new[] { fresh, legacy })
        {
            var run = target.Profile.run;
            run.depth = 2;
            run.room = LastRoom;
            run.enemyIndex = 0;
            run.atGate = true;
            run.enemyHealth = 0;
            run.untilEnemy = 0;
            run.health = target.Profile.daily.day.maxHealth;
        }
        fresh.AdvanceDaily(Morning.AddSeconds(2));
        legacy.AdvanceDaily(Morning.AddSeconds(2));

        Assert.That(legacy.Profile.daily.day.decisionRandom, Is.EqualTo(fresh.Profile.daily.day.decisionRandom),
            "旧档与新档首趟决策流游标必须同步。");
        Assert.That(legacy.Profile.daily.decision, Is.EqualTo(fresh.Profile.daily.decision));
        Assert.That(legacy.Profile.daily.day.dropRandom, Is.EqualTo(fresh.Profile.daily.day.dropRandom));
    }

    /// <summary>把下一击压成必杀：0.1 秒后命中，10 秒后才轮到怪物出手。</summary>
    private static void ArmForcedKill(ExpeditionGame target)
    {
        var run = target.Profile.run;
        Assert.That(run, Is.Not.Null, "前置条件：应有进行中的远征。");
        run.room = 0;
        run.enemyIndex = 0;
        run.enemyHealth = 1;
        run.untilPlayer = 0.1;
        run.untilEnemy = 10;
    }

    // ------------------------------------------------------------------ 确定性

    [Test]
    public void SameSaveSameSequenceRepeatsTheGateDecision()
    {
        game.FinishTutorial(Morning);
        rules.daily.decision.autoAdvance = true;
        rules.daily.decision.probabilityGain = 0f;
        Assert.That(game.ChangePreset(2, Morning), Is.True);
        game.Profile.run.depth = 2;
        game.Profile.run.room = LastRoom;
        game.Profile.run.atGate = true;
        game.Profile.run.enemyHealth = 0;
        game.Profile.run.untilEnemy = 0;
        game.Profile.daily.day.decisionRandom = SeedsWhere(belowHalf: true, count: 1)[0];
        store.Save(game.Profile);

        var online = new ExpeditionGame(store.Load(), rules);
        var catchUp = new ExpeditionGame(store.Load(), rules);
        for (int i = 1; i <= 5; i++) online.AdvanceDaily(Morning.AddSeconds(i));
        catchUp.AdvanceDaily(Morning.AddSeconds(5));

        Assert.That(catchUp.Profile.daily.day.reports.Select(x => x.kind),
            Is.EqualTo(online.Profile.daily.day.reports.Select(x => x.kind)),
            "逐拍推进与一次补算的结算序列必须一致。");
        Assert.That(catchUp.Profile.daily.decision, Is.EqualTo(online.Profile.daily.decision));
        Assert.That(catchUp.Profile.daily.day.decisionRandom, Is.EqualTo(online.Profile.daily.day.decisionRandom),
            "决策游标必须逐拍同步。");
        Assert.That(catchUp.Profile.daily.day.dropRandom, Is.EqualTo(online.Profile.daily.day.dropRandom));
        Assert.That(catchUp.Profile.run.depth, Is.EqualTo(online.Profile.run.depth));
        Assert.That(catchUp.Profile.run.health, Is.EqualTo(online.Profile.run.health));
        Assert.That(catchUp.Profile.run.bag, Is.EqualTo(online.Profile.run.bag));
        Assert.That(catchUp.Profile.coinBalance, Is.EqualTo(online.Profile.coinBalance));
        Assert.That(catchUp.Profile.daily.day.warehouse, Is.EquivalentTo(online.Profile.daily.day.warehouse));
    }
}
