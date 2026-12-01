using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

public sealed class ExpeditionNavigationTests
{
    [TestCase(-120, 10, 1, 1)]
    [TestCase(120, 10, 1, -1)]
    [TestCase(100, 85, 1, 0)]
    [TestCase(40, 110, 1, 0)]
    [TestCase(-52, 0, 1, 0)]
    [TestCase(-120, 10, 2, 0)]
    public void SwipeDirectionUsesCanvasDistance(float x, float y, float scale, int expected)
    {
        Assert.That(PageNavigator.SwipePageOffset(new Vector2(x, y), scale), Is.EqualTo(expected));
    }

    [TestCase(1, 2, true)]
    [TestCase(0, 9, true)]
    [TestCase(2, -9, true)]
    [TestCase(0, 0, false)]
    [TestCase(2, 2, false)]
    public void PageSelectionStaysWithinBounds(int start, int request, bool changes)
    {
        var root = new GameObject("Navigation");
        try
        {
            var navigator = root.AddComponent<PageNavigator>();
            Assert.That(navigator.CurrentPage, Is.Zero);
            navigator.SelectPage(start);
            Assert.That(navigator.SelectPage(request), Is.EqualTo(changes));
            Assert.That(navigator.CurrentPage, Is.EqualTo(Mathf.Clamp(request, 0, 2)));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [TestCase(1080, 1920, 24, 90, 40)]
    [TestCase(1080, 2340, 0, 116, 58)]
    [TestCase(768, 1024, 0, 32, 25)]
    public void PortraitPanelFitsWithinSafeArea(int width, int height, int insetX, int top, int bottom)
    {
        var safe = new Rect(insetX, bottom, width - 2 * insetX, height - top - bottom);
        var anchors = PortraitSafeArea.CalculateAnchors(safe, new Vector2(width, height));
        Assert.That(anchors.xMin * width, Is.GreaterThanOrEqualTo(safe.xMin - 0.01f));
        Assert.That(anchors.xMax * width, Is.LessThanOrEqualTo(safe.xMax + 0.01f));
        Assert.That(anchors.yMin, Is.EqualTo(safe.yMin / height).Within(0.0001f));
        Assert.That(anchors.yMax, Is.EqualTo(safe.yMax / height).Within(0.0001f));
        Assert.That(anchors.width * width, Is.LessThanOrEqualTo(safe.height * 0.70f + 0.01f));
    }
}
