using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// P2/P3 左右滑动翻页的回归：手势屏蔽必须**只**在覆盖层确实打开、且只在它所属的那一页生效。
///
/// 用户报的 bug：P2/P3 横滑不翻页。根因有两层：
/// <list type="number">
/// <item>门禁只读 <c>DrawerPanelView.IsOpen</c> 且**没有页作用域**，P1 的侧拉一旦留在打开态，
/// 翻到 P2/P3 后门禁仍然为真（跨页 latch）⇒ 横向全被吞。</item>
/// <item>弹层用计数，关了就为假 —— 这条本身正确，这里一并回归。</item>
/// </list>
/// 修复后：<see cref="PagePager.SetPageGestureGate"/> 把门禁绑到所属页；非该页一律放行。
/// </summary>
public sealed class PagePagerGestureScopeTests
{
    private static PagePager NewPagerWithTrack(out GameObject root, out RectTransform track)
    {
        root = new GameObject("Pager", typeof(RectTransform));
        var trackGo = new GameObject("Track", typeof(RectTransform));
        trackGo.transform.SetParent(root.transform, false);
        track = (RectTransform)trackGo.transform;
        track.sizeDelta = new Vector2(1290f, 100f);

        var pager = root.AddComponent<PagePager>();
        var serialized = new UnityEditor.SerializedObject(pager);
        serialized.FindProperty("track").objectReferenceValue = track;
        serialized.FindProperty("pageWidth").floatValue = 430f;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return pager;
    }

    // ------------------------------------------------------------------ 页作用域

