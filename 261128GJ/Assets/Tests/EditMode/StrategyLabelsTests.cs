using ExpeditionAnew.Core;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 右侧策略侧拉栏的**纯文案与滑动窗口判定**：
/// 5 个策略参数的「名称 + 值」、三张卡片摘要、决策理由行（继续/撤离）、
/// 单卡视口的「过半吸附」<see cref="StrategyPanelView.SnapIndex(float,int,float,float,float)"/>、
/// 以及三卡激活下标归一化（越界钳到保守）。
///
/// 这些是用户验收里「只有几个数字」「窗口露出 1.8 张」的直接回归点，全部不依赖场景。
/// </summary>
public sealed class StrategyLabelsTests
{
    private static RetreatPreset Preset(string name, double threshold, int maxDepth, int healthLine,
        int medicineLine, int spareGear) => new()
    {
        name = name,
        threshold = threshold,
        maxDepth = maxDepth,
        healthLine = healthLine,
        medicineLine = medicineLine,
        spareGear = spareGear,
        difficulty = .3, value = .3, condition = .25, supplies = .15
    };

    // ------------------------------------------------------------------ 五个参数

    [Test]
    public void FivePolicyValuesReadAsNamePlusValue()
    {
        Assert.That(StrategyLabels.TargetFloor(5), Is.EqualTo("目标层 ≤ 5"));
        Assert.That(StrategyLabels.RetreatHealth(35), Is.EqualTo("血量硬线 35%"));
        Assert.That(StrategyLabels.SupplyThreshold(50), Is.EqualTo("喝药阈值 50%"));
        Assert.That(StrategyLabels.PickupPriority(2), Is.EqualTo("优先拾取 材料"));
        Assert.That(StrategyLabels.GearLossTolerance(2), Is.EqualTo("装备损失容忍 中"));
    }

    /// <summary>每个值都必须带中文名称：裸数字就是用户验收的原始 bug。</summary>
    [Test]
    public void PolicyValuesAreNeverBareNumbers()
    {
        string[] values =
        {
            StrategyLabels.TargetFloor(5),
            StrategyLabels.RetreatHealth(35),
            StrategyLabels.SupplyThreshold(50),
            StrategyLabels.PickupPriority(2),
            StrategyLabels.GearLossTolerance(2)
        };

        foreach (var value in values)
        {
            Assert.That(value, Is.Not.Empty);
            Assert.That(char.IsLetter(value[0]), Is.True, "每个参数都必须以中文名称开头：" + value);
        }
    }

    [Test]
    public void PickupPriorityCoversEveryTier()
    {
        Assert.That(StrategyLabels.PickupPriority(0), Is.EqualTo("优先拾取 价值"));
        Assert.That(StrategyLabels.PickupPriority(2), Is.EqualTo("优先拾取 材料"));
        Assert.That(StrategyLabels.PickupPriority(3), Is.EqualTo("优先拾取 装备"));
        Assert.That(StrategyLabels.PickupPriority(4), Is.EqualTo("优先拾取 收集品"));
        // 越界输入不抛错、不越界取数组。
        Assert.That(StrategyLabels.PickupPriority(-3), Is.EqualTo("优先拾取 价值"));
        Assert.That(StrategyLabels.PickupPriority(99), Is.EqualTo("优先拾取 收集品"));
    }

    [Test]
    public void GearToleranceMapsThreeTiers()
    {
        Assert.That(StrategyLabels.GearLossTolerance(1), Is.EqualTo("装备损失容忍 低"));
        Assert.That(StrategyLabels.GearLossTolerance(2), Is.EqualTo("装备损失容忍 中"));
        Assert.That(StrategyLabels.GearLossTolerance(3), Is.EqualTo("装备损失容忍 高"));
        Assert.That(StrategyLabels.GearLossTolerance(5), Is.EqualTo("装备损失容忍 高"));
    }

    // ------------------------------------------------------------------ 卡片摘要

