using System.Collections.Generic;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 翻页状态机的可重入性：连续多次手势都必须生效（「滑一次就死」的回归防线），
/// 圆点/直接命令必须一次到位，且出页在手势期间保持可接收射线的屏障。
/// 只调用公开接口 + SerializedObject 接线，不需要场景，也不需要 Play Mode。
/// </summary>
public sealed class ExpeditionPagerReentryTests
{
    private const float PageWidth = 430f;

    private GameObject root;
    private RectTransform track;
    private readonly List<CanvasGroup> groups = new();
    private PagePager pager;

    [SetUp]
    public void CreateHierarchy()
    {
        groups.Clear();
        root = new GameObject("Pages", typeof(RectTransform));
        track = new GameObject("Track", typeof(RectTransform)).GetComponent<RectTransform>();
        track.SetParent(root.transform, false);

        var bindings = new PagePager.PageBinding[3];
        for (int i = 0; i < 3; i++)
        {
            var page = new GameObject("Page" + i, typeof(RectTransform), typeof(CanvasGroup));
            page.transform.SetParent(track, false);
            var group = page.GetComponent<CanvasGroup>();
            groups.Add(group);
            bindings[i] = new PagePager.PageBinding
            {
                page = i,
                root = (RectTransform)page.transform,
                group = group,
                scroll = null
            };
        }

        pager = root.AddComponent<PagePager>();
        var serialized = new UnityEditor.SerializedObject(pager);
        serialized.FindProperty("track").objectReferenceValue = track;
        serialized.FindProperty("pageWidth").floatValue = PageWidth;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        pager.BindPages(bindings);
        pager.GoTo(0, false);
    }

    [TearDown]
    public void Destroy()
    {
        // 拆卸必须无条件完成：CancelGesture 里若碰到已销毁引用而抛异常，
        // 之前会让上一套层级泄漏到下一个用例，形成连锁失败。
        try { if (pager) pager.CancelGesture(); }
        catch (System.Exception) { /* 拆场期间的异常不允许阻塞销毁 */ }
        if (root) Object.DestroyImmediate(root);
        root = null;
    }

    private static PointerEventData Pointer(int id, Vector2 position) =>
        new(EventSystem.current)
        {
            pointerId = id,
            button = PointerEventData.InputButton.Left,
            position = position,
            pressPosition = Vector2.zero
        };

    /// <summary>一次完整的横向滑动手势：按下 → 拖过阈值 → 抬起。</summary>
    private void Swipe(int pointerId, float startX, float endX)
    {
        pager.OnPointerDown(Pointer(pointerId, new Vector2(startX, 0f)));
        pager.OnBeginDrag(Pointer(pointerId, new Vector2(startX, 0f)));
        pager.OnDrag(Pointer(pointerId, new Vector2(endX, 0f)));
        pager.OnEndDrag(Pointer(pointerId, new Vector2(endX, 0f)));
        pager.OnPointerUp(Pointer(pointerId, new Vector2(endX, 0f)));
    }

    /// <summary>推进回弹到结束，模拟逐帧。</summary>
    private void Settle()
    {
        for (int i = 0; i < 60 && pager.IsSnapping; i++)
            pager.AdvanceSnap(.016f);
    }

    /// <summary>
    /// 回归：连续两次手势都必须换页。旧实现第一次滑完后 pager 就再也收不到手势。
    /// </summary>
    [Test]
    public void TwoConsecutiveGesturesBothChangeThePage()
    {
        Assert.That(pager.CurrentPage, Is.Zero, "前置条件：从第 0 页开始。");

        Swipe(1, 0f, -260f);           // 向左滑：翻到第 1 页
        Settle();
        Assert.That(pager.CurrentPage, Is.EqualTo(1), "第一次手势必须翻到第 1 页。");

        Swipe(2, 0f, -260f);           // 第二次手势：必须同样生效
        Settle();
        Assert.That(pager.CurrentPage, Is.EqualTo(2), "第二次手势必须继续翻到第 2 页（不能死）。");
    }

    /// <summary>第三次也一样，确认状态机完全可重入而不是「能撑两次」。</summary>
    [Test]
    public void ThreeConsecutiveGesturesKeepWorking()
    {
        Swipe(1, 0f, -260f);
        Settle();
        Swipe(2, 0f, -260f);
        Settle();
        Assert.That(pager.CurrentPage, Is.EqualTo(2));

        Swipe(3, 0f, 260f);            // 反向滑：回第 1 页
        Settle();
        Assert.That(pager.CurrentPage, Is.EqualTo(1), "反向手势在两次手势之后仍必须生效。");
    }

