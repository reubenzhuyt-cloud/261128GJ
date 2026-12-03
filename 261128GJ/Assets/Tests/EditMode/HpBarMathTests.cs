using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 血条纯计算：颜色分段（50% / 25% 两个断点）、延迟条追及、数字格式。
/// 全部不碰 Unity 对象，便于直接断言边界。
/// </summary>
public sealed class HpBarMathTests
{
    private static readonly Color Green = new(0f, 1f, 0f, 1f);
    private static readonly Color Yellow = new(1f, 1f, 0f, 1f);
    private static readonly Color Red = new(1f, 0f, 0f, 1f);

    private static Color ColorAt(float ratio) => HpBarMath.ColorForRatio(ratio, Green, Yellow, Red);

    // ------------------------------------------------------------------ 颜色分段

    [Test]
    public void AboveHalfIsGreen()
    {
        Assert.That(ColorAt(0.51f), Is.EqualTo(Green), "0.51 必须是绿。");
        Assert.That(ColorAt(1f), Is.EqualTo(Green));
        Assert.That(ColorAt(0.75f), Is.EqualTo(Green));
    }

    [Test]
    public void ExactlyHalfIsYellow()
    {
        Assert.That(ColorAt(0.50f), Is.EqualTo(Yellow), "0.50 必须落到黄（断点归低档）。");
    }

    [Test]
    public void BetweenQuarterAndHalfIsYellow()
    {
        Assert.That(ColorAt(0.49f), Is.EqualTo(Yellow));
        Assert.That(ColorAt(0.30f), Is.EqualTo(Yellow));
    }

    [Test]
    public void ExactlyQuarterIsRed()
    {
        Assert.That(ColorAt(0.25f), Is.EqualTo(Red), "0.25 必须落到红（断点归危险档）。");
    }

    [Test]
    public void BelowQuarterIsRed()
    {
        Assert.That(ColorAt(0.24f), Is.EqualTo(Red));
        Assert.That(ColorAt(0f), Is.EqualTo(Red));
    }

    [Test]
    public void PulseOnlyAtOrBelowQuarter()
    {
        Assert.That(HpBarMath.ShouldPulse(0.25f), Is.True);
        Assert.That(HpBarMath.ShouldPulse(0.24f), Is.True);
        Assert.That(HpBarMath.ShouldPulse(0.26f), Is.False, "回到 25% 以上必须立即停止脉动。");
        Assert.That(HpBarMath.ShouldPulse(1f), Is.False);
    }

    // ------------------------------------------------------------------ 比例