    [Test]
    public void PresetSummaryCarriesNameIntentAndThreshold()
    {
        Assert.That(StrategyLabels.PresetSummary(Preset("均衡", .5, 5, 35, 50, 2)),
            Is.EqualTo("均衡 · 标准曲线 · 门槛 50%"));
        Assert.That(StrategyLabels.PresetSummary(Preset("保守", .35, 3, 45, 65, 1)),
            Is.EqualTo("保守 · 物品一多就走 · 门槛 35%"));
        Assert.That(StrategyLabels.PresetSummary(Preset("激进", .7, 7, 20, 35, 3)),
            Is.EqualTo("激进 · 快死才走 · 门槛 70%"));
    }

    /// <summary>未知预设名（JSON 改名）时仍要能读，只是省略意图段。</summary>
    [Test]
    public void UnknownPresetNameStillReads()
    {
        Assert.That(StrategyLabels.PresetSummary(Preset("自定义", .42, 5, 35, 50, 2)),
            Is.EqualTo("自定义 · 门槛 42%"));
        Assert.That(StrategyLabels.PresetSummary(null), Is.Empty);
    }

    /// <summary>
    /// 单卡视口（卡宽 ~100px）用紧凑摘要：预设名已在标题行，摘要只留意图 + 门槛。
    /// 长度必须能一行放下，否则会被裁掉。
    /// </summary>
    [Test]
    public void CompactSummaryDropsRedundantPresetName()
    {
        Assert.That(StrategyLabels.PresetSummaryCompact(Preset("均衡", .5, 5, 35, 50, 2)),
            Is.EqualTo("标准曲线 · 门槛50%"));
        Assert.That(StrategyLabels.PresetSummaryCompact(Preset("保守", .35, 3, 45, 65, 1)),
            Is.EqualTo("物品一多就走 · 门槛35%"));
        Assert.That(StrategyLabels.PresetSummaryCompact(Preset("自定义", .42, 5, 35, 50, 2)),
            Is.EqualTo("门槛42%"));
        Assert.That(StrategyLabels.PresetSummaryCompact(null), Is.Empty);

        // 最长那档也必须够短（11px 字号、100px 卡宽约放得下 12 个中文字）。
        Assert.That(StrategyLabels.PresetSummaryCompact(Preset("保守", .35, 3, 45, 65, 1)).Length,
            Is.LessThanOrEqualTo(14));
    }

    // ------------------------------------------------------------------ 决策理由行

    [Test]
    public void ContinueReasonShowsRiskBelowThreshold()
    {
        Assert.That(StrategyLabels.DecisionReason(.42f, .50f, "继续深入 · 风险 0.42 / 门槛 0.50"),
            Is.EqualTo("继续：风险 0.42 < 门槛 0.50"));
    }

    [Test]
    public void RetreatReasonShowsRiskAtOrAboveThreshold()
    {
        Assert.That(StrategyLabels.DecisionReason(.55f, .50f, "撤离 · 风险 0.55 / 门槛 0.50"),
            Is.EqualTo("撤离：风险 0.55 ≥ 门槛 0.50"));
    }

    /// <summary>门后硬门槛理由（血量线/目标层）没有「风险 vs 门槛」比较，原样展示。</summary>
    [Test]
    public void HardRetreatReasonPassesThrough()
    {
        Assert.That(StrategyLabels.DecisionReason(0f, 0f, "撤离 · 血量低于 35%"),
            Is.EqualTo("撤离 · 血量低于 35%"));
    }

    /// <summary>还没做过门后决策（层内房间之间）时整行隐藏。</summary>
    [Test]
    public void NoDecisionHidesTheReasonLine()
    {
        Assert.That(StrategyLabels.DecisionReason(.42f, .5f, null), Is.Empty);
        Assert.That(StrategyLabels.DecisionReason(.42f, .5f, string.Empty), Is.Empty);
    }

    // ------------------------------------------------------------------ 概率文案

