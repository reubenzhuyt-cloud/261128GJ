using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// <see cref="PagePagerMath"/> 的纯函数判定 + <see cref="PagePager.ResolveOwner"/> 的上溯行为。
///
/// 回归背景：P2 的页根就是纵向 ScrollRect，页内卡片各自带 Image。旧 <c>ResolveOwner</c>
/// 遇到任意 Graphic 就 <c>return None</c>，纵向拖拽于是既没交给 ScrollRect、pager 也不消费，
/// 表现就是「P2 上下滑动没反应」。这里把「该不该让路」钉成可单测的规则。
/// </summary>
public sealed class PagePagerMathTests
{
    private const float Viewport = 800f;
    private const float TallContent = 2400f;
    private const float ShortContent = 200f;

    // ------------------------------------------------------------------ 可滚性

    /// <summary>内容高于视口 → 有东西可滚。</summary>
    [Test]
    public void ContentTallerThanViewportIsScrollable()
    {
        Assert.That(PagePagerMath.IsScrollable(TallContent, Viewport), Is.True);
    }

    /// <summary>内容矮于视口 → 没有东西可滚。</summary>
    [Test]
    public void ContentShorterThanViewportIsNotScrollable()
    {
        Assert.That(PagePagerMath.IsScrollable(ShortContent, Viewport), Is.False);
    }

    /// <summary>尺寸还没布局出来（0）时按「可滚」处理，绝不因为读不到高度就判死手势。</summary>
    [Test]
    public void UnknownHeightsAreTreatedAsScrollable()
    {
        Assert.That(PagePagerMath.IsScrollable(0f, Viewport), Is.True);
        Assert.That(PagePagerMath.IsScrollable(TallContent, 0f), Is.True);
        Assert.That(PagePagerMath.IsScrollable(0f, 0f), Is.True);
    }

    // ------------------------------------------------------------------ 让路判定

