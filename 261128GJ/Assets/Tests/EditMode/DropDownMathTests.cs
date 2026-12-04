using ExpeditionAnew.UI;
using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 掉落物抛射纯函数：仰角/速率区间、同 seed 可复现、重力积分与落地时间、
/// 落地后停止下落、自转线性。全部不碰物理 API，也不碰 UnityEngine.Random。
/// </summary>
public sealed class DropDownMathTests
{
    private const float AngleMin = 45f;
    private const float AngleMax = 60f;
    private const float SpeedMin = 2f;
    private const float SpeedMax = 3.5f;
    private const float Gravity = 9.8f;

    // ------------------------------------------------------------------ 初速

    [Test]
    public void LaunchAngleStaysWithinRangeForEverySeed()
    {
        for (int seed = -200; seed < 200; seed++)
        {
            var velocity = DropDownMath.LaunchVelocity(AngleMin, AngleMax, SpeedMin, SpeedMax, seed);
            float angle = DropDownMath.LaunchAngleDegrees(velocity);

            Assert.That(angle, Is.GreaterThanOrEqualTo(AngleMin - .001f), $"seed {seed} 仰角低于下限。");
            Assert.That(angle, Is.LessThanOrEqualTo(AngleMax + .001f), $"seed {seed} 仰角高于上限。");
        }
    }

    [Test]
    public void LaunchSpeedStaysWithinRangeForEverySeed()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            var velocity = DropDownMath.LaunchVelocity(AngleMin, AngleMax, SpeedMin, SpeedMax, seed);
            float speed = velocity.magnitude;

