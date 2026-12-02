using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// IconInspector 的软钳制与状态机契约。全部为纯数学 / 无场景依赖，
/// 因此可在 EditMode 下直接跑，不需要预制体、相机或 RenderTexture。
///
/// 软钳制曲线：|x| ≤ 30 线性；超过后 30 + 15*(1 - e^(-over/15))，单调递增且永不达到 45。
/// </summary>
public sealed class IconInspectorTests
{
    private const float DegPerUnit = 0.35f;
    private const float Follow = 0.45f;

    // ------------------------------------------------------------------ 软钳制

    [Test]
    public void LinearRegionIsUntouched()
    {
        Assert.That(IconInspector.SoftClamp(0f, IconInspector.SoftLimit, IconInspector.HardLimit),
            Is.EqualTo(0f));
        Assert.That(IconInspector.SoftClamp(30f, IconInspector.SoftLimit, IconInspector.HardLimit),
            Is.EqualTo(30f).Within(.0001f), "30° 是线性区端点，必须原样返回。");
        Assert.That(IconInspector.SoftClamp(-30f, IconInspector.SoftLimit, IconInspector.HardLimit),
            Is.EqualTo(-30f).Within(.0001f), "负方向必须对称。");
    }

    [Test]
    public void BeyondLinearRegionIncrementsShrink()
    {
        // 30 + 15*(1 - e^(-10/15)) = 37.298743
        float at40 = IconInspector.SoftClamp(40f, IconInspector.SoftLimit, IconInspector.HardLimit);
        Assert.That(at40, Is.EqualTo(37.2987f).Within(.05f));

        // 30 + 15*(1 - e^(-30/15)) = 42.969971
        float at60 = IconInspector.SoftClamp(60f, IconInspector.SoftLimit, IconInspector.HardLimit);
        Assert.That(at60, Is.EqualTo(42.97f).Within(.05f));

        // 30 + 15*(1 - e^(-90/15)) = 44.962819
        float at120 = IconInspector.SoftClamp(120f, IconInspector.SoftLimit, IconInspector.HardLimit);
        Assert.That(at120, Is.EqualTo(44.9628f).Within(.05f));

        Assert.That(at40, Is.LessThan(at60), "必须单调递增。");
        Assert.That(at60, Is.LessThan(at120), "必须单调递增。");
    }

    [Test]
    public void NeverExceedsHardLimitForAbsurdInput()
    {
        float huge = IconInspector.SoftClamp(1000f, IconInspector.SoftLimit, IconInspector.HardLimit);
        Assert.That(huge, Is.LessThanOrEqualTo(IconInspector.HardLimit), "绝不超过 45°。");
        Assert.That(huge, Is.GreaterThan(44.9f), "极端输入应逼近 45°，而不是停在别处。");

        float negHuge = IconInspector.SoftClamp(-1000f, IconInspector.SoftLimit, IconInspector.HardLimit);
        Assert.That(negHuge, Is.GreaterThanOrEqualTo(-IconInspector.HardLimit));
        Assert.That(negHuge, Is.LessThan(-44.9f));
    }

    [Test]
    public void PitchUsesItsOwnTighterLimits()
    {
        Assert.That(IconInspector.SoftClamp(14f, IconInspector.PitchSoftLimit, IconInspector.PitchHardLimit),
            Is.EqualTo(14f).Within(.0001f), "俯仰线性区上限是 14°。");

        // 14 + 6*(1 - e^(-6/6)) = 17.792723
        float at20 = IconInspector.SoftClamp(20f, IconInspector.PitchSoftLimit, IconInspector.PitchHardLimit);
        Assert.That(at20, Is.EqualTo(17.7927f).Within(.05f));

        float huge = IconInspector.SoftClamp(500f, IconInspector.PitchSoftLimit, IconInspector.PitchHardLimit);
        Assert.That(huge, Is.LessThanOrEqualTo(IconInspector.PitchHardLimit), "俯仰绝不超过 20°。");
    }

    // ------------------------------------------------------------------ 跟手比例

