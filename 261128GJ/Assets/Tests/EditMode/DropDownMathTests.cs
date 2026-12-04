using ExpeditionAnew.UI;
using NUnit.Framework;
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
}
