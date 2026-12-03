using ExpeditionAnew.UI.Audio;
using NUnit.Framework;

/// <summary>
/// 音频纯计算：线性音量转 dB、音效节流、交叉淡入进度。
/// 全部是纯函数断言，不碰 AudioSource / AudioMixer，也不需要音频设备。
/// </summary>
public sealed class AudioMathTests
{
    // ------------------------------------------------------------------ LinearToDecibel

    [Test]
    public void ZeroLinearIsMinusEighty()
    {
        Assert.That(AudioMath.LinearToDecibel(0f), Is.EqualTo(-80f).Within(1e-4f), "线性 0 必须映射到 -80 dB。");
    }

    [Test]
    public void FullLinearIsZeroDecibel()
    {
        Assert.That(AudioMath.LinearToDecibel(1f), Is.EqualTo(0f).Within(1e-4f), "线性 1 必须映射到 0 dB。");
    }

    [Test]
    public void HalfLinearIsAboutMinusSixDecibel()
    {
        Assert.That(AudioMath.LinearToDecibel(0.5f), Is.EqualTo(-6.0206f).Within(0.1f),
            "0.5 是 20*log10(0.5) ≈ -6.02 dB。");
    }

    [Test]
    public void LinearToDecibelClampsOutOfRange()
    {
        Assert.That(AudioMath.LinearToDecibel(-1f), Is.EqualTo(-80f), "负线性值钳到静音。");
        Assert.That(AudioMath.LinearToDecibel(2f), Is.EqualTo(0f), "超过 1 的线性值钳到 0 dB。");
        Assert.That(AudioMath.LinearToDecibel(0.0000001f), Is.EqualTo(-80f),
            "极小的线性值不得冒出大于 -80 以外的负无限。");
    }

    [Test]
    public void LinearToDecibelIsMonotonic()
    {
        float previous = float.NegativeInfinity;
        for (int i = 0; i <= 20; i++)
        {
            float db = AudioMath.LinearToDecibel(i / 20f);
            Assert.That(db, Is.GreaterThanOrEqualTo(previous), $"{i / 20f} 的 dB 必须单调不减。");
            Assert.That(db, Is.GreaterThanOrEqualTo(AudioMath.MinDecibel), "dB 不得低于 -80。");
            previous = db;
        }
    }

    // ------------------------------------------------------------------ SfxGate

    [Test]
    public void SfxGateBlocksWhenDisabled()
    {
        Assert.That(AudioMath.SfxGate(false, float.NegativeInfinity, 100f, 0.06f), Is.False,
            "音效关闭时一律不播。");
        Assert.That(AudioMath.SfxGate(false, 99f, 100f, 0f), Is.False,
            "即使间隔为 0，关闭状态下也不播。");
    }

    [Test]
    public void SfxGateBlocksWithinMinimumInterval()
    {
        Assert.That(AudioMath.SfxGate(true, 10f, 10.03f, 0.06f), Is.False, "间隔不足 0.06s 必须拦掉。");
    }

    [Test]
    public void SfxGateAllowsAfterMinimumInterval()
    {
        Assert.That(AudioMath.SfxGate(true, 10f, 10.06f, 0.06f), Is.True, "刚好到达间隔边界应放行。");
        Assert.That(AudioMath.SfxGate(true, 10f, 12f, 0.06f), Is.True);
    }

    [Test]
    public void SfxGateNeverPlayedIsAllowed()
    {
        Assert.That(AudioMath.SfxGate(true, float.NegativeInfinity, 0f, 0.06f), Is.True,
            "从未播放过时必须允许第一次播放。");
    }

    [Test]
    public void SfxGateNonPositiveIntervalDisablesThrottle()
    {
        Assert.That(AudioMath.SfxGate(true, 10f, 10f, 0f), Is.True, "0 间隔表示不节流。");
        Assert.That(AudioMath.SfxGate(true, 10f, 10f, -1f), Is.True, "负间隔也视为不节流。");
    }

    // ------------------------------------------------------------------ FadeAlpha

    [Test]
    public void FadeAlphaCoversEndpoints()
    {
        Assert.That(AudioMath.FadeAlpha(0f, 1f), Is.EqualTo(0f), "起点必须是 0。");
        Assert.That(AudioMath.FadeAlpha(1f, 1f), Is.EqualTo(1f), "终点必须是 1。");
        Assert.That(AudioMath.FadeAlpha(0.5f, 1f), Is.EqualTo(0.5f).Within(1e-5f));
    }

    [Test]
    public void FadeAlphaClampsBeyondDuration()
    {
        Assert.That(AudioMath.FadeAlpha(5f, 1f), Is.EqualTo(1f), "超过时长钳到 1。");
        Assert.That(AudioMath.FadeAlpha(-1f, 1f), Is.EqualTo(0f), "负时间钳到 0。");
    }

    [Test]
    public void FadeAlphaZeroDurationIsImmediate()
    {
        Assert.That(AudioMath.FadeAlpha(0f, 0f), Is.EqualTo(1f), "零时长视为立刻完成。");
        Assert.That(AudioMath.FadeAlpha(0f, -1f), Is.EqualTo(1f), "负时长同样视为立刻完成。");
    }
}
