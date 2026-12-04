using ExpeditionAnew.Core;
using NUnit.Framework;

/// <summary>
/// 单一导出比例（1280×2772）的等比 contain 取景：满屏、左右留黑、上下留黑、非法输入兜底。
/// 纯数学，不依赖 Unity 运行时。
/// </summary>
public sealed class ScreenFitMathTests
{
    private const float TargetWidth = 1280f;
    private const float TargetHeight = 2772f;
    private const double TargetAspect = 1280.0 / 2772.0;
    private const float Tol = 1e-3f;

    // ------------------------------------------------------------------ 满屏

    [Test]
    public void ExactTargetFillsWholeScreen()
    {
        NormalizedRect rect = ScreenFitMath.ComputeContainRect(1280f, 2772f, TargetWidth, TargetHeight);

        Assert.That(rect.XMin, Is.EqualTo(0f).Within(Tol));
        Assert.That(rect.YMin, Is.EqualTo(0f).Within(Tol));
        Assert.That(rect.XMax, Is.EqualTo(1f).Within(Tol));
        Assert.That(rect.YMax, Is.EqualTo(1f).Within(Tol));
        Assert.That(rect.Width, Is.EqualTo(1f).Within(Tol));
        Assert.That(rect.Height, Is.EqualTo(1f).Within(Tol));
    }

    // ------------------------------------------------------------------ 左右留黑（pillarbox）

    [Test]
    public void WideScreenPillarboxesLeftAndRight()
    {
        // 1080×1920 比目标更宽 → 占满高度，左右留黑。
        NormalizedRect rect = ScreenFitMath.ComputeContainRect(1080f, 1920f, TargetWidth, TargetHeight);

        Assert.That(rect.YMin, Is.EqualTo(0f).Within(Tol));
        Assert.That(rect.YMax, Is.EqualTo(1f).Within(Tol));
        Assert.That(rect.XMin, Is.EqualTo(0.08955f).Within(Tol));
        Assert.That(rect.XMax, Is.EqualTo(0.91045f).Within(Tol));
        Assert.That(rect.Width, Is.EqualTo(0.82091f).Within(Tol));
        Assert.That(rect.Height, Is.EqualTo(1f).Within(Tol));
    }

    // ------------------------------------------------------------------ 上下留黑（letterbox）

    [Test]
    public void TallScreenLetterboxesTopAndBottom()
    {
        // 1080×2400 比目标更窄 → 占满宽度，上下留黑。
        NormalizedRect rect = ScreenFitMath.ComputeContainRect(1080f, 2400f, TargetWidth, TargetHeight);

        Assert.That(rect.XMin, Is.EqualTo(0f).Within(Tol));
        Assert.That(rect.XMax, Is.EqualTo(1f).Within(Tol));
        Assert.That(rect.Height, Is.EqualTo(0.97451f).Within(Tol));
        Assert.That(rect.YMin, Is.EqualTo(0.01274f).Within(Tol));
        Assert.That(rect.YMax, Is.EqualTo(0.98726f).Within(Tol));
        Assert.That(rect.Width, Is.EqualTo(1f).Within(Tol));
    }

    // ------------------------------------------------------------------ 极端比例仍等比居中

    [Test]
    public void VeryTallScreenStaysCenteredAndKeepsTargetAspect()
    {
        NormalizedRect rect = ScreenFitMath.ComputeContainRect(720f, 1600f, TargetWidth, TargetHeight);

        Assert.That(rect.XMin, Is.EqualTo(0f).Within(Tol));
        Assert.That(rect.XMax, Is.EqualTo(1f).Within(Tol));
        Assert.That(rect.YMin + rect.Height, Is.EqualTo(1f - rect.YMin).Within(Tol),
            "上下留黑必须对称，视口居中。");
        AssertAspectMatchesTarget(rect, 720f, 1600f);
    }

    [Test]
    public void VeryWideScreenStaysCenteredAndKeepsTargetAspect()
    {
        NormalizedRect rect = ScreenFitMath.ComputeContainRect(1600f, 720f, TargetWidth, TargetHeight);

        Assert.That(rect.YMin, Is.EqualTo(0f).Within(Tol));
        Assert.That(rect.YMax, Is.EqualTo(1f).Within(Tol));
        Assert.That(rect.XMin, Is.EqualTo(1f - rect.XMax).Within(Tol),
            "左右留黑必须对称，视口居中。");
        AssertAspectMatchesTarget(rect, 1600f, 720f);
    }

    // ------------------------------------------------------------------ 非法输入

    [Test]
    public void ZeroScreenFallsBackToFullScreen()
    {
        NormalizedRect rect = ScreenFitMath.ComputeContainRect(0f, 0f, TargetWidth, TargetHeight);
        AssertFull(rect);
    }

    [Test]
    public void NegativeInputFallsBackToFullScreen()
    {
        AssertFull(ScreenFitMath.ComputeContainRect(-1f, 100f, TargetWidth, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(100f, -1f, TargetWidth, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(100f, 100f, -1f, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(100f, 100f, TargetWidth, -1f));
    }

    [Test]
    public void ZeroTargetFallsBackToFullScreen()
    {
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, 1920f, 0f, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, 1920f, TargetWidth, 0f));
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, 1920f, 0f, 0f));
    }

    [Test]
    public void NonFiniteInputFallsBackToFullScreen()
    {
        AssertFull(ScreenFitMath.ComputeContainRect(float.NaN, 1920f, TargetWidth, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, float.NaN, TargetWidth, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(float.PositiveInfinity, 1920f, TargetWidth, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, float.PositiveInfinity, TargetWidth, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, 1920f, float.NaN, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, 1920f, TargetWidth, float.NaN));
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, 1920f, float.PositiveInfinity, TargetHeight));
        AssertFull(ScreenFitMath.ComputeContainRect(1080f, 1920f, TargetWidth, float.PositiveInfinity));
        AssertFull(ScreenFitMath.ComputeContainRect(float.NaN, float.PositiveInfinity, float.NegativeInfinity, TargetHeight));
    }

    // ------------------------------------------------------------------ 辅助

    private static void AssertAspectMatchesTarget(NormalizedRect rect, float screenWidth, float screenHeight)
    {
        Assert.That(rect.Width, Is.GreaterThan(0f));
        Assert.That(rect.Height, Is.GreaterThan(0f));

        double pixelAspect = rect.Width * screenWidth / (rect.Height * screenHeight);
        Assert.That(pixelAspect, Is.EqualTo(TargetAspect).Within(1e-3),
            "返回视口的实际宽高比必须等于目标比例。");
    }

    private static void AssertFull(NormalizedRect rect)
    {
        Assert.That(rect.XMin, Is.EqualTo(0f).Within(Tol));
        Assert.That(rect.YMin, Is.EqualTo(0f).Within(Tol));
        Assert.That(rect.XMax, Is.EqualTo(1f).Within(Tol));
        Assert.That(rect.YMax, Is.EqualTo(1f).Within(Tol));
    }
}