    [Test]
    public void ProbabilityIsAlwaysSelfDescribing()
    {
        Assert.That(StrategyLabels.ProbabilityLine(.68f), Is.EqualTo("继续概率 68%"));
        Assert.That(StrategyLabels.ProbabilityLine(0f), Is.EqualTo("继续概率 0%"));
        Assert.That(StrategyLabels.ProbabilityLine(1f), Is.EqualTo("继续概率 100%"));
        Assert.That(StrategyLabels.ProbabilityLine(float.NaN), Is.EqualTo("继续概率 0%"));
    }

    /// <summary>
    /// 没有有效预测时绝不能显示 0%：那会被读成「一定撤离」。占位仍自带「继续概率」与「%」，
    /// 读数行始终是同一个单位、同一句话。
    /// </summary>
    [Test]
    public void InvalidForecastShowsAPlaceholderInsteadOfZero()
    {
        Assert.That(StrategyLabels.ProbabilityLine(0f, false), Is.EqualTo(StrategyLabels.ProbabilityUnknown));
        Assert.That(StrategyLabels.ProbabilityUnknown, Does.Contain("继续概率"));
        Assert.That(StrategyLabels.ProbabilityUnknown, Does.Contain("%"));
        Assert.That(StrategyLabels.ProbabilityUnknown, Does.Not.Contain("0%"));
        Assert.That(StrategyLabels.ProbabilityLine(0f, true), Is.EqualTo("继续概率 0%"),
            "有有效预测时 0% 才是真的 0%。");
        Assert.That(StrategyLabels.ProbabilityLine(.42f, true), Is.EqualTo(StrategyLabels.ProbabilityLine(.42f)));
    }

    [Test]
    public void RateLabelIsARealPhrase()
    {
        Assert.That(StrategyLabels.RateLabel, Is.EqualTo("继续向前概率"));
        Assert.That(StrategyLabels.RateLabel, Does.Not.Contain("%"));
    }

    // ------------------------------------------------------------------ 单一激活（默认保守）

    [Test]
    public void EachValidIndexMapsToItsOwnCard()
    {
        Assert.That(StrategyLabels.ActivePreset(0, 3), Is.EqualTo(0), "0 = 保守。");
        Assert.That(StrategyLabels.ActivePreset(1, 3), Is.EqualTo(1), "1 = 均衡。");
        Assert.That(StrategyLabels.ActivePreset(2, 3), Is.EqualTo(2), "2 = 激进。");
    }

    [Test]
    public void MissingIndexClampsToCautious()
    {
        Assert.That(StrategyLabels.ActivePreset(default(int), 3), Is.EqualTo(0), "缺省快照必须显示保守。");
        Assert.That(StrategyLabels.ActivePreset(-1, 3), Is.EqualTo(0));
        Assert.That(StrategyLabels.ActivePreset(-99, 3), Is.EqualTo(0));
        Assert.That(StrategyLabels.ActivePreset(2, 0), Is.EqualTo(0), "规则未就绪时恒为 0。");
    }

    /// <summary>无论输入如何，结果恒落在 [0, count-1]：同一时刻只能有一个激活。</summary>
    [Test]
    public void ActiveIsAlwaysSingleAndInRange()
    {
        for (int count = 1; count <= 4; count++)
        {
            for (int index = -3; index <= 6; index++)
            {
                int active = StrategyLabels.ActivePreset(index, count);
                Assert.That(active, Is.InRange(0, count - 1), $"index={index} count={count}");
                Assert.That(StrategyLabels.ActivePreset(index, count), Is.EqualTo(active), "必须幂等。");
            }
        }
    }

    // ------------------------------------------------------------------ 过半吸附（单卡视口）

    /// <summary>单卡视口：视口 106、content 308 = 3 页，可滚距离 202，一页宽 ≈ 102.67。</summary>
    private const float Viewport = 106f;
    private const float Content = 308f;

    [Test]
    public void SnapRestsExactlyOnEachPageWhenAlreadyThere()
    {
        for (int page = 0; page < 3; page++)
        {
            float normalized = PageScroll(page);
            Assert.That(StrategyPanelView.SnapIndex(normalized, 3, Content, Viewport,
                StrategyPanelView.CommitThreshold), Is.EqualTo(page));
        }
    }