    /// <summary>门禁绑到 P1：在 P1 屏蔽，翻到 P2/P3 立刻放行（不跨页 latch）。</summary>
    [Test]
    public void PageScopedGateOnlyBlocksItsOwnPage()
    {
        SheetBase.ResetStatics();
        var pager = NewPagerWithTrack(out var root, out _);
        try
        {
            bool drawerOpen = true;
            pager.SetPageGestureGate(0, () => drawerOpen);

            Assert.That(pager.CurrentPage, Is.Zero);
            Assert.That(pager.IsGestureBlocked, Is.True, "P1 上侧拉展开 → 屏蔽。");

            pager.GoTo(1, false);
            Assert.That(pager.IsGestureBlocked, Is.False, "翻到 P2 后必须放行：侧拉是 P1 的覆盖层。");

            pager.GoTo(2, false);
            Assert.That(pager.IsGestureBlocked, Is.False, "P3 同理。");

            pager.GoTo(0, false);
            Assert.That(pager.IsGestureBlocked, Is.True, "回到 P1 且侧拉仍开 → 重新屏蔽。");

            drawerOpen = false;
            Assert.That(pager.IsGestureBlocked, Is.False, "侧拉关闭立刻复位（读实时状态）。");
        }
        finally
        {
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>P2/P3 常态（无覆盖层）：横向手势必须真的能翻页，不能被任何门禁吞掉。</summary>
    [Test]
    public void HorizontalDragFlipsPagesOnP2AndP3()
    {
        SheetBase.ResetStatics();
        var pager = NewPagerWithTrack(out var root, out var track);
        try
        {
            pager.SetPageGestureGate(0, () => false); // P1 覆盖层关着
            pager.HitOwnerProbe = _ => PagePager.GestureOwner.None;

            pager.GoTo(1, false);
            Assert.That(track.anchoredPosition.x, Is.EqualTo(-430f).Within(.01f));

            // 向左滑（负 dx）= 下一页。
            pager.StepGesture(true, new Vector2(300f, 400f));
            pager.StepGesture(true, new Vector2(100f, 400f));
            Assert.That(pager.Phase, Is.EqualTo(PagePager.GesturePhase.LockedHorizontal),
                "P2 上向左滑必须由 pager 接管（不能被误判成 Block/None）。");

            pager.StepGesture(false, new Vector2(100f, 400f));
            Assert.That(pager.CurrentPage, Is.EqualTo(2), "P2 向左滑必须翻到 P3。");
        }
        finally
        {
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>纵向手势仍归内容 ScrollRect：pager 不接管、不翻页。</summary>
    [Test]
    public void VerticalDragDoesNotFlipPages()
    {
        SheetBase.ResetStatics();
        var scroll = new GameObject("PageScroll", typeof(RectTransform), typeof(ScrollRect));
        var content = new GameObject("Content", typeof(RectTransform));
        var pager = NewPagerWithTrack(out var root, out _);
        try
        {
            content.transform.SetParent(scroll.transform, false);
            var rect = (RectTransform)scroll.transform;
            rect.sizeDelta = new Vector2(430f, 800f);
            ((RectTransform)content.transform).sizeDelta = new Vector2(430f, 2400f);

            var scrollRect = scroll.GetComponent<ScrollRect>();
            scrollRect.content = (RectTransform)content.transform;
            scrollRect.viewport = rect;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;

            pager.SetPageGestureGate(0, () => false);
            pager.GoTo(1, false);

            pager.StepGesture(true, new Vector2(200f, 700f));
            pager.StepGesture(true, new Vector2(196f, 500f));
            pager.StepGesture(false, new Vector2(196f, 500f));

            Assert.That(pager.CurrentPage, Is.EqualTo(1), "纵向手势不得翻页，页码必须留在 P2。");
        }
        finally
        {
            Object.DestroyImmediate(content);
            Object.DestroyImmediate(scroll);
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    // ------------------------------------------------------------------ 弹层计数

    /// <summary>弹层是真·覆盖层：打开即屏蔽，关掉立刻复位（不得 latch）。</summary>
    [Test]
    public void SheetBlockingIsReleasedOnClose()
    {
        SheetBase.ResetStatics();
        var pager = NewPagerWithTrack(out var root, out _);
        var go = new GameObject("Sheet", typeof(RectTransform));
        var sheet = go.AddComponent<MinimalSheet>();
        try
        {
            pager.SubscribeSheetBlocking();
            sheet.Show();
            Assert.That(SheetBase.OpenCount, Is.EqualTo(1));
            Assert.That(pager.IsGestureBlocked, Is.True, "弹层打开必须屏蔽。");

            sheet.Hide();
            Assert.That(SheetBase.OpenCount, Is.Zero, "关闭必须配平计数。");
            Assert.That(pager.IsGestureBlocked, Is.False, "弹层关闭后必须立刻恢复，不得 latch。");
        }
        finally
        {
            Object.DestroyImmediate(go);
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>页作用域门禁与弹层是「或」关系：任一为真即屏蔽。</summary>
    [Test]
    public void PageGateAndSheetsAreIndependent()
    {
        SheetBase.ResetStatics();
        var pager = NewPagerWithTrack(out var root, out _);
        try
        {
            pager.SetPageGestureGate(1, () => true);
            pager.GoTo(1, false);
            Assert.That(pager.IsGestureBlocked, Is.True, "P2 上的门禁独立生效。");

            pager.GoTo(0, false);
            Assert.That(pager.IsGestureBlocked, Is.False, "换到 P1 后它不得继续生效。");
        }
        finally
        {
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>SetPageGestureGate(null) 等价 ClearGestureGate。</summary>
    [Test]
    public void NullPageGateClears()
    {
        var pager = NewPagerWithTrack(out var root, out _);
        try
        {
            pager.SetPageGestureGate(0, () => true);
            Assert.That(pager.IsGestureBlocked, Is.True);

            pager.SetPageGestureGate(0, null);
            Assert.That(pager.IsGestureBlocked, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
            SheetBase.ResetStatics();
        }
    }

    /// <summary>最小可开合弹层：只验证计数，不参与实例化外观。</summary>
    private sealed class MinimalSheet : SheetBase
    {
    }
}
