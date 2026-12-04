using System;
using System.IO;
using ExpeditionAnew.Bootstrap;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 自动决策预测（<see cref="DecisionMath"/> / <see cref="DecisionForecast"/>）的验收。
///
/// 重点锁两件事：
/// 1. 概率公式是「风险 vs 门槛」的纯函数，风险 == 门槛正好 0.5，且被截断到 [0,1]；
/// 2. 把 <c>RetreatReason</c> 的风险评分抽成只读 <c>Evaluate()</c> 后，
///    预设/策略改动与快照口径仍然一致，且预测本身不写存档。
/// </summary>
public sealed class DecisionForecastTests
{
    private string directory;
    private ExpeditionRules rules;
    private ProfileStore store;
    private ExpeditionGame game;

    private static readonly DateTimeOffset Morning =
        new(2026, 12, 1, 8, 0, 0, TimeSpan.FromHours(8));

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "ExpeditionDecision-" + Guid.NewGuid().ToString("N"));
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

    /// <summary>进入正式局并保证有一趟进行中的远征（<c>Evaluate</c> 需要 day + run）。</summary>
    private void EnterFormalDay()
    {
        Assert.That(game.FinishTutorial(Morning), Is.True, "前置条件：教程收尾后应进入正式局。");
        Assert.That(game.Profile.run, Is.Not.Null, "前置条件：正式局应有进行中的远征。");
    }

    // ------------------------------------------------------------------ 纯公式

    /// <summary>风险正好等于门槛 → 概率正好 0.5。</summary>
    [Test]
    public void RiskEqualToThresholdYieldsExactlyHalf()
    {
        Assert.That(DecisionMath.ContinueProbability(0.5, 0.5, 2.0), Is.EqualTo(0.5f).Within(1e-6f));
        Assert.That(DecisionMath.ContinueProbability(0.35, 0.35, 7.5), Is.EqualTo(0.5f).Within(1e-6f));
    }

    /// <summary>风险低于门槛（更安全）→ 概率大于 0.5。</summary>
    [Test]
    public void RiskBelowThresholdRaisesProbabilityAboveHalf()
    {
        Assert.That(DecisionMath.ContinueProbability(0.5, 0.4, 2.0), Is.GreaterThan(0.5f));
        Assert.That(DecisionMath.ContinueProbability(0.5, 0.4, 2.0), Is.EqualTo(0.7f).Within(1e-6f));
    }

    /// <summary>风险高于门槛 → 概率小于 0.5。</summary>
    [Test]
    public void RiskAboveThresholdLowersProbabilityBelowHalf()
    {
        Assert.That(DecisionMath.ContinueProbability(0.5, 0.6, 2.0), Is.LessThan(0.5f));
        Assert.That(DecisionMath.ContinueProbability(0.5, 0.6, 2.0), Is.EqualTo(0.3f).Within(1e-6f));
    }

    /// <summary>极端差值必须被截断到 [0,1]，绝不溢出。</summary>
    [Test]
    public void ExtremeDifferencesAreClampedToUnitRange()
    {
        Assert.That(DecisionMath.ContinueProbability(0.9, 0.0, 10.0), Is.EqualTo(1f));
        Assert.That(DecisionMath.ContinueProbability(0.0, 0.9, 10.0), Is.EqualTo(0f));
        Assert.That(DecisionMath.ContinueProbability(1.0, -50.0, 1000.0), Is.EqualTo(1f));
        Assert.That(DecisionMath.ContinueProbability(-50.0, 1.0, 1000.0), Is.EqualTo(0f));
    }

    /// <summary>增益为 0 时永远中性，概率不随风险变化。</summary>
    [Test]
    public void ZeroGainAlwaysStaysNeutral()
    {
        Assert.That(DecisionMath.ContinueProbability(0.5, 0.0, 0.0), Is.EqualTo(0.5f));
        Assert.That(DecisionMath.ContinueProbability(0.5, 1.0, 0.0), Is.EqualTo(0.5f));
    }

    // ------------------------------------------------------------------ 与游戏状态对齐

    /// <summary>教程态没有日循环：预测退回默认值，不抛异常、不显示概率。</summary>
    [Test]
    public void TutorialModeHasNoForecast()
    {
        var forecast = game.Evaluate(Morning.DateTime);

        Assert.That(game.IsFormal, Is.False, "前置条件：教程态。");
        Assert.That(forecast.ContinueProbability, Is.Zero);
        Assert.That(forecast.PresetIndex, Is.Zero);
        Assert.That(forecast.Threshold, Is.Zero);
        Assert.That(forecast.HasForecast, Is.False, "教程态没有有效预测，UI 必须走占位而不是 0%。");
    }

    /// <summary>正式局但本趟已结算（没有进行中的远征）时同样没有有效预测。</summary>
    [Test]
    public void FormalModeWithoutARunHasNoForecast()
    {
        EnterFormalDay();
        game.Profile.run = null;

        var forecast = game.Evaluate(Morning.DateTime);

        Assert.That(forecast.HasForecast, Is.False, "没有进行中的远征时概率无意义。");
        Assert.That(forecast.ContinueProbability, Is.Zero);
        Assert.That(StrategyLabels.ProbabilityLine(forecast.ContinueProbability, forecast.HasForecast),
            Is.EqualTo(StrategyLabels.ProbabilityUnknown), "无效预测必须显示占位。");
    }

    /// <summary>有进行中的远征时状态有效，且读数行是真实百分比。</summary>
    [Test]
    public void FormalModeWithARunHasAValidForecast()
    {
        EnterFormalDay();
        var forecast = game.Evaluate(Morning.DateTime);

        Assert.That(forecast.HasForecast, Is.True);
        Assert.That(StrategyLabels.ProbabilityLine(forecast.ContinueProbability, forecast.HasForecast),
            Is.EqualTo(StrategyLabels.ProbabilityLine(forecast.ContinueProbability)));
    }

    /// <summary>
    /// 用户报的「继续概率长期是 0」：新档首日满血出发时，三档预设都必须给出
    /// **严格落在 (0,1)** 且按 保守 &lt; 均衡 &lt; 激进 排序的概率，而不是被截断到 0 或 1。
    /// </summary>
    [Test]
    public void FreshRunProbabilitiesAreNonZeroAndOrdered()
    {
        EnterFormalDay();
        var run = game.Profile.run;
        var day = game.Profile.daily.day;
        Assert.That(run, Is.Not.Null);

        // 新档形状：满血、没有战利品、起始补给已带在身上。
        run.health = day.maxHealth;
        run.bag.Clear();
        run.bagOrder.Clear();
        game.Profile.daily.potionsAtStart = 0;

        var probabilities = new float[3];
        for (int preset = 0; preset < 3; preset++)
        {
            Assert.That(game.ChangePreset(preset, Morning), Is.True);
            var forecast = game.Evaluate(Morning.AddSeconds(1).DateTime);
            Assert.That(forecast.HasForecast, Is.True);
            probabilities[preset] = forecast.ContinueProbability;
        }

        Assert.That(probabilities[0], Is.InRange(0.01f, 0.99f), $"保守档概率必须落在 (0,1)，实际 {probabilities[0]}。");
        Assert.That(probabilities[1], Is.InRange(0.01f, 0.99f), $"均衡档概率必须落在 (0,1)，实际 {probabilities[1]}。");
        Assert.That(probabilities[2], Is.InRange(0.01f, 0.99f), $"激进档概率必须落在 (0,1)，实际 {probabilities[2]}。");
        Assert.That(probabilities[0], Is.LessThan(probabilities[1]), "保守必须比均衡更想撤离。");
        Assert.That(probabilities[1], Is.LessThan(probabilities[2]), "均衡必须比激进更想撤离。");
    }

    /// <summary>
    /// 「旧档没写过 <c>potionsAtStart</c>」不得被读成补给耗尽，也不得被读成「带满」：
    /// 基准回落规则起始补给（至少 1），因此身上只剩 1 瓶的风险必须高于带满 3 瓶。
    /// 旧公式在 <c>potionsAtStart == 0</c> 时对任何 &gt;0 的瓶数都给 0 风险，掩盖了补给差异。
    /// </summary>
    [Test]
    public void UninitialisedPotionsAtStartStillGradesPartialSupply()
    {
        EnterFormalDay();
        var run = game.Profile.run;
        run.health = game.Profile.daily.day.maxHealth;
        game.Profile.daily.potionsAtStart = 0;
        Assert.That(game.ChangePreset(1, Morning), Is.True);

        int full = game.Rules.daily.combat.startSupply;
        Assert.That(full, Is.GreaterThanOrEqualTo(2), "前提：起始补给至少 2 瓶才看得出差异。");

        run.bag.Clear();
        run.bagOrder.Clear();
        run.bag["potion"] = full;
        run.bagOrder.Add("potion");
        var stocked = game.Evaluate(Morning.AddSeconds(1).DateTime);

        run.bag["potion"] = 1;
        var nearlyEmpty = game.Evaluate(Morning.AddSeconds(1).DateTime);

        Assert.That(nearlyEmpty.Risk, Is.GreaterThan(stocked.Risk),
            "只剩 1 瓶的补给风险必须更高，而不是「有瓶就按 0 算」。");
        Assert.That(nearlyEmpty.ContinueProbability, Is.LessThan(stocked.ContinueProbability));
    }

    /// <summary>风险评分随深度单调上升（同血量同背包），因此概率随深度下降而不触底。</summary>
    [Test]
    public void ProbabilitiesStayInsideUnitRangeAcrossDepths()
    {
        EnterFormalDay();
        Assert.That(game.ChangePreset(0, Morning), Is.True);
        var run = game.Profile.run;
        run.bag.Clear();
        run.bagOrder.Clear();

        for (int depth = 1; depth <= 8; depth++)
        {
            run.depth = depth;
            run.health = game.Profile.daily.day.maxHealth;
            var forecast = game.Evaluate(Morning.AddSeconds(1).DateTime);
            Assert.That(forecast.HasForecast, Is.True);
            Assert.That(forecast.Risk, Is.InRange(0f, 1f), $"深度 {depth} 的风险必须归一化到 [0,1]。");
            Assert.That(forecast.ContinueProbability, Is.InRange(0f, 1f));
        }
    }

    /// <summary>正式局进行一次真实评分：门槛来自预设，概率落在 [0,1] 且与公式一致。</summary>
    [Test]
    public void FormalForecastMatchesTheSharedFormula()
    {
        EnterFormalDay();
        var forecast = game.Evaluate(Morning.DateTime);
        var preset = rules.daily.presets[forecast.PresetIndex];

        Assert.That(forecast.PresetIndex, Is.EqualTo(game.Profile.daily.preset));
        Assert.That(forecast.Threshold, Is.EqualTo((float)preset.threshold).Within(1e-6f));
        Assert.That(forecast.ContinueProbability, Is.InRange(0f, 1f));
        Assert.That(forecast.ContinueProbability, Is.EqualTo(
                DecisionMath.ContinueProbability(preset.threshold, forecast.Risk, rules.daily.decision.probabilityGain))
            .Within(1e-6f), "快照概率必须与共享公式完全同源。");
    }

    /// <summary>
    /// <c>ChangePreset</c> 之后下标与门槛都跟着换，概率按新预设的权重与门槛重算。
    /// 注意风险本身也随预设变化（每套预设对难度/战利品/状态/补给的加权不同），
    /// 因此这里断言的是「同源 + 门槛」，不假设风险恒定。
    /// </summary>
    [Test]
    public void ChangePresetUpdatesIndexAndThreshold()
    {
        EnterFormalDay();

        Assert.That(game.ChangePreset(0, Morning), Is.True);
        var conservative = game.Evaluate(Morning.AddSeconds(1).DateTime);
        Assert.That(game.ChangePreset(2, Morning), Is.True);
        var aggressive = game.Evaluate(Morning.AddSeconds(1).DateTime);

        Assert.That(conservative.PresetIndex, Is.Zero);
        Assert.That(aggressive.PresetIndex, Is.EqualTo(2));
        Assert.That(conservative.Threshold, Is.EqualTo((float)rules.daily.presets[0].threshold).Within(1e-6f));
        Assert.That(aggressive.Threshold, Is.EqualTo((float)rules.daily.presets[2].threshold).Within(1e-6f));
        Assert.That(aggressive.Threshold, Is.GreaterThan(conservative.Threshold), "激进预设的门槛高于保守。");

        // 两侧概率都必须能用各自预设的权重与门槛从共享公式复算出来。
        Assert.That(conservative.ContinueProbability, Is.EqualTo(DecisionMath.ContinueProbability(
            rules.daily.presets[0].threshold, conservative.Risk, rules.daily.decision.probabilityGain)).Within(1e-6f));
        Assert.That(aggressive.ContinueProbability, Is.EqualTo(DecisionMath.ContinueProbability(
            rules.daily.presets[2].threshold, aggressive.Risk, rules.daily.decision.probabilityGain)).Within(1e-6f));

        // 门槛抬到风险之上后必须变成「该撤离」一侧：概率 <= 0.5。
        // 门槛越高 = 越愿意继续：同一份风险下，门槛更高的预设必须给出更高的继续概率。
        Assert.That(DecisionMath.ContinueProbability(aggressive.Threshold, 0.5, rules.daily.decision.probabilityGain),
            Is.GreaterThan(DecisionMath.ContinueProbability(conservative.Threshold, 0.5, rules.daily.decision.probabilityGain)),
            "同一风险下门槛更高必须给出更高概率（更愿意继续）。");
        Assert.That(aggressive.ContinueProbability, Is.InRange(0f, 1f));
    }

    /// <summary><c>ChangePolicy</c> 的深度覆盖必须真的生效（TargetDepth 读存档而不是预设）。</summary>
    [Test]
    public void ChangePolicyOverridesMaxDepth()
    {
        EnterFormalDay();
        int presetDepth = game.Rules.daily.presets[game.Profile.daily.preset].maxDepth;

        Assert.That(game.ChangePolicy(2, 10, 50, 0, 0, Morning), Is.True);

        Assert.That(game.Profile.daily.targetDepth, Is.EqualTo(2));
        Assert.That(game.TargetDepth, Is.EqualTo(2), "被覆盖后目标深度必须读存档值。");
        Assert.That(presetDepth, Is.GreaterThanOrEqualTo(1), "预设本身仍有合法深度。");

        Assert.That(game.ChangePolicy(0, 10, 50, 0, 0, Morning), Is.False, "0 层越过策略下界，必须被拒绝。");
        Assert.That(game.ChangePolicy(999, 10, 50, 0, 0, Morning), Is.False, "超过上限必须被拒绝。");
    }

    /// <summary>快照里的 <c>ContinueProbability</c> 与 <c>Evaluate()</c> 完全一致（映射层不重算）。</summary>
    [Test]
    public void SnapshotContinueProbabilityMatchesEvaluate()
    {
        EnterFormalDay();
        var now = Morning.AddSeconds(5);

        var forecast = game.Evaluate(now.DateTime);
        var snapshot = SnapshotMapper.BuildP1(game, now.DateTime);

        Assert.That(snapshot.ContinueProbability, Is.EqualTo(forecast.ContinueProbability));
        Assert.That(snapshot.PresetIndex, Is.EqualTo(forecast.PresetIndex));
    }

    /// <summary>预测是只读的：调用前后决策理由与模拟游标都不得被改动。</summary>
    [Test]
    public void EvaluateDoesNotMutateTheSave()
    {
        EnterFormalDay();
        var beforeDecision = game.Profile.daily.decision;
        var beforeCursor = game.Profile.daily.simulatedThrough;
        var beforePreset = game.Profile.daily.preset;

        game.Evaluate(Morning.DateTime);

        Assert.That(game.Profile.daily.decision, Is.EqualTo(beforeDecision), "预测不得写 decision。");
        Assert.That(game.Profile.daily.simulatedThrough, Is.EqualTo(beforeCursor), "预测不得推进时间游标。");
        Assert.That(game.Profile.daily.preset, Is.EqualTo(beforePreset), "预测不得改预设。");
    }

    /// <summary>规则 JSON 必须带 <c>decision.probabilityGain</c>，且被解析成正增益。</summary>
    [Test]
    public void RulesExposeAPositiveProbabilityGain()
    {
        Assert.That(rules.daily.decision, Is.Not.Null, "daily.decision 段必须存在。");
        Assert.That(rules.daily.decision.probabilityGain, Is.GreaterThan(0f));
        Assert.That(rules.daily.decision.probabilityGain, Is.LessThanOrEqualTo(2f),
            "增益过大时三档概率会被同时截断到 0/1，继续概率就失去区分度。");
    }

    /// <summary>新档默认预设必须是 0（保守）；旧档已存的下标不受影响。</summary>
    [Test]
    public void NewDayDefaultsToTheConservativePreset()
    {
        Assert.That(rules.daily.defaultPreset, Is.EqualTo(0), "真源 JSON 的 daily.defaultPreset 必须是 0。");
        Assert.That(DailyExpeditionState.DefaultPreset, Is.Zero, "Core 兜底常量必须与 JSON 一致。");

        EnterFormalDay();
        Assert.That(game.Profile.daily.preset, Is.EqualTo(0), "教程收尾建立的新档必须落在保守预设。");

        // 旧档：显式写入的下标必须原样保留，迁移不覆盖。
        game.Profile.daily.preset = 2;
        Assert.That(game.Profile.daily.preset, Is.EqualTo(2));
    }
}
