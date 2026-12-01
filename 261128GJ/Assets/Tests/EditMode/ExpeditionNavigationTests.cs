using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// PagePager 的轴仲裁与翻页边界。只调用公开方法，不依赖场景：
/// 未接线 track 时 GoTo 只改状态、不触碰布局，因此可以在 EditMode 下安全运行。
/// </summary>
public sealed class ExpeditionNavigationTests
{
    // IsHorizontalGesture: |x|/scale > MinDrag(12) 且 |x|/scale > |y|/scale * AxisRatio(1.4)
    [TestCase(13f, 0f, true)]
    [TestCase(-52f, 0f, true)]
    [TestCase(12f, 0f, false)]   // 恰好 12px，未超过阈值
    [TestCase(-12f, 0f, false)]
    [TestCase(100f, 85f, false)] // 近乎对角：100 不大于 85 * 1.4
    [TestCase(40f, 110f, false)] // 竖向为主
    [TestCase(20f, 14f, true)]   // 20 / 14 = 1.43，刚过 1.4
    [TestCase(20f, 15f, false)]  // 20 / 15 = 1.33，不足 1.4
    [TestCase(17f, 12f, true)]   // 17 / 12 = 1.417，压线通过
    [TestCase(18f, 13f, false)]  // 18 / 13 = 1.385，压线失败
    [TestCase(0f, 0f, false)]
    [TestCase(0f, 200f, false)]
    public void IsHorizontalGestureArbitratesAxisAtThresholds(float x, float y, bool expected)
    {
        var root = new GameObject("Pager", typeof(RectTransform));
        try
        {
            var pager = root.AddComponent<PagePager>();
            Assert.That(pager.IsHorizontalGesture(new Vector2(x, y)), Is.EqualTo(expected));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [TestCase(-4, 0, false)]
    [TestCase(0, 0, false)]
    [TestCase(1, 1, true)]
    [TestCase(2, 2, true)]
    [TestCase(3, 2, true)]
    [TestCase(99, 2, true)]
    [TestCase(-99, 0, false)]
    public void GoToClampsToThreePages(int request, int expected, bool moved)
    {
        var root = new GameObject("Pager", typeof(RectTransform));
        try
        {
            var pager = root.AddComponent<PagePager>();
            Assert.That(pager.CurrentPage, Is.Zero, "初始页必须是第一页。");

            int changes = 0;
            pager.PageChanged += _ => changes++;

            pager.GoTo(request, false);

            Assert.That(pager.CurrentPage, Is.EqualTo(expected), "越界请求必须被钳制到 0..2。");
            Assert.That(changes, Is.EqualTo(moved ? 1 : 0), "只有真正换页才触发 PageChanged。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ConsecutiveGoToRequestsReportEachChangeOnce()
    {
        var root = new GameObject("Pager", typeof(RectTransform));
        try
        {
            var pager = root.AddComponent<PagePager>();
            var visited = new System.Collections.Generic.List<int>();
            pager.PageChanged += index => visited.Add(index);

            pager.GoTo(1, false);
            pager.GoTo(1, false);
            pager.GoTo(2, false);
            pager.GoTo(0, false);
            pager.GoTo(-3, false);

            Assert.That(pager.CurrentPage, Is.Zero);
            Assert.That(visited, Is.EqualTo(new[] { 1, 2, 0 }), "重复请求同一页不应重复派发。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