    [Test]
    public void RatioClampsAndHandlesBadMax()
    {
        Assert.That(HpBarMath.Ratio(120, 240), Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(HpBarMath.Ratio(0, 240), Is.EqualTo(0f));
        Assert.That(HpBarMath.Ratio(-5, 240), Is.EqualTo(0f), "负血量钳到 0。");
        Assert.That(HpBarMath.Ratio(240, 240), Is.EqualTo(1f));
        Assert.That(HpBarMath.Ratio(300, 240), Is.EqualTo(1f), "过量治疗钳到 1。");
        Assert.That(HpBarMath.Ratio(10, 0), Is.EqualTo(1f), "max 非法时视为满血。");
    }

    // ------------------------------------------------------------------ 数字

    [Test]
    public void TextShowsAbsoluteValues()
    {
        Assert.That(HpBarMath.Text(240, 240), Is.EqualTo("240/240"), "满血必须显示绝对值。");
        Assert.That(HpBarMath.Text(182, 240), Is.EqualTo("182/240"));
    }

    [Test]
    public void TextClampsOverkillToZero()
    {
        Assert.That(HpBarMath.Text(-30, 240), Is.EqualTo("0/240"), "过量伤害必须钳到 0，不出现负号。");
        Assert.That(HpBarMath.Text(0, 240), Is.EqualTo("0/240"));
    }

    [Test]
    public void TextClampsAboveMax()
    {
        Assert.That(HpBarMath.Text(999, 240), Is.EqualTo("240/240"), "超过上限时不得显示超过 max 的值。");
    }

    // ------------------------------------------------------------------ 延迟条

    [Test]
    public void TrailSnapsUpImmediatelyWhenHealed()
    {
        float hold = 3f;
        float next = HpBarMath.TrailStep(0.2f, 0.8f, 0.016f, ref hold);
        Assert.That(next, Is.EqualTo(0.8f), "回血时 trail 必须立即跟上，不保留延迟。");
        Assert.That(hold, Is.Zero, "回血必须清掉冻结计时。");
    }

    [Test]
    public void TrailHoldsBeforeCatchingUp()
    {
        float hold = 0f;
        float trail = 1f;

        // 第一次掉血：进入冻结。
        trail = HpBarMath.TrailStep(trail, 0.4f, 0.1f, ref hold);
        Assert.That(trail, Is.EqualTo(1f), "冻结期内 trail 不得移动。");

        // 冻结期内继续推进 0.35s（累计 0.45s，仍 < 0.5s）。
        trail = HpBarMath.TrailStep(trail, 0.4f, 0.35f, ref hold);
        Assert.That(trail, Is.EqualTo(1f), "0.5s 之前 trail 不得移动。");
    }

    [Test]
    public void TrailCatchesUpAfterHold()
    {
        float hold = HpBarMath.TrailHoldSeconds;
        float trail = HpBarMath.TrailStep(1f, 0.4f, 0.3f, ref hold);
        Assert.That(trail, Is.LessThan(1f), "冻结结束后必须开始追平。");
        Assert.That(trail, Is.GreaterThan(0.4f), "不能一帧就追到目标。");
    }

    [Test]
    public void TrailConvergesToTarget()
    {
        float hold = HpBarMath.TrailHoldSeconds;
        float trail = 1f;
        for (int i = 0; i < 200; i++) trail = HpBarMath.TrailStep(trail, 0.4f, 0.016f, ref hold);
        Assert.That(trail, Is.EqualTo(0.4f).Within(1e-4f), "足够多帧后必须收敛到目标。");
    }

    [Test]
    public void ConsecutiveHitsDoNotResetTheHold()
    {
        // 第一次掉血 → 冻结开始。
        float hold = 0f;
        float trail = HpBarMath.TrailStep(1f, 0.7f, 0.1f, ref hold);
        Assert.That(trail, Is.EqualTo(1f));

        // 第二次掉血：trail 仍是 1，不应被重置回「刚受伤」的浅色起点。
        float before = trail;
        trail = HpBarMath.TrailStep(trail, 0.3f, 0.1f, ref hold);
        Assert.That(trail, Is.EqualTo(before), "连续受击必须累积成一块更大的浅色区，而不是重置。");
        Assert.That(hold, Is.EqualTo(0.2f).Within(1e-4f),
            "冻结计时必须继续累加（0.1 + 0.1），不被第二次受击重置。");
    }

    [Test]
    public void ConsecutiveHitsKeepOneContinuousHoldWindow()
    {
        // 三次快攻都发生在 0.5s 冻结窗口内：trail 全程不动，hold 单调累加。
        float hold = 0f;
        float trail = 1f;
        for (int i = 0; i < 3; i++)
        {
            float next = HpBarMath.TrailStep(trail, 0.9f - i * 0.2f, 0.15f, ref hold);
            Assert.That(next, Is.EqualTo(1f), $"第 {i + 1} 次受击不得提前移动 trail。");
        }

        Assert.That(hold, Is.EqualTo(0.45f).Within(1e-4f), "三次 0.15s 必须累加成一个 0.45s 的冻结窗口。");
    }

    [Test]
    public void TrailHidesWhenFull()
    {
        Assert.That(HpBarMath.ShouldShowTrail(1f, 1f), Is.False, "满血时 trail 与 fill 重合，必须隐藏。");
        Assert.That(HpBarMath.ShouldShowTrail(1f, 0.7f), Is.True, "刚掉血时必须显示。");
        Assert.That(HpBarMath.ShouldShowTrail(0.7f, 0.7f), Is.False, "幽灵值追平后 Width 判据不再成立。");
    }

    // ------------------------------------------------------------------ trail 可见性（抑制 96% 缺口消失）

    [Test]
    public void TrailVisibleAtNinetySixPercent()
    {
        Assert.That(HpBarMath.TrailVisibleFor(0.96f), Is.True,
            "96% 这种稳定掉血状态，浅色残影必须可见；否则缺口只剩暗底，看不出丢了血。");
    }

    [Test]
    public void TrailHiddenOnlyAtFullHealth()
    {
        Assert.That(HpBarMath.TrailVisibleFor(1f), Is.False, "满血必须隐藏（避免与 fill 重合出杂边）。");
        Assert.That(HpBarMath.TrailVisibleFor(0.995f), Is.False, "缺口 < 1% 视为满血。");
        Assert.That(HpBarMath.TrailVisibleFor(0.98f), Is.True, "缺口 2% 就应显示。");
        Assert.That(HpBarMath.TrailVisibleFor(0.5f), Is.True);
        Assert.That(HpBarMath.TrailVisibleFor(0.01f), Is.True);
    }

    [Test]
    public void TrailVisibleIgnoresGhostValue()
    {
        // 幽灵值已追平（gap=0）时仍然必须可见 —— 可见性只看真实血量是否满，不看残留值。
        const float ratio = 0.96f;
        float ghost = ratio; // 已经追平
        Assert.That(HpBarMath.ShouldShowTrail(ghost, ratio), Is.False, "旧判据在追平后会隐藏（这就是 bug）。");
        Assert.That(HpBarMath.TrailVisibleFor(ratio), Is.True, "新判据保证 96% 持续可见。");
    }

    // ------------------------------------------------------------------ 单目标语义

    [Test]
    public void SingleTargetOnlyTheTargetSlotDrops()
    {
        // Octopath 式单目标：一次攻击只影响一只。这里断言「比例换算」不会把伤害摊给多只。
        // 事件层本身由 CombatEventStreamTests 保证一次攻击只有一个 HeroAttacked。
        const int max = 240;
        Assert.That(HpBarMath.Ratio(182, max), Is.EqualTo(182f / 240f).Within(1e-5f));
        Assert.That(HpBarMath.Ratio(max, max), Is.EqualTo(1f), "非目标槽位保持满格。");
    }

    [Test]
    public void MonsterBarHidesNumbers()
    {
        // 怪物条不显示数字（Octopath 式只留 Background + Fill + Trail），Text 由视图强制隐藏。
        // 这里锁定「格式化能力仍存在但不用于怪物」这一契约的一侧：文本只为玩家面板服务。
        Assert.That(HpBarMath.Text(0, 240), Is.EqualTo("0/240"));
    }

    [Test]
    public void TrailNeverDropsBelowTarget()
    {
        float hold = HpBarMath.TrailHoldSeconds;
        float trail = 0.9f;
        // 目标高于 trail：应立即提升，不会「反向掉落」。
        float next = HpBarMath.TrailStep(trail, 0.95f, 0.016f, ref hold);
        Assert.That(next, Is.EqualTo(0.95f));
    }
}