    /// <summary>内容高于视口 → 纵向手势归 ScrollRect。</summary>
    [Test]
    public void TallContentTakesVerticalGesture()
    {
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(true, TallContent, Viewport, 0.5f, -40f, elastic: false),
            Is.True);
    }

    /// <summary>内容矮于视口 → 不归 ScrollRect，避免「不可滚却吞手势」。</summary>
    [Test]
    public void ShortContentDoesNotTakeVerticalGesture()
    {
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(true, ShortContent, Viewport, 0.5f, -40f, elastic: false),
            Is.False);
    }

    /// <summary>命中链上没有 ScrollRect → 不归。</summary>
    [Test]
    public void NoScrollRectNeverTakesVerticalGesture()
    {
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(false, TallContent, Viewport, 0.5f, -40f),
            Is.False);
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(false, 0f, 0f, 0.5f, 0f),
            Is.False);
    }

    // ------------------------------------------------------------------ 边界
    //
    // uGUI 约定：verticalNormalizedPosition = 1 是顶部，= 0 是底部。
    // 手指向上（dragDeltaY > 0）拖内容向上，露出下方内容 → 归一化值减小，需要 > 0 才有余量；
    // 手指向下（dragDeltaY < 0）拖内容向下，露出上方内容 → 归一化值增大，需要 < 1 才有余量。

    /// <summary>已在顶部（1）继续往下拖 → 越过顶部，钳制模式没有余量。</summary>
    [Test]
    public void AtTopSwipingDownHasNoRoomInClampedMode()
    {
        Assert.That(PagePagerMath.HasRoomToward(1f, -50f), Is.False);
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(true, TallContent, Viewport, 1f, -50f, elastic: false),
            Is.False);
    }

    /// <summary>已在顶部往上拖 → 正常往下翻列表，仍有余量。</summary>
    [Test]
    public void AtTopSwipingUpStillHasRoom()
    {
        Assert.That(PagePagerMath.HasRoomToward(1f, 50f), Is.True);
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(true, TallContent, Viewport, 1f, 50f, elastic: false),
            Is.True);
    }

    /// <summary>已在底部（0）继续往上拖 → 越过底部，钳制模式没有余量。</summary>
    [Test]
    public void AtBottomSwipingUpHasNoRoomInClampedMode()
    {
        Assert.That(PagePagerMath.HasRoomToward(0f, 50f), Is.False);
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(true, TallContent, Viewport, 0f, 50f, elastic: false),
            Is.False);
    }

    /// <summary>已在底部往下拖 → 正常往上翻列表，仍有余量。</summary>
    [Test]
    public void AtBottomSwipingDownStillHasRoom()
    {
        Assert.That(PagePagerMath.HasRoomToward(0f, -50f), Is.True);
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(true, TallContent, Viewport, 0f, -50f, elastic: false),
            Is.True);
    }

    /// <summary>弹性模式下贴边也仍然归 ScrollRect：越界回弹要它来表现，中途撒手会僵住。</summary>
    [Test]
    public void ElasticScrollRectTakesVerticalGestureEvenAtEdges()
    {
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(true, TallContent, Viewport, 1f, -50f, elastic: true),
            Is.True);
        Assert.That(
            PagePagerMath.ShouldScrollTakeVertical(true, TallContent, Viewport, 0f, 50f, elastic: true),
            Is.True);
    }

    /// <summary>没有纵向位移（起手那一帧）时，钳制模式也不该因为「没余量」而拒绝。</summary>
    [Test]
    public void ZeroDragStaysWithScrollRect()
    {
        Assert.That(PagePagerMath.HasRoomToward(0f, 0f), Is.True);
        Assert.That(PagePagerMath.HasRoomToward(1f, 0f), Is.True);
    }

    // ------------------------------------------------------------------ 上溯归属

    /// <summary>
    /// 回归：卡片上的裸 Graphic 不得终止上溯。P2 的 Image 卡片挂在页根 ScrollRect 下，
    /// 旧实现遇到 Image 就判 None，纵向滑动因此彻底静默。
    /// </summary>
    [Test]
    public void BareGraphicInsideScrollRectStillResolvesToScroll()
    {
        var page = new GameObject("P2", typeof(RectTransform), typeof(ScrollRect));
        var content = new GameObject("Content", typeof(RectTransform));
        var card = new GameObject("EquipCard", typeof(RectTransform), typeof(Image));
        try
        {
            page.transform.SetParent(null, false);
            content.transform.SetParent(page.transform, false);
            card.transform.SetParent(content.transform, false);

            ((RectTransform)page.transform).sizeDelta = new Vector2(430f, Viewport);
            ((RectTransform)content.transform).sizeDelta = new Vector2(430f, TallContent);

            var scroll = page.GetComponent<ScrollRect>();
            scroll.content = (RectTransform)content.transform;
            scroll.viewport = (RectTransform)page.transform;
            scroll.vertical = true;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Elastic;

            Assert.That(PagePager.ResolveOwner(card), Is.EqualTo(PagePager.GestureOwner.Scroll),
                "卡片（裸 Graphic）下的纵向手势必须仍归页根的 ScrollRect。");
        }
        finally
        {
            Object.DestroyImmediate(card);
            Object.DestroyImmediate(content);
            Object.DestroyImmediate(page);
        }
    }

    /// <summary>按钮比 ScrollRect 更近时按钮优先：点击不能被滚动吞掉。</summary>
    [Test]
    public void ButtonInsideScrollRectResolvesToControl()
    {
        var page = new GameObject("P2", typeof(RectTransform), typeof(ScrollRect));
        var content = new GameObject("Content", typeof(RectTransform));
        var button = new GameObject("BuyButton", typeof(RectTransform), typeof(Image), typeof(Button));
        try
        {
            content.transform.SetParent(page.transform, false);
            button.transform.SetParent(content.transform, false);

            ((RectTransform)content.transform).sizeDelta = new Vector2(430f, TallContent);
            var scroll = page.GetComponent<ScrollRect>();
            scroll.content = (RectTransform)content.transform;
            scroll.viewport = (RectTransform)page.transform;
            scroll.vertical = true;
            scroll.horizontal = false;

            Assert.That(PagePager.ResolveOwner(button), Is.EqualTo(PagePager.GestureOwner.Control),
                "更近的 Selectable 必须压过更远的 ScrollRect。");
        }
        finally
        {
            Object.DestroyImmediate(button);
            Object.DestroyImmediate(content);
            Object.DestroyImmediate(page);
        }
    }

    /// <summary>内容矮于视口的 ScrollRect 不占有纵向手势，pager 可以照常翻页。</summary>
    [Test]
    public void ScrollRectWithShortContentDoesNotOwnVertical()
    {
        var page = new GameObject("P2", typeof(RectTransform), typeof(ScrollRect));
        var content = new GameObject("Content", typeof(RectTransform));
        try
        {
            content.transform.SetParent(page.transform, false);
            ((RectTransform)page.transform).sizeDelta = new Vector2(430f, Viewport);
            ((RectTransform)content.transform).sizeDelta = new Vector2(430f, ShortContent);

            var scroll = page.GetComponent<ScrollRect>();
            scroll.content = (RectTransform)content.transform;
            scroll.viewport = (RectTransform)page.transform;
            scroll.vertical = true;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            Assert.That(PagePager.ResolveOwner(content), Is.EqualTo(PagePager.GestureOwner.None),
                "不可滚的 ScrollRect 不得吞掉纵向手势。");
        }
        finally
        {
            Object.DestroyImmediate(content);
            Object.DestroyImmediate(page);
        }
    }

    /// <summary>横向专属的 ScrollRect（vertical=false）不归纵向手势。</summary>
    [Test]
    public void HorizontalOnlyScrollRectDoesNotOwnVertical()
    {
        var page = new GameObject("Strip", typeof(RectTransform), typeof(ScrollRect));
        try
        {
            var scroll = page.GetComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;

            Assert.That(PagePager.ResolveOwner(page), Is.EqualTo(PagePager.GestureOwner.None));
        }
        finally
        {
            Object.DestroyImmediate(page);
        }
    }

    // ------------------------------------------------------------------ 横向让路（嵌套 pager）

    /// <summary>内容宽于视口 → 这个横向滚动区值得收下横向手势。</summary>
    [Test]
    public void WideContentTakesHorizontalGesture()
    {
        Assert.That(PagePagerMath.ShouldScrollTakeHorizontal(true, TallContent, Viewport), Is.True);
    }

    /// <summary>内容窄于视口 → 没有东西可滚，横向手势仍归外层翻页。</summary>
    [Test]
    public void NarrowContentDoesNotTakeHorizontalGesture()
    {
        Assert.That(PagePagerMath.ShouldScrollTakeHorizontal(true, ShortContent, Viewport), Is.False);
    }

    /// <summary>命中链上没有横向 ScrollRect → 不归它。</summary>
    [Test]
    public void NoScrollRectNeverTakesHorizontalGesture()
    {
        Assert.That(PagePagerMath.ShouldScrollTakeHorizontal(false, TallContent, Viewport), Is.False);
    }

    /// <summary>
    /// 尺寸未知时横向**保守地不让**（与纵向相反）：横向手势是翻页的唯一入口，
    /// 判错就等于吞掉整次翻页；纵向还有 ScrollRect 自己接得住。
    /// </summary>
    [Test]
    public void UnknownWidthDoesNotTakeHorizontalGesture()
    {
        Assert.That(PagePagerMath.ShouldScrollTakeHorizontal(true, 0f, Viewport), Is.False);
        Assert.That(PagePagerMath.ShouldScrollTakeHorizontal(true, TallContent, 0f), Is.False);
        Assert.That(PagePagerMath.ShouldScrollTakeHorizontal(true, 0f, 0f), Is.False);
    }

    /// <summary>横向 pager 里的卡片：起手点归属必须是 HorizontalScroll，外层才让路。</summary>
    [Test]
    public void CardInsideHorizontalStripResolvesToHorizontalScroll()
    {
        var strip = new GameObject("BtmPanel", typeof(RectTransform), typeof(ScrollRect));
        var content = new GameObject("Content", typeof(RectTransform));
        var card = new GameObject("PresetCard", typeof(RectTransform), typeof(Image));
        try
        {
            content.transform.SetParent(strip.transform, false);
            card.transform.SetParent(content.transform, false);

            ((RectTransform)strip.transform).sizeDelta = new Vector2(Viewport, 50f);
            ((RectTransform)content.transform).sizeDelta = new Vector2(TallContent, 50f);

            var scroll = strip.GetComponent<ScrollRect>();
            scroll.content = (RectTransform)content.transform;
            scroll.viewport = (RectTransform)strip.transform;
            scroll.horizontal = true;
            scroll.vertical = false;

            Assert.That(PagePager.ResolveOwner(card), Is.EqualTo(PagePager.GestureOwner.HorizontalScroll),
                "横向卡片条里的起手点必须归内层横向滚动区。");
            Assert.That(PagePager.DecideGesture(PagePager.GestureAxis.Horizontal, PagePager.GestureOwner.HorizontalScroll),
                Is.EqualTo(PagePager.GestureDecision.Scroll), "横向 pager 必须让路，避免翻页吞掉切预设。");
        }
        finally
        {
            Object.DestroyImmediate(card);
            Object.DestroyImmediate(content);
            Object.DestroyImmediate(strip);
        }
    }

    /// <summary>横向滚动区窄于视口时不接管：仍判成空手，横向照常翻页。</summary>
    [Test]
    public void NarrowHorizontalStripStillFallsThroughToPager()
    {
        var strip = new GameObject("BtmPanel", typeof(RectTransform), typeof(ScrollRect));
        var content = new GameObject("Content", typeof(RectTransform));
        try
        {
            content.transform.SetParent(strip.transform, false);
            ((RectTransform)strip.transform).sizeDelta = new Vector2(Viewport, 50f);
            ((RectTransform)content.transform).sizeDelta = new Vector2(ShortContent, 50f);

            var scroll = strip.GetComponent<ScrollRect>();
            scroll.content = (RectTransform)content.transform;
            scroll.viewport = (RectTransform)strip.transform;
            scroll.horizontal = true;
            scroll.vertical = false;

            Assert.That(PagePager.ResolveOwner(content), Is.EqualTo(PagePager.GestureOwner.None));
        }
        finally
        {
            Object.DestroyImmediate(content);
            Object.DestroyImmediate(strip);
        }
    }
}