    [Test]
    public void UnderHalfStaysOnCurrentPage()
    {
        // 从第 0 页拖出「不到半页」：必须回弹到 0。
        Assert.That(SnapAt(normalizedFromPages(0.4f)), Is.EqualTo(0));

        // 从第 1 页往回拖不到半页：必须回到 1。
        Assert.That(SnapAt(normalizedFromPages(1.4f)), Is.EqualTo(1));
        Assert.That(SnapAt(normalizedFromPages(1.45f)), Is.EqualTo(1));
    }

    /// <summary>用户口径：向左拖过半程 → 吸附到下一档。</summary>
    [Test]
    public void OverHalfAdvancesToNextPage()
    {
        Assert.That(SnapAt(normalizedFromPages(0.51f)), Is.EqualTo(1));
        Assert.That(SnapAt(normalizedFromPages(1.51f)), Is.EqualTo(2));
    }

    [Test]
    public void ThresholdBoundaryIsInclusive()
    {
        // 页内进度正好 0.5：按 >= 进下一档（半个页身即算过半）。
        Assert.That(SnapAt(normalizedFromPages(0.5f)), Is.EqualTo(1));
        Assert.That(SnapAt(normalizedFromPages(0.499f)), Is.EqualTo(0));
    }

    [Test]
    public void SnapClampsAtBothEnds()
    {
        Assert.That(StrategyPanelView.SnapIndex(-5f, 3, Content, Viewport,
            StrategyPanelView.CommitThreshold), Is.EqualTo(0));
        Assert.That(StrategyPanelView.SnapIndex(9f, 3, Content, Viewport,
            StrategyPanelView.CommitThreshold), Is.EqualTo(2));
        Assert.That(StrategyPanelView.SnapIndex(float.NaN, 3, Content, Viewport,
            StrategyPanelView.CommitThreshold), Is.EqualTo(0));
    }

    /// <summary>不滚（content ≤ viewport）或只有 1 档时恒为 0：不出现除零或 -1。</summary>
    [Test]
    public void UnscrollableOrSinglePageIsAlwaysZero()
    {
        Assert.That(StrategyPanelView.SnapIndex(.7f, 1, Content, Viewport, .5f), Is.EqualTo(0));
        Assert.That(StrategyPanelView.SnapIndex(.7f, 0, Content, Viewport, .5f), Is.EqualTo(0));
        Assert.That(StrategyPanelView.SnapIndex(.7f, 3, 100f, 100f, .5f), Is.EqualTo(0));
        Assert.That(StrategyPanelView.SnapIndex(.7f, 3, 0f, 0f, .5f), Is.EqualTo(0));
    }

    /// <summary>一页宽必须 ≈ 视口宽，这才是「单卡视口」；否则窗口会露出 1.8 张。</summary>
    [Test]
    public void OnePageWidthMatchesViewport()
    {
        float pageWidth = Content / 3f;
        Assert.That(pageWidth, Is.EqualTo(Viewport).Within(4f),
            $"一页宽 {pageWidth:F1} 必须≈视口宽 {Viewport:F1}（单卡视口）。");
    }

    [Test]
    public void PageScrollIsMonotonicAndInRange()
    {
        float previous = -1f;
        for (int page = 0; page < 3; page++)
        {
            float normalized = PageScroll(page);
            Assert.That(normalized, Is.InRange(0f, 1f));
            Assert.That(normalized, Is.GreaterThan(previous));
            previous = normalized;
        }
        Assert.That(PageScroll(0), Is.EqualTo(0f));
        Assert.That(PageScroll(2), Is.EqualTo(1f).Within(1e-4f));
    }

    // ---- 辅助：把「小数页号」写成真实归一化位置 ----
    private static float PageScroll(int page) =>
        StrategyPanelView.PageScrollPosition(page, 3, Content, Viewport);

