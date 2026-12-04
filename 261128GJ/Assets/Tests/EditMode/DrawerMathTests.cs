using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// <see cref="DrawerMath"/> 的纯几何判定：收起偏移量与松手落点。
///
/// 坐标约定：RightPanel 的 anchor/pivot 都是 (1, 0.5)，所以 x = 0 是完全展开，
/// x 越大越往右滑出（收起）。
/// </summary>
public sealed class DrawerMathTests
{
    private const float Width = 200f;
    private const float Peek = 8f;
    private const float Threshold = 0.25f;

    // ------------------------------------------------------------------ 收起偏移

    /// <summary>收起位置 = 宽度 - 露出像素，保证左边缘仍留一条把手。</summary>
    [Test]
    public void ClosedPositionLeavesOnlyThePeekStrip()
    {
        Assert.That(DrawerMath.ClosedX(Width, Peek), Is.EqualTo(Width - Peek).Within(1e-4f));
        Assert.That(DrawerMath.ClosedX(200f, 8f), Is.EqualTo(192f).Within(1e-4f));
    }

    /// <summary>布局还没出来（宽度 0）时按展开处理，绝不把面板甩到屏幕外。</summary>
    [Test]
    public void UnknownWidthStaysAtOpenPosition()
    {
        Assert.That(DrawerMath.ClosedX(0f, Peek), Is.EqualTo(DrawerMath.OpenX));
        Assert.That(DrawerMath.ClosedX(-5f, Peek), Is.EqualTo(DrawerMath.OpenX));
    }

    /// <summary>露出像素大于宽度时钳到 0，不会出现负偏移把面板推到左边。</summary>
    [Test]
    public void PeekLargerThanWidthClampsToOpenPosition()
    {
        Assert.That(DrawerMath.ClosedX(Width, 500f), Is.EqualTo(0f));
    }

    // ------------------------------------------------------------------ 松手落点

    /// <summary>向右划（手指把面板往外推）→ 收起。</summary>
    [Test]
    public void SwipeRightCloses()
    {
        Assert.That(DrawerMath.DecideTarget(+80f, Width, Threshold, isOpen: true), Is.False);
        Assert.That(DrawerMath.DecideTarget(+80f, Width, Threshold, isOpen: false), Is.False);
    }

    /// <summary>向左划 → 展开。</summary>
    [Test]
    public void SwipeLeftOpens()
    {
        Assert.That(DrawerMath.DecideTarget(-80f, Width, Threshold, isOpen: true), Is.True);
        Assert.That(DrawerMath.DecideTarget(-80f, Width, Threshold, isOpen: false), Is.True);
    }

    /// <summary>位移没到阈值 → 回弹到原状态（展开的仍展开、收起的仍收起）。</summary>
    [Test]
    public void UnderThresholdSnapsBackToCurrentState()
    {
        const float small = Threshold * Width * 0.5f;   // 25px < 50px 阈值

        Assert.That(DrawerMath.DecideTarget(+small, Width, Threshold, isOpen: true), Is.True);
        Assert.That(DrawerMath.DecideTarget(+small, Width, Threshold, isOpen: false), Is.False);
        Assert.That(DrawerMath.DecideTarget(-small, Width, Threshold, isOpen: true), Is.True);
        Assert.That(DrawerMath.DecideTarget(-small, Width, Threshold, isOpen: false), Is.False);
    }

    /// <summary>阈值边界：正好等于阈值仍算不过（不触发），略超即触发。</summary>
    [Test]
    public void ThresholdBoundaryIsExclusive()
    {
        float exact = Threshold * Width;

        Assert.That(DrawerMath.DecideTarget(0f, Width, Threshold, isOpen: true), Is.True, "零位移必须回弹。");
        Assert.That(DrawerMath.DecideTarget(exact, Width, Threshold, isOpen: true), Is.True, "正好等于阈值不触发。");
        Assert.That(DrawerMath.DecideTarget(exact + 1f, Width, Threshold, isOpen: true), Is.False, "略超阈值即收起。");
        Assert.That(DrawerMath.DecideTarget(-exact - 1f, Width, Threshold, isOpen: false), Is.True, "略超阈值即展开。");
    }

    /// <summary>宽度未知时不改变状态，避免首帧误判。</summary>
    [Test]
    public void UnknownWidthKeepsCurrentState()
    {
        Assert.That(DrawerMath.DecideTarget(999f, 0f, Threshold, isOpen: true), Is.True);
        Assert.That(DrawerMath.DecideTarget(-999f, 0f, Threshold, isOpen: false), Is.False);
    }
}