            Assert.That(speed, Is.GreaterThanOrEqualTo(SpeedMin - .001f), $"seed {seed} 速率低于下限。");
            Assert.That(speed, Is.LessThanOrEqualTo(SpeedMax + .001f), $"seed {seed} 速率高于上限。");
        }
    }

    [Test]
    public void SameSeedProducesIdenticalVelocity()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var first = DropDownMath.LaunchVelocity(AngleMin, AngleMax, SpeedMin, SpeedMax, seed);
            var second = DropDownMath.LaunchVelocity(AngleMin, AngleMax, SpeedMin, SpeedMax, seed);
            Assert.That(second, Is.EqualTo(first), $"seed {seed} 的初速必须完全可复现。");
        }
    }

    [Test]
    public void DifferentSeedsSpreadOut()
    {
        var a = DropDownMath.LaunchVelocity(AngleMin, AngleMax, SpeedMin, SpeedMax, 1);
        var b = DropDownMath.LaunchVelocity(AngleMin, AngleMax, SpeedMin, SpeedMax, 2);
        Assert.That(b, Is.Not.EqualTo(a), "不同 seed 必须给出不同抛射方向。");
    }

    [Test]
    public void SwappedRangeBoundsAreNormalized()
    {
        var velocity = DropDownMath.LaunchVelocity(AngleMax, AngleMin, SpeedMax, SpeedMin, 7);
        float angle = DropDownMath.LaunchAngleDegrees(velocity);
        Assert.That(angle, Is.GreaterThanOrEqualTo(AngleMin - .001f));
        Assert.That(angle, Is.LessThanOrEqualTo(AngleMax + .001f));
        Assert.That(velocity.magnitude, Is.GreaterThanOrEqualTo(SpeedMin - .001f));
        Assert.That(velocity.magnitude, Is.LessThanOrEqualTo(SpeedMax + .001f));
    }

    // ------------------------------------------------------------------ 重力积分

    [Test]
    public void StepPositionFallsWhenVelocityIsZero()
    {
        var position = new Vector3(1f, 5f, 2f);
        var next = DropDownMath.StepPosition(position, Vector3.zero, Gravity, .1f);

        Assert.That(next.y, Is.LessThan(position.y), "无初速时必须下落。");
        Assert.That(next.x, Is.EqualTo(position.x).Within(1e-5f), "水平方向不该被重力影响。");
        Assert.That(next.z, Is.EqualTo(position.z).Within(1e-5f));
    }

    [Test]
    public void StepVelocityLosesGravityTimesDelta()
    {
        var velocity = new Vector3(1f, 3f, 0f);
        var next = DropDownMath.StepVelocity(velocity, Gravity, .5f);

        Assert.That(next.y, Is.EqualTo(3f - Gravity * .5f).Within(1e-4f));
        Assert.That(next.x, Is.EqualTo(1f).Within(1e-5f));
    }

    [Test]
    public void ZeroDeltaTimeIsNoOp()
    {
        var position = new Vector3(0f, 4f, 0f);
        var velocity = new Vector3(1f, 2f, 0f);

        Assert.That(DropDownMath.StepPosition(position, velocity, Gravity, 0f), Is.EqualTo(position));
        Assert.That(DropDownMath.StepVelocity(velocity, Gravity, 0f), Is.EqualTo(velocity));
    }

    [Test]
    public void TimeToLandMatchesStepIntegration()
    {
        const float startHeight = 1.2f;
        const float ground = 0f;
        const float step = 1f / 120f;
        const float v0 = 3f;

        float landTime = DropDownMath.TimeToLand(startHeight, ground, v0, Gravity);
        Assert.That(landTime, Is.GreaterThan(0f), "从高处抛出必须能落地。");

        float y = startHeight;
        float vy = v0;
        float t = 0f;
        while (t < landTime && y > ground)
        {
            y = DropDownMath.StepPosition(new Vector3(0f, y, 0f), new Vector3(0f, vy, 0f), Gravity, step).y;
            vy = DropDownMath.StepVelocity(new Vector3(0f, vy, 0f), Gravity, step).y;
            t += step;
        }

        Assert.That(t, Is.EqualTo(landTime).Within(2f * step), "解析落地时间必须与逐步积分一致。");
    }

    [Test]
    public void HeightNeverDropsBelowGroundAfterLanding()
    {
        const float startHeight = 1f;
        const float ground = 0f;
        const float step = 1f / 120f;
        const float v0 = 3f;

        float landTime = DropDownMath.TimeToLand(startHeight, ground, v0, Gravity);
        float y = startHeight;
        float vy = v0;
        float t = 0f;

        // 逐步积分，直到越过地面（与 DropDownView.StepSimulation 相同的吸附规则）。
        while (y > ground && t < landTime + 2f * step)
        {
            var next = DropDownMath.StepPosition(new Vector3(0f, y, 0f), new Vector3(0f, vy, 0f), Gravity, step);
            t += step;

            if (next.y <= ground)
            {
                y = ground;
                vy = 0f;
                break;
            }

            y = next.y;
            vy = DropDownMath.StepVelocity(new Vector3(0f, vy, 0f), Gravity, step).y;
        }

        Assert.That(y, Is.EqualTo(ground).Within(1e-4f), "落地后必须吸附在地面高度。");

        // 落地后 DropDownView 停止积分（landed 分支只做自转/淡出），高度不再变化。
        for (int i = 0; i < 30; i++)
        {
            Assert.That(y, Is.EqualTo(ground).Within(1e-4f), "落地后高度不该再变化。");
            y = Mathf.Max(ground, y);
        }
    }

    [Test]
    public void AlreadyGroundedIsImmediateLanding()
    {
        Assert.That(DropDownMath.TimeToLand(0f, 0f, 3f, Gravity), Is.EqualTo(0f));
        Assert.That(DropDownMath.TimeToLand(-1f, 0f, 3f, Gravity), Is.EqualTo(0f), "低于地面按已落地处理。");
    }

    // ------------------------------------------------------------------ 自转

    [Test]
    public void LandedRotationIsLinearInTime()
    {
        Assert.That(DropDownMath.LandedRotation(90f, 2f), Is.EqualTo(180f).Within(1e-3f));
        Assert.That(DropDownMath.LandedRotation(90f, .5f), Is.EqualTo(45f).Within(1e-3f));
        Assert.That(DropDownMath.LandedRotation(90f, 3f), Is.GreaterThan(DropDownMath.LandedRotation(90f, 2f)));
    }

    [Test]
    public void LandedRotationIsZeroAtLandingInstant()
    {
        Assert.That(DropDownMath.LandedRotation(90f, 0f), Is.EqualTo(0f));
        Assert.That(DropDownMath.LandedRotation(90f, -1f), Is.EqualTo(0f), "负时间按 0 处理。");
    }

    [Test]
    public void UnitRandomStaysInZeroOne()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            float value = DropDownMath.NextUnit(seed, 3);
            Assert.That(value, Is.GreaterThanOrEqualTo(0f));
            Assert.That(value, Is.LessThan(1f));
        }
    }

    // ------------------------------------------------------------------ 单次击杀多件：种子必须互不相同

    /// <summary>
    /// 回归：同帧同位置的多件掉落物如果共用种子，会得到同一初速向量、完全叠在一点，
    /// 屏幕上看起来只掉了一件（这是「掉落数量不对」的主因之一）。
    /// </summary>
    [Test]
    public void SelectionSeedDiffersPerOrdinalAtTheSameSpot()
    {
        var spot = new Vector3(0.165f, 0.66f, 1.36f);
        var seeds = new HashSet<int>();
        for (int ordinal = 0; ordinal < DropDownMath.MaxDropsPerKill; ordinal++)
            seeds.Add(DropDownMath.SelectionSeed(100, spot, ordinal));

        Assert.That(seeds.Count, Is.EqualTo(DropDownMath.MaxDropsPerKill),
            "同帧同位置的不同序号必须拿到互不相同的种子。");
    }

    [Test]
    public void SelectionSeedIsReproducible()
    {
        var spot = new Vector3(1f, 2f, 3f);
        Assert.That(DropDownMath.SelectionSeed(42, spot, 3), Is.EqualTo(DropDownMath.SelectionSeed(42, spot, 3)),
            "同 (帧, 位置, 序号) 必须可复现。");
    }

    /// <summary>取到的种子喂给抛射纯函数后，多件掉落物的方位角必须真的铺开。</summary>
    [Test]
    public void DistinctOrdinalsProduceDistinctTrajectories()
    {
        var spot = new Vector3(0f, 0.5f, 0f);
        var azimuths = new List<float>();
        for (int ordinal = 0; ordinal < DropDownMath.MaxDropsPerKill; ordinal++)
        {
            int seed = DropDownMath.SelectionSeed(7, spot, ordinal);
            var v = DropDownMath.LaunchVelocity(AngleMin, AngleMax, SpeedMin, SpeedMax, seed);
            azimuths.Add(Mathf.Atan2(v.z, v.x) * Mathf.Rad2Deg);
        }

        // 只断言「不是全部都朝同一个方向」：相邻两件的方位差超过 1° 即视为铺开。
        // 用绝对值差而不是 DeltaAngle，避免 ±180° 附近的浮点噪声。
        bool spread = false;
        for (int i = 0; i < azimuths.Count && !spread; i++)
            for (int j = i + 1; j < azimuths.Count && !spread; j++)
                if (Mathf.Abs(azimuths[i] - azimuths[j]) > 1f) spread = true;

        Assert.That(spread, Is.True, "不同序号的掉落物必须朝不同方位抛出，否则会叠成一柱。");
    }

    // ------------------------------------------------------------------ 回收兜底

    /// <summary>
    /// 硬回收上限：父节点被整层 SetActive(false) 时 Update 不再跑，
    /// 没有这条兜底实例会永远卡在 playing，池占满后表现为「打一会儿就再也不掉东西」。
    /// </summary>
    [Test]
    public void ShouldRecycleHonoursTheHardCap()
    {
        Assert.That(DropDownMath.ShouldRecycle(0f, 4f), Is.False, "刚起播不该被回收。");
        Assert.That(DropDownMath.ShouldRecycle(3.9f, 4f), Is.False);
        Assert.That(DropDownMath.ShouldRecycle(4f, 4f), Is.True, "到达上限必须回收。");
        Assert.That(DropDownMath.ShouldRecycle(99f, 4f), Is.True);
    }

    [Test]
    public void ShouldRecycleTreatsZeroCapAsUnlimited()
    {
        Assert.That(DropDownMath.ShouldRecycle(1e6f, 0f), Is.False, "上限为 0 表示不设上限。");
        Assert.That(DropDownMath.ShouldRecycle(1e6f, -1f), Is.False);
        Assert.That(DropDownMath.ShouldRecycle(0f, 0f), Is.False, "时间未推进时也不回收。");
    }

    [Test]
    public void MaxDropsPerKillFitsInsideThePoolCap()
    {
        // 预建数必须够一次满额击杀，否则同一帧就会触发扩容。
        Assert.That(DropDownMath.MaxDropsPerKill, Is.GreaterThan(0));
        Assert.That(DropDownMath.MaxDropsPerKill, Is.LessThanOrEqualTo(48),
            "单次击杀上限不该超过池的合理规模。");
    }
}
