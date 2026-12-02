using System.Collections.Generic;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 翻页过渡的连续性：页面透明度必须由轨道实时位置推导，出页与入页互补，
/// 因此任何时刻视口里都有内容——这是「轨道停稳后、淡入开始前」空帧缺陷的回归防线。
///
/// 用代码搭最小层级（Track + 三个页 CanvasGroup），不进 Play Mode，也不依赖场景。
/// </summary>
public sealed class ExpeditionPageTransitionTests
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
            groups.Add(group);            bindings[i] = new PagePager.PageBinding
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

    /// <summary>
    /// 翻到相邻页后把轨道摆到半格位置，模拟拖拽到一半：出页与入页 alpha 必须互补为 1，
    /// 且入页不得为 0（否则就是那个「什么都没有」的空帧）。
    /// </summary>
    [TestCase(0, 1)]
    [TestCase(1, 2)]
    [TestCase(2, 1)]
    [TestCase(1, 0)]
    public void HalfwayThroughTransitionBothPagesAreVisibleAndSumToOne(int from, int to)
    {
        pager.GoTo(from, false);

        // 手动把轨道挪到两页正中：progress 应为 0.5。
        float between = -(from + (to > from ? 0.5f : -0.5f)) * PageWidth;
        track.anchoredPosition = new Vector2(between, 0f);
        pager.ApplyTransitionVisuals();

        Assert.That(pager.TransitionProgress, Is.EqualTo(0.5f).Within(.001f),
            "半格偏移必须读作 50% 过渡进度。");

        float outgoing = groups[from].alpha;
        float incoming = groups[to].alpha;

        Assert.That(outgoing, Is.GreaterThan(0f), $"页 {from} 作为出页不能瞬间变空。");
        Assert.That(incoming, Is.GreaterThan(0f), $"页 {to} 作为入页不能是 0（空帧）。");
        Assert.That(outgoing + incoming, Is.EqualTo(1f).Within(.001f),
            "出页与入页的不透明度必须互补为 1，视口才不会出现空洞。");

        // 入页有 0.35 的下限：即使刚露头也必须读作「正在到来」。
        Assert.That(incoming, Is.GreaterThanOrEqualTo(.35f * .5f - .001f),
            "入页不透明度不得低于 0.35 * progress。");

        // 第三页完全不可见。
        for (int i = 0; i < groups.Count; i++)
            if (i != from && i != to)
                Assert.That(groups[i].alpha, Is.Zero, $"未参与的页 {i} 必须完全透明。");
    }

    /// <summary>过渡途中任何一页只要部分可见，就不能被禁用（禁用会让它整帧消失）。</summary>
    [Test]
    public void PartiallyVisiblePagesAreNeverDisabled()
    {
        pager.GoTo(0, false);
        track.anchoredPosition = new Vector2(-PageWidth * .5f, 0f);
        pager.ApplyTransitionVisuals();

        for (int i = 0; i < groups.Count; i++)
        {
            if (groups[i].alpha <= 0f) continue;
            var page = groups[i].gameObject;
            Assert.That(page.activeSelf, Is.True, $"部分可见的页 {i} 不能处于未激活状态。");
            Assert.That(page.activeInHierarchy, Is.True, $"部分可见的页 {i} 不能在层级里失活。");
        }
    }

    /// <summary>低于阈值 alpha 的页不得接收点击，避免看不见的页吞掉输入。</summary>
    [Test]
    public void PageBelowHalfAlphaDoesNotCatchInput()
    {
        pager.GoTo(0, false);
        // progress ≈ 0.1：入页 alpha 约 0.1，远低于可交互阈值。
        track.anchoredPosition = new Vector2(-PageWidth * .1f, 0f);
        pager.ApplyTransitionVisuals();

        Assert.That(groups[1].alpha, Is.LessThan(.5f));
        Assert.That(groups[1].blocksRaycasts, Is.False, "近乎不可见的页不得吞点击。");
        Assert.That(groups[1].interactable, Is.False, "近乎不可见的页不得可交互。");
    }

    /// <summary>落页结束后：目标页必须正好 alpha 1，其余正好 0，且零残差偏移。</summary>
    [Test]
    public void SnapEndsExactlyOnThePageBoundary()
    {
        pager.GoTo(0, false);
        pager.GoTo(1, true);

        // 分段推进回弹，模拟逐帧。
        for (int i = 0; i < 40 && pager.IsSnapping; i++)
            pager.AdvanceSnap(.016f);

        Assert.That(pager.IsSnapping, Is.False, "回弹必须结束。");
        Assert.That(track.anchoredPosition.x, Is.EqualTo(-PageWidth).Within(.001f),
            "回弹必须精确落在页边界，不留残差。");
        Assert.That(groups[1].alpha, Is.EqualTo(1f).Within(.001f), "落定页必须完全不透明。");
        Assert.That(groups[0].alpha, Is.Zero, "离开的页必须完全透明。");
        Assert.That(groups[2].alpha, Is.Zero, "未参与的页必须完全透明。");
    }

    /// <summary>
    /// 页绑定按显式 page 字段匹配：数组顺序打乱也不能错页。
    /// 本用例会替换整套层级，因此自己负责建与拆，不复用 [SetUp] 的对象。
    /// </summary>
    [Test]
    public void BindingsAreMatchedByExplicitPageNumberNotArrayOrder()
    {
        Object.DestroyImmediate(root);
        root = null;

        var localRoot = new GameObject("Pages", typeof(RectTransform));
        var localTrack = new GameObject("Track", typeof(RectTransform)).GetComponent<RectTransform>();
        localTrack.SetParent(localRoot.transform, false);

        var localGroups = new Dictionary<int, CanvasGroup>();
        // 故意反序：数组位置 0 放的是第 2 页。
        var order = new[] { 2, 0, 1 };
        var bindings = new PagePager.PageBinding[3];
        for (int i = 0; i < order.Length; i++)
        {
            int page = order[i];
            var go = new GameObject("Page" + page, typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(localTrack, false);
            var group = go.GetComponent<CanvasGroup>();
            localGroups[page] = group;
            bindings[i] = new PagePager.PageBinding
            {
                page = page,
                root = (RectTransform)go.transform,
                group = group,
                scroll = null
            };
        }

        var localPager = localRoot.AddComponent<PagePager>();
        var serialized = new UnityEditor.SerializedObject(localPager);
        serialized.FindProperty("track").objectReferenceValue = localTrack;
        serialized.FindProperty("pageWidth").floatValue = PageWidth;
        serialized.ApplyModifiedPropertiesWithoutUndo();

        try
        {
            localPager.BindPages(bindings);
            localPager.GoTo(2, false);

            Assert.That(localGroups[2].alpha, Is.EqualTo(1f).Within(.001f),
                "第 2 页必须不透明——即使它在数组的第 0 位。");
            Assert.That(localGroups[0].alpha, Is.Zero);
            Assert.That(localGroups[1].alpha, Is.Zero);
        }
        finally
        {
            Object.DestroyImmediate(localRoot);
        }
    }
}
