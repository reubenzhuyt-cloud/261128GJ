using System.Collections.Generic;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 跳字纯计算：颜色/字号映射、同帧错开、掉落串解析。
/// 全部不碰 Unity 对象，也不测 Instantiate（EditMode 里跑不了 UI 池）。
/// </summary>
public sealed class FloatingTextMathTests
{
    // ------------------------------------------------------------------ 颜色

    [Test]
    public void CritDamageIsGoldNormalIsWhite()
    {
        Assert.That(FloatingTextMath.DamageColor(true), Is.EqualTo(UiTheme.GoldLight), "暴击必须是金色。");
        Assert.That(FloatingTextMath.DamageColor(false), Is.EqualTo(Color.white), "普通伤害是白色。");
        Assert.That(FloatingTextMath.DamageColor(true), Is.Not.EqualTo(FloatingTextMath.DamageColor(false)));
    }

    [Test]
    public void CritFontIsLarger()
    {
        int normal = FloatingTextMath.DamageFontSize(false);
        int crit = FloatingTextMath.DamageFontSize(true);

        Assert.That(crit, Is.GreaterThan(normal), "暴击字号必须更大。");
        Assert.That(crit - normal, Is.EqualTo(FloatingTextMath.CritFontBonus), "差值等于 CritFontBonus。");
        Assert.That(normal, Is.GreaterThan(0));
    }

    [Test]
    public void DropAndCoinAndHealColorsComeFromTheme()
    {
        Assert.That(FloatingTextMath.DropColor(3), Is.EqualTo(UiTheme.RarityText(3)), "掉落色走稀有度令牌。");
        Assert.That(FloatingTextMath.CoinColor(), Is.EqualTo(UiTheme.GoldLight), "金币用金色。");
        Assert.That(FloatingTextMath.HealColor(), Is.EqualTo(UiTheme.Positive), "回血用正向绿。");
    }

    [Test]
    public void DropFontIsSmallerThanDamage()
    {
        Assert.That(FloatingTextMath.DropFontSize(), Is.LessThan(FloatingTextMath.DamageFontSize(false)),
            "掉落字号必须比伤害小一档，避免盖住伤害。");
    }

    // ------------------------------------------------------------------ 错开

    [Test]
    public void FirstOffsetIsZero()
    {
        Assert.That(FloatingTextMath.OffsetFor(0), Is.EqualTo(Vector2.zero), "第一条跳字不偏移。");
        Assert.That(FloatingTextMath.OffsetFor(-1), Is.EqualTo(Vector2.zero), "负数索引也按 0 处理。");
    }

    [Test]
    public void ConsecutiveOffsetsDoNotOverlap()
    {
        // 同一次掉落的 N 条跳字必须两两分开，否则 `12` 与 `4` 会叠成 `124`。
        for (int i = 0; i < 8; i++)
            for (int j = i + 1; j < 8; j++)
                Assert.That(
                    FloatingTextMath.IsSeparated(FloatingTextMath.OffsetFor(i), FloatingTextMath.OffsetFor(j)),
                    Is.True, $"第 {i} 条与第 {j} 条的偏置重叠了。");
    }

    [Test]
    public void OffsetsAreDeterministic()
    {
        // 随机会让同一只怪每次掉落排版都不一样，也没法测；这里锁死确定性。
        for (int i = 0; i < 20; i++)
        {
            Vector2 first = FloatingTextMath.OffsetFor(i);
            Vector2 second = FloatingTextMath.OffsetFor(i);
            Assert.That(second, Is.EqualTo(first), $"第 {i} 条的偏置必须确定性可复现。");
        }
    }

    [Test]
    public void OffsetsAlternateSides()
    {
        // (0,0) → (+18,+14) → (−18,+14) → (+36,+28) → (−36,+28)
        Assert.That(FloatingTextMath.OffsetFor(1).x, Is.GreaterThan(0f));
        Assert.That(FloatingTextMath.OffsetFor(2).x, Is.LessThan(0f));
        Assert.That(FloatingTextMath.OffsetFor(3).x, Is.GreaterThan(0f));
        Assert.That(FloatingTextMath.OffsetFor(4).x, Is.LessThan(0f));
    }

    [Test]
    public void OffsetsRiseLayerByLayer()
    {
        Assert.That(FloatingTextMath.OffsetFor(1).y, Is.LessThan(FloatingTextMath.OffsetFor(3).y),
            "第 2 层必须比第 1 层高。");
        Assert.That(FloatingTextMath.OffsetFor(1).y, Is.EqualTo(FloatingTextMath.OffsetFor(2).y),
            "同一层的左右两条高度相同。");
        Assert.That(FloatingTextMath.OffsetFor(1).y, Is.GreaterThanOrEqualTo(FloatingTextMath.MinVerticalGap),
            "首层纵向间隔必须达到最小要求。");
    }

    [Test]
    public void FirstOffsetsMeetMinimumGaps()
    {
        Vector2 a = FloatingTextMath.OffsetFor(0);
        Vector2 b = FloatingTextMath.OffsetFor(1);
        Assert.That(Mathf.Abs(a.x - b.x), Is.GreaterThanOrEqualTo(FloatingTextMath.MinHorizontalGap),
            "首条与第二条的水平间隔必须 ≥ 最小值。");
    }