    /// <summary>
    /// 一页范围内的手势结束后，指针/轴/回弹状态必须全部清空，下一次按下才能立即生效。
    /// </summary>
    [Test]
    public void GestureStateIsFullyClearAfterEachGesture()
    {
        Swipe(1, 0f, -120f);                    // 约 1/3 页：提交到第 1 页
        Assert.That(pager.IsDragging, Is.False, "抬起后不得仍处于拖拽态。");
        Settle();
        Assert.That(pager.CurrentPage, Is.EqualTo(1));

        Swipe(2, 0f, -120f);                    // 同样的手势必须再次生效
        Assert.That(pager.IsDragging, Is.False);
        Settle();
        Assert.That(pager.CurrentPage, Is.EqualTo(2), "第二次手势必须继续前进一页。");
    }

    /// <summary>
    /// 手势进行中，出页必须保持 blocksRaycasts=true：子级 ScrollRect 一旦在按下后
    /// 遇到 blocksRaycasts=false 就会永久吞掉这一串事件，pager 再也收不到 EndDrag。
    /// </summary>
    [Test]
    public void OutgoingPageStaysARaycastBarrierWhileDragging()
    {
        try
        {
            pager.OnPointerDown(Pointer(1, new Vector2(0f, 0f)));
            pager.OnBeginDrag(Pointer(1, new Vector2(0f, 0f)));
            pager.OnDrag(Pointer(1, new Vector2(-300f, 0f)));

            Assert.That(groups[0].alpha, Is.LessThan(.9f), "越过约 2/3 页时出页应明显淡出。");
            Assert.That(groups[0].blocksRaycasts, Is.True,
                "手势进行中出页仍必须是射线屏障，否则拖拽事件会丢失、pager 卡死。");
        }
        finally
        {
            // 断言完必须闭合手势，否则会把开着的手势泄漏给下一个用例。
            pager.CancelGesture();
        }
    }

    /// <summary>圆点点击是一次到位：从第 0 页直接到第 2 页，中途不得越过目标。</summary>
    [Test]
    public void DotJumpReachesTheTargetPageInOneStep()
    {
        pager.JumpTo(2);
        Assert.That(pager.IsSnapping, Is.True, "圆点跳转应走短程动画。");

        for (int i = 0; i < 60 && pager.IsSnapping; i++)
            pager.AdvanceSnap(.016f);

        Assert.That(pager.IsSnapping, Is.False);
        Assert.That(pager.CurrentPage, Is.EqualTo(2), "圆点点击必须一次到达目标页。");
        Assert.That(track.anchoredPosition.x, Is.EqualTo(-2 * PageWidth).Within(.01f),
            "必须精确落在第 2 页边界，零残差。");
    }

    /// <summary>跨页跳转（0→2）中途每一帧都要有内容，不能闪空。</summary>
    [Test]
    public void DotJumpAcrossPagesNeverBlanksTheViewport()
    {
        pager.JumpTo(2);

        int guard = 0;
        do
        {
            float sum = 0f;
            for (int i = 0; i < groups.Count; i++) sum += groups[i].alpha;
            Assert.That(sum, Is.GreaterThan(0.5f),
                "跳转过程中所有页面 alpha 之和不得接近 0（会露出空帧）。");
            pager.AdvanceSnap(.016f);
            guard++;
        }
        while (pager.IsSnapping && guard < 120);

        Assert.That(pager.CurrentPage, Is.EqualTo(2));
    }

    /// <summary>
    /// 圆点兜底接线：未挂场景持久监听器的按钮被代码接管，点击一次即到目标页。
    /// </summary>
    [Test]
    public void UnwiredDotButtonGetsAFallbackThatJumpsToItsPage()
    {
        var dotGo = new GameObject("Dot2", typeof(RectTransform), typeof(CanvasGroup),
            typeof(Image), typeof(Button));
        try
        {
            dotGo.transform.SetParent(root.transform, false);
            var button = dotGo.GetComponent<Button>();

            var serialized = new UnityEditor.SerializedObject(pager);
            var entries = serialized.FindProperty("dotButtons");
            entries.arraySize = 1;
            var entry = entries.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("page").intValue = 2;
            entry.FindPropertyRelative("button").objectReferenceValue = button;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // 直接触发私有接线方法（SendMessage 在 EditMode 下会触发 ShouldRunBehaviour 断言）。
            var wire = typeof(PagePager).GetMethod("WireDotButtons",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(wire, Is.Not.Null, "WireDotButtons 必须存在。");
            wire.Invoke(pager, null);

            Assert.That(button.onClick.GetPersistentEventCount(), Is.Zero,
                "兜底接线用的是运行时监听器，不是持久监听器。");

            button.onClick.Invoke();
            for (int i = 0; i < 60 && pager.IsSnapping; i++) pager.AdvanceSnap(.016f);

            Assert.That(pager.CurrentPage, Is.EqualTo(2), "兜底接线的圆点必须跳到它的页。");
        }
        finally
        {
            Object.DestroyImmediate(dotGo);
        }
    }
}