    [Test]
    public void FollowFactorScalesTheMappingAndNotOneToOne()
    {
        // 100 画布单位 × 0.35 × 0.45 = 15.75°
        Assert.That(IconInspector.RawTarget(100f, DegPerUnit, Follow), Is.EqualTo(15.75f).Within(.001f));

        // 1:1 映射是 35°，跟手 0.45 后必须是它的 45%。
        float oneToOne = IconInspector.RawTarget(100f, DegPerUnit, 1f);
        Assert.That(oneToOne, Is.EqualTo(35f).Within(.001f));
        Assert.That(IconInspector.RawTarget(100f, DegPerUnit, Follow),
            Is.EqualTo(oneToOne * 0.45f).Within(.001f), "跟手比例必须线性可分解。");

        // 整幅拖动（312 单位 × 2.974 ≈ 928px）→ 原始目标 146.16°，远超线性区，
        // 因此实际会被软钳制到接近 45°。
        float fullWidth = IconInspector.RawTarget(928f, DegPerUnit, Follow);
        Assert.That(fullWidth, Is.EqualTo(146.16f).Within(.01f));
        Assert.That(IconInspector.SoftClamp(fullWidth, IconInspector.SoftLimit, IconInspector.HardLimit),
            Is.GreaterThan(44.9f), "整幅拖动应逼近软天花板。");
    }

    // ------------------------------------------------------------------ 状态机

    private static IconInspector NewInspector(out GameObject root, out Transform pivot)
    {
        root = new GameObject("IconSubject", typeof(RectTransform));
        var pivotGo = new GameObject("IconPivot");
        pivotGo.transform.SetParent(root.transform, false);
        pivot = pivotGo.transform;

        var inspector = root.AddComponent<IconInspector>();
        var serialized = new UnityEditor.SerializedObject(inspector);
        serialized.FindProperty("iconPivot").objectReferenceValue = pivot;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return inspector;
    }

    [Test]
    public void ResetInspectionReturnsBothAnglesToZero()
    {
        var inspector = NewInspector(out var root, out _);
        try
        {
            inspector.DragBy(new Vector2(400f, 120f));
            for (int i = 0; i < 30; i++) inspector.Tick(.016f);
            Assert.That(Mathf.Abs(inspector.CurrentYaw), Is.GreaterThan(1f), "前置条件：拖动后应有偏航。");

            inspector.ResetInspection();
            Assert.That(inspector.CurrentYaw, Is.EqualTo(0f).Within(.0001f));
            Assert.That(inspector.CurrentPitch, Is.EqualTo(0f).Within(.0001f));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void AppliedAngleNeverExceedsHardLimitWhileDragging()
    {
        var inspector = NewInspector(out var root, out _);
        try
        {
            inspector.DragBy(new Vector2(5000f, 0f));
            for (int i = 0; i < 120; i++) inspector.Tick(.016f);

            Assert.That(inspector.CurrentYaw, Is.LessThanOrEqualTo(IconInspector.HardLimit));
            Assert.That(inspector.CurrentYaw, Is.GreaterThan(44f), "持续拖动应稳定逼近 45°。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void DraggingFlagTracksBeginAndEnd()
    {
        var inspector = NewInspector(out var root, out _);
        try
        {
            Assert.That(inspector.IsDragging, Is.False);
            inspector.OnBeginDrag(null);
            Assert.That(inspector.IsDragging, Is.True);
            inspector.OnEndDrag(null);
            Assert.That(inspector.IsDragging, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void MissingPivotDisablesInsteadOfThrowing()
    {
        var root = new GameObject("IconSubject");
        try
        {
            var inspector = root.AddComponent<IconInspector>();

            // EditMode 下 MonoBehaviour 回调不会被引擎自动调用，这里显式跑一次 Awake。
            var awake = typeof(IconInspector).GetMethod("Awake",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(awake, Is.Not.Null, "Awake 仍是私有方法。");
            awake.Invoke(inspector, null);

            Assert.That(inspector.enabled, Is.False, "缺少 iconPivot 时应自我禁用。");
            Assert.DoesNotThrow(() => inspector.ResetInspection());
            Assert.DoesNotThrow(() => inspector.DragBy(new Vector2(10f, 10f)));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
