using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 跳字时间轴纯函数：缩放、透明度、颜色、生成点偏置。
/// 参数与 <see cref="FloatingTextView"/> 的序列化默认值保持一致。
/// </summary>
public sealed class FloatingTextCurveTests
{
    private const float Flash = .2f;
    private const float GrowStart = .2f;
    private const float GrowMax = .4f;
    private const float Fade = 1f;
    private const float StartScale = .6f;
    private const float PeakScale = 1.15f;

    private static readonly Vector2 Radius = new Vector2(18f, 14f);
    private static readonly Color Element = new Color(.5f, .25f, .75f, 1f);

    // ------------------------------------------------------------------ 缩放

    [Test]
    public void ScaleStartsAtStartScale()
    {
        Assert.That(FloatingTextCurve.ScaleAt(0f, Flash, GrowStart, GrowMax, StartScale, PeakScale),
            Is.EqualTo(StartScale).Within(1e-4f));
    }

    [Test]
    public void ScaleReachesPeakAtGrowToMax()
    {
        Assert.That(FloatingTextCurve.ScaleAt(GrowMax, Flash, GrowStart, GrowMax, StartScale, PeakScale),
            Is.EqualTo(PeakScale).Within(1e-4f));
    }

    [Test]
    public void ScaleStopsGrowingAfterPeak()
    {
        float atPeak = FloatingTextCurve.ScaleAt(GrowMax, Flash, GrowStart, GrowMax, StartScale, PeakScale);
        float later = FloatingTextCurve.ScaleAt(GrowMax + Fade, Flash, GrowStart, GrowMax, StartScale, PeakScale);
        float muchLater = FloatingTextCurve.ScaleAt(GrowMax + Fade * 10f, Flash, GrowStart, GrowMax, StartScale, PeakScale);

        Assert.That(later, Is.EqualTo(atPeak).Within(1e-4f), "峰值之后不再增长。");
        Assert.That(muchLater, Is.EqualTo(atPeak).Within(1e-4f));
    }

    [Test]
    public void ScaleIsOneAtEndOfFlash()
    {
        float value = FloatingTextCurve.ScaleAt(Flash, Flash, GrowStart, GrowMax, StartScale, PeakScale);
        Assert.That(value, Is.EqualTo(1f).Within(1e-4f), "闪白结束时倍率回到 1。");
    }

    [Test]
    public void ScaleIsMonotonicThroughGrowth()
    {
        float previous = float.NegativeInfinity;
        for (float t = 0f; t <= GrowMax; t += .05f)
        {
            float value = FloatingTextCurve.ScaleAt(t, Flash, GrowStart, GrowMax, StartScale, PeakScale);
            Assert.That(value, Is.GreaterThanOrEqualTo(previous - 1e-5f), "成长段倍率不许回落。");
            previous = value;
        }
    }

    // ------------------------------------------------------------------ 透明度

    [Test]
    public void AlphaIsZeroAtStart()
    {
        Assert.That(FloatingTextCurve.AlphaAt(0f, Flash, GrowMax, Fade), Is.EqualTo(0f));
    }

    [Test]
    public void AlphaIsPositiveRightAfterFlash()
    {
        Assert.That(FloatingTextCurve.AlphaAt(Flash, Flash, GrowMax, Fade), Is.GreaterThan(0f));
        Assert.That(FloatingTextCurve.AlphaAt(Flash + .001f, Flash, GrowMax, Fade), Is.GreaterThan(0f));
    }

    [Test]
    public void AlphaIsFullBeforeFadeStarts()
    {
        Assert.That(FloatingTextCurve.AlphaAt(GrowMax - .001f, Flash, GrowMax, Fade), Is.EqualTo(1f).Within(1e-4f));
        Assert.That(FloatingTextCurve.AlphaAt(GrowMax, Flash, GrowMax, Fade), Is.EqualTo(1f).Within(1e-4f));
    }

    [Test]
    public void AlphaIsZeroAtEnd()
    {
        Assert.That(FloatingTextCurve.AlphaAt(GrowMax + Fade, Flash, GrowMax, Fade), Is.EqualTo(0f).Within(1e-4f));
        Assert.That(FloatingTextCurve.AlphaAt(GrowMax + Fade * 2f, Flash, GrowMax, Fade), Is.EqualTo(0f));
    }

    [Test]
    public void AlphaFadesMonotonically()
    {
        float previous = 2f;
        for (float t = GrowMax; t <= GrowMax + Fade; t += .05f)
        {
            float value = FloatingTextCurve.AlphaAt(t, Flash, GrowMax, Fade);
            Assert.That(value, Is.LessThanOrEqualTo(previous + 1e-5f), "淡出段透明度不许回升。");
            previous = value;
        }
    }

    // ------------------------------------------------------------------ 颜色

    [Test]
    public void ColorIsWhiteDuringFlash()
    {
        Assert.That(FloatingTextCurve.ColorAt(0f, Element, Flash, GrowStart, GrowMax), Is.EqualTo(Color.white));
        Assert.That(FloatingTextCurve.ColorAt(Flash * .5f, Element, Flash, GrowStart, GrowMax),
            Is.EqualTo(Color.white));
    }

    [Test]
    public void ColorReachesElementColorAtGrowEnd()
    {
        var color = FloatingTextCurve.ColorAt(GrowMax, Element, Flash, GrowStart, GrowMax);
        Assert.That(color.r, Is.EqualTo(Element.r).Within(1e-4f));
        Assert.That(color.g, Is.EqualTo(Element.g).Within(1e-4f));
        Assert.That(color.b, Is.EqualTo(Element.b).Within(1e-4f));
        Assert.That(color.a, Is.EqualTo(1f).Within(1e-4f), "纯函数只给不透明色，alpha 由 AlphaAt 单独驱动。");
    }

    // ------------------------------------------------------------------ 生成点偏置

    [Test]
    public void RandomOffsetIsDeterministicPerSeed()
    {
        for (int seed = 0; seed < 100; seed++)
        {
            var first = FloatingTextCurve.RandomOffset(seed, Radius);
            var second = FloatingTextCurve.RandomOffset(seed, Radius);
            Assert.That(second, Is.EqualTo(first), $"seed {seed} 的偏置必须可复现。");
        }
    }

    [Test]
    public void RandomOffsetStaysInsideRadius()
    {
        for (int seed = -100; seed < 100; seed++)
        {
            var offset = FloatingTextCurve.RandomOffset(seed, Radius);
            Assert.That(Mathf.Abs(offset.x), Is.LessThanOrEqualTo(Radius.x + 1e-4f), $"seed {seed} 水平偏置越界。");
            Assert.That(Mathf.Abs(offset.y), Is.LessThanOrEqualTo(Radius.y + 1e-4f), $"seed {seed} 垂直偏置越界。");
        }
    }

    [Test]
    public void RandomOffsetVariesAcrossSeeds()
    {
        var a = FloatingTextCurve.RandomOffset(1, Radius);
        var b = FloatingTextCurve.RandomOffset(2, Radius);
        Assert.That(b, Is.Not.EqualTo(a), "不同 seed 必须给出不同偏置。");
    }
}