    /// <summary>小数页号 → ScrollRect 归一化位置（PageScroll 的逆运算）。</summary>
    private static float normalizedFromPages(float fractionalPage)
    {
        float pageWidth = Content / 3f;
        float scrollable = Content - Viewport;
        return Mathf.Clamp01(fractionalPage * pageWidth / scrollable);
    }

    private static int SnapAt(float normalized) =>
        StrategyPanelView.SnapIndex(normalized, 3, Content, Viewport, StrategyPanelView.CommitThreshold);

    // ------------------------------------------------------------------ 拖动守卫 / 提交闸门

    /// <summary>
    /// 用户口径：手指还按着时**绝不吸附**。否则 ScrollRect 每帧派发的 onValueChanged
    /// 会让吸附把轨道从手指下抢走，表现为「滑不动、选不中」。
    /// </summary>
    [Test]
    public void NeverSnapsWhileThePointerIsPressed()
    {
        Assert.That(StrategyPanelView.ShouldAttemptSnap(true, true, 3, true), Is.False,
            "按下期间必须完全不吸附。");
        Assert.That(StrategyPanelView.ShouldAttemptSnap(true, false, 3, true), Is.False);
        Assert.That(StrategyPanelView.ShouldAttemptSnap(true, true, 1, true), Is.False);
    }

    /// <summary>只有「松开 + 有位置 + 多卡 + 可滚」四项齐全才吸附。</summary>
    [Test]
    public void SnapRequiresEveryPrecondition()
    {
        Assert.That(StrategyPanelView.ShouldAttemptSnap(false, true, 3, true), Is.True, "正常松手后应吸附。");
        Assert.That(StrategyPanelView.ShouldAttemptSnap(false, false, 3, true), Is.False, "没读过位置不吸附。");
        Assert.That(StrategyPanelView.ShouldAttemptSnap(false, true, 1, true), Is.False, "只有一张卡不吸附。");
        Assert.That(StrategyPanelView.ShouldAttemptSnap(false, true, 3, false), Is.False, "卡片条不可滚不吸附。");
    }

    /// <summary>
    /// 一次拖动只提交一次：目标与展示档一致时不动存档，同一目标重复提交被闸门挡住，
    /// 换目标仍要提交（用户改了主意）。
    /// </summary>
    [Test]
    public void PresetCommitsExactlyOncePerNewTarget()
    {
        Assert.That(StrategyPanelView.ShouldCommitPreset(1, 3, 0, -1), Is.True, "换档必须提交。");
        Assert.That(StrategyPanelView.ShouldCommitPreset(0, 3, 0, -1), Is.False, "停在原档不重复写存档。");
        Assert.That(StrategyPanelView.ShouldCommitPreset(1, 3, 0, 1), Is.False, "同一目标不得二次提交。");
        Assert.That(StrategyPanelView.ShouldCommitPreset(2, 3, 0, 2), Is.False, "同一目标不得二次提交。");
        Assert.That(StrategyPanelView.ShouldCommitPreset(2, 3, 0, 1), Is.True, "目标变了仍要提交。");
        Assert.That(StrategyPanelView.ShouldCommitPreset(-1, 3, 0, -1), Is.False, "越界下标绝不提交。");
        Assert.That(StrategyPanelView.ShouldCommitPreset(3, 3, 0, -1), Is.False, "越界下标绝不提交。");
    }

    /// <summary>吸附目标只会是三个离散页 0/1/2，且与「过半」判据一致。</summary>
    [Test]
    public void SnapTargetsStayOnDiscretePages()
    {
        for (int step = 0; step <= 40; step++)
        {
            float normalized = normalizedFromPages(step * 2f / 40f);
            int target = SnapAt(normalized);
            Assert.That(target, Is.InRange(0, 2), $"归一化位置 {normalized:F3} 的落点越界。");
            float rest = PageScroll(target);
            Assert.That(SnapAt(rest), Is.EqualTo(target), "落点必须自洽：再次吸附仍停在同一页。");
        }
    }
}