    [Test]
    public void OffsetsAreBoundedForLongCombos()
    {
        // 长连击不能飞出屏幕：偏移绝对值必须始终落在合理范围。
        for (int i = 0; i < 60; i++)
        {
            var offset = FloatingTextMath.OffsetFor(i);
            Assert.That(Mathf.Abs(offset.x), Is.LessThan(400f), $"第 {i} 条水平偏移过大。");
            Assert.That(offset.y, Is.LessThan(300f), $"第 {i} 条纵向偏移过大。");
        }
    }

    [Test]
    public void StackLiftIsMonotonicAndCapped()
    {
        Assert.That(FloatingTextMath.StackLiftFor(0), Is.EqualTo(0f));
        Assert.That(FloatingTextMath.StackLiftFor(2), Is.GreaterThan(FloatingTextMath.StackLiftFor(1)));
        Assert.That(FloatingTextMath.StackLiftFor(100), Is.LessThanOrEqualTo(24f), "抬升必须有上限。");
    }

    // ------------------------------------------------------------------ 掉落串解析

    [Test]
    public void SplitsCoinAndItem()
    {
        var parts = FloatingTextMath.SplitDropParts("coin×12 slime_gel×2");
        Assert.That(parts.Count, Is.EqualTo(2), "两个条目必须拆成两段。");
        Assert.That(parts[0], Is.EqualTo("coin×12"));
        Assert.That(parts[1], Is.EqualTo("slime_gel×2"));
    }

    [Test]
    public void SplitsOnMultipleSeparatorKinds()
    {
        Assert.That(FloatingTextMath.SplitDropParts("coin×5，ore×1").Count, Is.EqualTo(2), "全角逗号也要能拆。");
        Assert.That(FloatingTextMath.SplitDropParts("coin×5、ore×1").Count, Is.EqualTo(2), "顿号也要能拆。");
        Assert.That(FloatingTextMath.SplitDropParts("coin×5 · ore×1").Count, Is.EqualTo(2), "分隔点也要能拆。");
    }

    [Test]
    public void EmptyDetailYieldsNoParts()
    {
        Assert.That(FloatingTextMath.SplitDropParts(null), Is.Empty);
        Assert.That(FloatingTextMath.SplitDropParts(""), Is.Empty);
        Assert.That(FloatingTextMath.SplitDropParts("   "), Is.Empty);
    }

    [Test]
    public void ParsesIdAndCount()
    {
        Assert.That(FloatingTextMath.TryParseDropPart("coin×12", out var id, out var count), Is.True);
        Assert.That(id, Is.EqualTo("coin"));
        Assert.That(count, Is.EqualTo(12));

        Assert.That(FloatingTextMath.TryParseDropPart("ore×1", out id, out count), Is.True);
        Assert.That(id, Is.EqualTo("ore"));
        Assert.That(count, Is.EqualTo(1));
    }

    [Test]
    public void ParsesAsciiXToo()
    {
        Assert.That(FloatingTextMath.TryParseDropPart("g1x3", out var id, out var count), Is.True);
        Assert.That(id, Is.EqualTo("g1"));
        Assert.That(count, Is.EqualTo(3));
    }

    [Test]
    public void MissingCountDefaultsToOne()
    {
        Assert.That(FloatingTextMath.TryParseDropPart("mushroom", out var id, out var count), Is.True);
        Assert.That(id, Is.EqualTo("mushroom"));
        Assert.That(count, Is.EqualTo(1), "没有数量时按 1 处理，不丢条目。");
    }

    [Test]
    public void RejectsEmptyPart()
    {
        Assert.That(FloatingTextMath.TryParseDropPart(null, out _, out _), Is.False);
        Assert.That(FloatingTextMath.TryParseDropPart("  ", out _, out _), Is.False);
    }

    // ------------------------------------------------------------------ 展示文案

    [Test]
    public void FormatsCountOnlyWhenAboveOne()
    {
        Assert.That(FloatingTextMath.FormatDrop("王国币", 12), Is.EqualTo("王国币×12"));
        Assert.That(FloatingTextMath.FormatDrop("王国币", 1), Is.EqualTo("王国币"), "数量 1 省略后缀，减少噪声。");
        Assert.That(FloatingTextMath.FormatDrop(null, 2), Is.EqualTo("?×2"), "名字缺失也要能读。");
    }

    [Test]
    public void IdentifiesCoin()
    {
        Assert.That(FloatingTextMath.IsCoin("coin"), Is.True);
        Assert.That(FloatingTextMath.IsCoin("COIN"), Is.True, "大小写不敏感。");
        Assert.That(FloatingTextMath.IsCoin("mushroom"), Is.False);
        Assert.That(FloatingTextMath.IsCoin(null), Is.False);
    }

    [Test]
    public void RoundTripsWholeDetailString()
    {
        // 端到端：`coin×12 slime_gel×2` → 两条可读文案
        var parts = FloatingTextMath.SplitDropParts("coin×12 slime_gel×2");
        var lines = new List<string>();
        foreach (var part in parts)
        {
            Assert.That(FloatingTextMath.TryParseDropPart(part, out var id, out var count), Is.True);
            lines.Add(FloatingTextMath.FormatDrop(id == "coin" ? "王国币" : "史莱姆凝胶", count));
        }

        Assert.That(lines, Is.EqualTo(new[] { "王国币×12", "史莱姆凝胶×2" }));
    }
}
