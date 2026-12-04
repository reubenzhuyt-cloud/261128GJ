using System;
using System.Collections.Generic;
using ExpeditionAnew.UI;
using NUnit.Framework;

/// <summary>
/// <see cref="MonsterPoolMath"/> 的契约：同种子可复现、不重复、边界安全。
///
/// 纯函数，不依赖场景、时间或 <c>UnityEngine.Random</c>，所以这些断言完全确定。
/// </summary>
public sealed class MonsterPoolMathTests
{
    [Test]
    public void PickReturnsExactlySlotsIndicesWhenPoolIsLargeEnough()
    {
        int[] picked = MonsterPoolMath.Pick(5, 3, seed: 12345);

        Assert.That(picked.Length, Is.EqualTo(3), "5 选 3 必须正好 3 个。");
    }

    [Test]
    public void PickNeverRepeatsAnIndex()
    {
        for (int seed = 0; seed < 500; seed++)
        {
            int[] picked = MonsterPoolMath.Pick(5, 3, seed);
            var unique = new HashSet<int>(picked);
            Assert.That(unique.Count, Is.EqualTo(picked.Length),
                $"seed={seed} 抽出了重复下标：{string.Join(",", picked)}。");
        }
    }

    [Test]
    public void PickStaysInRange()
    {
        for (int seed = 0; seed < 500; seed++)
        {
            foreach (int index in MonsterPoolMath.Pick(5, 3, seed))
            {
                Assert.That(index, Is.InRange(0, 4), $"seed={seed} 抽出了越界下标 {index}。");
            }
        }
    }

    [Test]
    public void SameSeedProducesSamePicks()
    {
        int[] first = MonsterPoolMath.Pick(5, 3, seed: 987654);
        int[] second = MonsterPoolMath.Pick(5, 3, seed: 987654);

        Assert.That(second, Is.EqualTo(first), "同种子必须可复现，否则存档无法还原「这局遇到哪三种怪」。");
    }

    [Test]
    public void DifferentSeedsEventuallyDiffer()
    {
        // 只断言「不是恒定输出」，不假设具体分布：种子空间大，3 次里至少应有一次不同。
        int[] a = MonsterPoolMath.Pick(5, 3, seed: 1);
        int[] b = MonsterPoolMath.Pick(5, 3, seed: 2);
        int[] c = MonsterPoolMath.Pick(5, 3, seed: 3);

        bool differs = !a.AsSpan().SequenceEqual(b) || !b.AsSpan().SequenceEqual(c);
        Assert.That(differs, Is.True, "不同种子必须能抽出不同组合，否则池子退化成固定阵容。");
    }

    [Test]
    public void PickIsNotAlwaysIdentity()
    {
        // 防止实现退化成「直接返回 0,1,2」：500 个种子里必须出现非恒等排列。
        bool sawShuffle = false;
        for (int seed = 0; seed < 500 && !sawShuffle; seed++)
        {
            int[] picked = MonsterPoolMath.Pick(5, 3, seed);
            if (picked[0] != 0 || picked[1] != 1 || picked[2] != 2) sawShuffle = true;
        }

        Assert.That(sawShuffle, Is.True, "抽取必须真的随机，不能退化成 0,1,2。");
    }

    [Test]
    public void PoolSmallerThanSlotsYieldsPoolSize()
    {
        int[] picked = MonsterPoolMath.Pick(2, 3, seed: 42);

        Assert.That(picked.Length, Is.EqualTo(2), "池子只有 2 种时最多给 2 个，不重复。");
        Assert.That(new HashSet<int>(picked).Count, Is.EqualTo(2));
    }

    [TestCase(0, 3)]
    [TestCase(-1, 3)]
    [TestCase(5, 0)]
    [TestCase(5, -2)]
    [TestCase(0, 0)]
    public void InvalidArgumentsReturnEmpty(int typeCount, int slots)
    {
        Assert.That(MonsterPoolMath.Pick(typeCount, slots, seed: 7), Is.Empty,
            "非法参数必须返回空数组而不是抛异常或产生越界下标。");
    }

    [Test]
    public void ZeroSeedStillProducesValidPicks()
    {
        // seed=0 会让朴素 xorshift 恒为 0，实现必须先把种子混成非零。
        int[] picked = MonsterPoolMath.Pick(5, 3, seed: 0);

        Assert.That(picked.Length, Is.EqualTo(3));
        Assert.That(new HashSet<int>(picked).Count, Is.EqualTo(3), "seed=0 也不得退化成全 0。");
    }
}
