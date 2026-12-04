using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// <see cref="PagePager.SetGestureGate"/> 的 UI 级手势门禁：右侧策略侧拉栏展开时，
/// 底层横向翻页与纵向滚动手势必须被吞掉；收起后立刻恢复。
///
/// 门禁与弹层计数是两条独立来源，任一为真即屏蔽。
/// </summary>
public sealed class StrategyGestureGateTests
{
    private static PagePager NewPager(out GameObject root)
    {
        root = new GameObject("Pager", typeof(RectTransform));
        return root.AddComponent<PagePager>();
    }

    private static PointerEventData Pointer(int id, Vector2? position = null) =>
        new(EventSystem.current)
        {
            pointerId = id,
            button = PointerEventData.InputButton.Left,
            position = position ?? Vector2.zero,
            pressPosition = Vector2.zero
        };

    // ------------------------------------------------------------------ 门禁本身

    [Test]
    public void GateBlocksOnlyWhileItReportsTrue()
    {
        var pager = NewPager(out var root);
        try
        {
            Assert.That(pager.IsGestureBlocked, Is.False, "默认没有门禁，不得屏蔽。");

            bool open = true;
            pager.SetGestureGate(() => open);
            Assert.That(pager.IsGestureGateOpen, Is.True);
            Assert.That(pager.IsGestureBlocked, Is.True, "门禁为真时必须屏蔽。");

            open = false;
            Assert.That(pager.IsGestureBlocked, Is.False, "实时读状态：门禁一关就恢复。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>门禁委托抛异常时按「不屏蔽」处理：宁可漏挡一次，也不能把翻页永久锁死。</summary>
    [Test]
    public void ThrowingGateNeverLocksThePager()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.SetGestureGate(() => throw new System.InvalidOperationException("boom"));
            Assert.That(pager.IsGestureGateOpen, Is.False);
            Assert.That(pager.IsGestureBlocked, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ClearGestureGateRestoresGestures()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.SetGestureGate(() => true);
            Assert.That(pager.IsGestureBlocked, Is.True);

            pager.ClearGestureGate();
            Assert.That(pager.IsGestureBlocked, Is.False);
            Assert.That(pager.IsGestureGateOpen, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // ------------------------------------------------------------------ 手势被吞

    /// <summary>门禁生效期间：注入按下采样不得进入 Pending，更不得移动轨道。</summary>
    [Test]
    public void GateSwallowsHorizontalDrags()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.SetGestureGate(() => true);
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;

            pager.StepGesture(true, new Vector2(200f, 200f));
            pager.StepGesture(true, new Vector2(100f, 200f));
            pager.StepGesture(true, new Vector2(0f, 200f));

            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
                "侧拉栏展开期间横向手势必须被吞。");
            Assert.That(pager.IsDragging, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>uGUI 兼容通道同样要挡住：不能靠 IEndDrag 绕过门禁翻页。</summary>
    [Test]
    public void GateSwallowsBeginDragEvents()
    {
        var pager = NewPager(out var root);
        try
        {
            pager.SetGestureGate(() => true);

            pager.OnBeginDrag(Pointer(3, new Vector2(100f, 100f)));
            Assert.That(pager.IsDragging, Is.False, "门禁生效时 OnBeginDrag 不得起手。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>收起侧拉栏（门禁转假）后手势必须立刻恢复，不留任何抑制态。</summary>
    [Test]
    public void ClosingTheGateRestoresGestures()
    {
        var pager = NewPager(out var root);
        try
        {
            bool open = true;
            pager.SetGestureGate(() => open);
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;

            // 展开期间按着不放。
            pager.StepGesture(true, new Vector2(200f, 400f));
            pager.StepGesture(true, new Vector2(100f, 400f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle));

            open = false;
            pager.StepGesture(true, new Vector2(100f, 400f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Idle),
                "解除门禁不得凭空起手（要等真正的抬起 → 下一次按下）。");

            pager.StepGesture(false, new Vector2(100f, 400f));
            pager.StepGesture(true, new Vector2(100f, 400f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.Pending),
                "抬起后的下一次按下必须能重新起手。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>门禁与弹层是「或」关系：弹层关掉但侧拉栏还开着，仍然要屏蔽。</summary>
    [Test]
    public void GateAndSheetsAreIndependentSources()
    {
        SheetBase.ResetStatics();
        var pager = NewPager(out var root);
        try
        {
            pager.SetGestureGate(() => true);
            Assert.That(SheetBase.OpenCount, Is.Zero);
            Assert.That(pager.IsGestureBlocked, Is.True, "弹层全关时门禁仍要独立生效。");

            pager.SetGestureGate(() => false);
            Assert.That(pager.IsGestureBlocked, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }
}
