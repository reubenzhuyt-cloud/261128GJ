using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 关卡进度过渡的全部纯计算：是否过渡、缩放插值、回弹曲线。
/// 不碰 Unity 对象，也不依赖场景。
/// </summary>
public sealed class StageTransitionMathTests
{
    // ------------------------------------------------------------------ 是否过渡

    [Test]
    public void AdjacentMoveInSameDepthTransitions()
    {
        Assert.That(StageTransitionMath.ShouldTransition(2, 3, 1, 1, true), Is.True, "2→3 同行相邻，必须过渡。");
        Assert.That(StageTransitionMath.ShouldTransition(3, 2, 1, 1, true), Is.True, "3→2 反向相邻，也必须过渡。");
        Assert.That(StageTransitionMath.ShouldTransition(0, 1, 1, 1, true), Is.True);
    }

    [Test]
    public void JumpingTwoOrMoreCellsSnaps()
    {
        Assert.That(StageTransitionMath.ShouldTransition(2, 4, 1, 1, true), Is.False, "跨 2 格必须瞬时。");
        Assert.That(StageTransitionMath.ShouldTransition(0, 4, 1, 1, true), Is.False, "跨 4 格必须瞬时。");
        Assert.That(StageTransitionMath.ShouldTransition(4, 0, 1, 1, true), Is.False, "回跳到 0 也必须瞬时。");
    }

    [Test]
    public void DepthChangeSnaps()
    {
        Assert.That(StageTransitionMath.ShouldTransition(2, 3, 1, 2, true), Is.False,
            "换层时整排标签前缀都要换，插值没有意义，必须瞬时。");
        Assert.That(StageTransitionMath.ShouldTransition(0, 1, 3, 4, true), Is.False);
    }

    [Test]
    public void FirstApplySnaps()
    {
        Assert.That(StageTransitionMath.ShouldTransition(-1, 0, 0, 1, false), Is.False,
            "没有旧状态时一律瞬时。");
        Assert.That(StageTransitionMath.ShouldTransition(0, 1, 1, 1, false), Is.False,
            "即使索引相邻，首次 Apply 也必须瞬时（不能开局飘）。");
    }

    [Test]
    public void SameIndexDoesNotTransition()
    {
        Assert.That(StageTransitionMath.ShouldTransition(2, 2, 1, 1, true), Is.False, "原地不动不播过渡。");
    }

    [Test]
    public void InvalidIndexesSnap()
    {
        Assert.That(StageTransitionMath.ShouldTransition(-1, 2, 1, 1, true), Is.False);
        Assert.That(StageTransitionMath.ShouldTransition(2, -1, 1, 1, true), Is.False);
    }

    // ------------------------------------------------------------------ 插值

    [Test]
    public void ScaleAtEndpoints()
    {
        Assert.That(StageTransitionMath.ScaleAt(0.5f, 0.75f, 0f), Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(StageTransitionMath.ScaleAt(0.5f, 0.75f, 1f), Is.EqualTo(0.75f).Within(1e-5f));
    }

    [Test]
    public void ScaleAtClampsOutOfRange()
    {
        Assert.That(StageTransitionMath.ScaleAt(0.5f, 0.75f, -1f), Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(StageTransitionMath.ScaleAt(0.5f, 0.75f, 2f), Is.EqualTo(0.75f).Within(1e-5f));
    }

    [Test]
    public void ScaleAtIsMonotonic()
    {
        float previous = float.MinValue;
        for (int i = 0; i <= 10; i++)
        {
            float value = StageTransitionMath.ScaleAt(0.5f, 0.75f, i / 10f);
            Assert.That(value, Is.GreaterThanOrEqualTo(previous), $"t={i / 10f} 处出现回退。");
            previous = value;
        }
    }

    [Test]
    public void EaseOutQuadEndpointsAndDeceleration()
    {
        Assert.That(StageTransitionMath.EaseOutQuad(0f), Is.EqualTo(0f).Within(1e-5f));
        Assert.That(StageTransitionMath.EaseOutQuad(1f), Is.EqualTo(1f).Within(1e-5f));
        // 前半程走得比线性快（缓出特征）
        Assert.That(StageTransitionMath.EaseOutQuad(0.25f), Is.GreaterThan(0.25f),
            "缓出应当起步更快。");
    }

    [Test]
    public void ShrinkGoesFromActiveToInactive()
    {
        Assert.That(StageTransitionMath.ShrinkScale(0.75f, 0.5f, 0f), Is.EqualTo(0.75f).Within(1e-5f));
        Assert.That(StageTransitionMath.ShrinkScale(0.75f, 0.5f, 1f), Is.EqualTo(0.5f).Within(1e-5f));
    }

    // ------------------------------------------------------------------ 回弹

    [Test]
    public void OvershootPeaksAboveSettleAndEndsExactly()
    {
        const float from = 0.5f;
        const float settle = 0.75f;
        float peak = StageTransitionMath.PeakFor(settle, 1.09f);

        Assert.That(StageTransitionMath.OvershootScale(from, peak, settle, 0f), Is.EqualTo(from).Within(1e-5f));
        Assert.That(StageTransitionMath.OvershootScale(from, peak, settle, 1f), Is.EqualTo(settle).Within(1e-5f),
            "t=1 必须严格落在终值上，不能留下偏移。");

        float maxSeen = 0f;
        for (int i = 0; i <= 100; i++)
            maxSeen = Mathf.Max(maxSeen, StageTransitionMath.OvershootScale(from, peak, settle, i / 100f));

        Assert.That(maxSeen, Is.GreaterThan(settle), "回弹峰值必须大于终值。");
        Assert.That(maxSeen, Is.EqualTo(peak).Within(0.02f), "峰值应当接近 PeakFor 算出的值。");
    }

    [Test]
    public void PeakIsAlwaysAboveBase()
    {
        Assert.That(StageTransitionMath.PeakFor(0.75f, 1.09f), Is.GreaterThan(0.75f));
        Assert.That(StageTransitionMath.PeakFor(0.75f, 1.09f), Is.EqualTo(0.75f * 1.09f).Within(1e-5f));
        Assert.That(StageTransitionMath.PeakFor(0.5f, 1f), Is.EqualTo(0.5f).Within(1e-5f),
            "倍率 1 表示不回弹，峰值等于基准。");
        Assert.That(StageTransitionMath.PeakFor(0.5f, 0.5f), Is.EqualTo(0.5f).Within(1e-5f),
            "倍率 <1 时不得把峰值压到基准以下。");
    }

    [Test]
    public void DefaultsMatchUserLayout()
    {
        // 用户把场景里第一个格做成了 0.75 的样张，代码默认值必须与之对齐。
        Assert.That(StageTransitionMath.DefaultActiveScale, Is.EqualTo(0.75f));
        Assert.That(StageTransitionMath.DefaultInactiveScale, Is.EqualTo(0.5f));
        Assert.That(StageTransitionMath.DefaultDashScale, Is.EqualTo(0.5f));
    }

    [Test]
    public void TransitionDurationsAreShortAndOvershootCoversTransition()
    {
        Assert.That(StageTransitionMath.DefaultTransitionSeconds, Is.LessThanOrEqualTo(0.3f),
            "过渡应当短促（约 0.18s）。");
        Assert.That(StageTransitionMath.DefaultOvershootSeconds,
            Is.GreaterThanOrEqualTo(StageTransitionMath.DefaultTransitionSeconds),
            "回弹应覆盖过渡，否则会先回位再跳。");
    }
}
