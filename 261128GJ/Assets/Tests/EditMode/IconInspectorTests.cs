using ExpeditionAnew.UI;
using NUnit.Framework;
using System.Linq;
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

    /// <summary>
    /// 松手后**下一帧开始**缓动：OnEndDrag 只置位 returning 并快照起点，
    /// 不推进时间时姿态必须仍等于松手瞬间的值（不得瞬变到 0）。
    /// </summary>
    [Test]
    public void EndDragStartsReturnImmediately()
    {
        var inspector = NewInspector(out var root, out _);
        try
        {
            inspector.OnBeginDrag(null);
            inspector.DragBy(new Vector2(400f, 120f));
            for (int i = 0; i < 30; i++) inspector.Tick(.016f);

            float yawBefore = inspector.CurrentYaw;
            float pitchBefore = inspector.CurrentPitch;
            Assert.That(Mathf.Abs(yawBefore), Is.GreaterThan(1f), "前置条件：松手前必须是歪的。");

            inspector.OnEndDrag(null);

            Assert.That(inspector.CurrentYaw, Is.EqualTo(yawBefore).Within(1e-4f),
                "松手那一帧不得改写 yaw：缓动尚未推进。");
            Assert.That(inspector.CurrentPitch, Is.EqualTo(pitchBefore).Within(1e-4f),
                "松手那一帧不得改写 pitch。");
            Assert.That(inspector.IsReturning, Is.True, "松手即进入 returning 状态（无延迟）。");
            Assert.That(inspector.IsDragging, Is.False, "松手后不得仍标记为拖动中。");
            Assert.That(inspector.IsAtRest, Is.False, "缓动未推进时不应已判为静止。");

            // 推进一小步就必须开始动起来（证明启动没有延迟一帧）。
            inspector.Tick(.016f);
            Assert.That(Mathf.Abs(inspector.CurrentYaw), Is.LessThan(Mathf.Abs(yawBefore)),
                "松手后的第一个 Tick 必须已在回正。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// 0.5s 内必须**精确**到位：既测逐帧推进，也测单帧 dt = 0.5 的边界。
    /// 误差阈值 1e-4，localRotation 也必须已经是 (RestPitch, 0, RestRoll)。
    /// </summary>
    [Test]
    public void ReturnReachesExactRestAtHalfSecond()
    {
        Assert.That(IconInspector.MinReturnDuration, Is.LessThan(0.5f));
        Assert.That(IconInspector.MaxReturnDuration, Is.EqualTo(0.5f).Within(1e-6f),
            "0.5s 是硬上限。");

        foreach (float step in new[] { 1f / 60f, 0.5f })
        {
            var inspector = NewInspector(out var root, out var pivot);
            try
            {
                Assert.That(inspector.ReturnDuration, Is.EqualTo(0.5f).Within(1e-6f), "默认时长是 0.5s。");

                inspector.OnBeginDrag(null);
                inspector.DragBy(new Vector2(400f, 120f));
                for (int i = 0; i < 30; i++) inspector.Tick(.016f);
                inspector.OnEndDrag(null);

                // 推进时间：恰好 0.5s 的边界（dt = 0.5 时就是单帧边界）。
                float elapsed = 0f;
                while (elapsed < 0.5f - 1e-6f)
                {
                    float dt = Mathf.Min(step, 0.5f - elapsed);
                    inspector.Tick(dt);
                    elapsed += dt;
                }

                Assert.That(elapsed, Is.EqualTo(0.5f).Within(1e-5f));

                Assert.That(inspector.CurrentYaw, Is.EqualTo(0f).Within(1e-4f),
                    $"step={step}：yaw 必须精确归零。");
                Assert.That(inspector.CurrentPitch, Is.EqualTo(0f).Within(1e-4f),
                    $"step={step}：pitch 必须精确归零。");
                Assert.That(inspector.IsReturning, Is.False, "到位后必须退出 returning。");
                Assert.That(inspector.IsAtRest, Is.True);

                Vector3 euler = pivot.localRotation.eulerAngles;
                Assert.That(Mathf.DeltaAngle(euler.x, IconInspector.RestPitch), Is.EqualTo(0f).Within(1e-3f));
                Assert.That(Mathf.DeltaAngle(euler.y, 0f), Is.EqualTo(0f).Within(1e-3f));
                Assert.That(Mathf.DeltaAngle(euler.z, IconInspector.RestRoll), Is.EqualTo(0f).Within(1e-3f));

                // 到位之后再 Tick 也不得抖回去。
                for (int i = 0; i < 60; i++) inspector.Tick(.016f);
                Assert.That(inspector.CurrentYaw, Is.EqualTo(0f).Within(1e-4f), "到位后必须钉住。");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }

    /// <summary>
    /// 不是「瞬移」：中间采样必须逐步收敛；选中 EaseOutBack 时是「跨过 0 再弹回」，
    /// 因此断言前半段 |yaw| 严格递减、并且确实出现小幅反向过冲，最后精确收敛到 0。
    /// </summary>
    [Test]
    public void ReturnIsMonotonicToZeroNotSnap()
    {
        var inspector = NewInspector(out var root, out _);
        try
        {
            inspector.OnBeginDrag(null);
            inspector.DragBy(new Vector2(400f, 0f));
            for (int i = 0; i < 30; i++) inspector.Tick(.016f);
            float yawBefore = inspector.CurrentYaw;
            Assert.That(yawBefore, Is.GreaterThan(1f), "前置条件：向右拖出正偏航。");

            inspector.OnEndDrag(null);

            // duration = 0.5s，dt = 0.05 恰好走到 t = 0.1 / 0.2 / 0.3。
            inspector.Tick(.05f);
            float at10 = inspector.CurrentYaw;
            inspector.Tick(.05f);
            float at20 = inspector.CurrentYaw;
            inspector.Tick(.05f);
            float at30 = inspector.CurrentYaw;

            Assert.That(Mathf.Abs(at10), Is.LessThan(Mathf.Abs(yawBefore)), "t=0.1 必须已明显回正。");
            Assert.That(Mathf.Abs(at20), Is.LessThan(Mathf.Abs(at10)), "t=0.2 必须在继续收敛。");
            Assert.That(Mathf.Abs(at30), Is.LessThan(Mathf.Abs(at20)), "t=0.3 必须在继续收敛。");
            Assert.That(Mathf.Abs(at10), Is.GreaterThan(0.2f), "t=0.1 不该已经贴上 0（那才是硬切）。");

            // 继续推进：必须出现一次小幅反向过冲，然后精确回到 0。
            float minYaw = float.MaxValue;
            for (int i = 0; i < 100; i++)
            {
                inspector.Tick(1f / 240f);
                if (inspector.CurrentYaw < minYaw) minYaw = inspector.CurrentYaw;
            }

            Assert.That(minYaw, Is.LessThan(-1e-3f), "EaseOutBack 必须有可见但很小的反向过冲。");
            Assert.That(minYaw, Is.GreaterThan(-0.05f * yawBefore), "过冲幅度必须很小，不能是大幅振荡。");
            Assert.That(inspector.CurrentYaw, Is.EqualTo(0f).Within(1e-4f), "过冲后必须收敛到精确 0。");
            Assert.That(inspector.IsReturning, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>缓动中途按下并拖动：必须立刻退出 returning，姿态直接跟随输入。</summary>
    [Test]
    public void BeginDragCancelsReturn()
    {
        var inspector = NewInspector(out var root, out _);
        try
        {
            inspector.OnBeginDrag(null);
            inspector.DragBy(new Vector2(400f, 0f));
            for (int i = 0; i < 30; i++) inspector.Tick(.016f);
            float yawBefore = inspector.CurrentYaw;
            Assert.That(yawBefore, Is.GreaterThan(1f));

            inspector.OnEndDrag(null);
            inspector.Tick(.1f); // 缓动进行中
            Assert.That(inspector.IsReturning, Is.True, "前置条件：此刻必须正在回正。");
            float yawMid = inspector.CurrentYaw;
            Assert.That(Mathf.Abs(yawMid), Is.LessThan(Mathf.Abs(yawBefore)));

            // 中途重新按下 + 拖动：取消回正，改由输入驱动。
            inspector.OnBeginDrag(null);
            Assert.That(inspector.IsReturning, Is.False, "按下必须立刻退出 returning。");

            var pointer = new UnityEngine.EventSystems.PointerEventData(null) { delta = new Vector2(-120f, 0f) };
            inspector.OnDrag(pointer);

            for (int i = 0; i < 60; i++) inspector.Tick(.016f);

            float expected = IconInspector.SoftClamp(
                IconInspector.RawTarget(-120f, DegPerUnit, Follow),
                IconInspector.SoftLimit, IconInspector.HardLimit);

            Assert.That(inspector.IsReturning, Is.False, "回正不得被重新启动。");
            Assert.That(inspector.CurrentYaw, Is.EqualTo(expected).Within(.001f),
                "姿态必须直接跟随新的拖动输入，而不是被缓动拽向 0。");
            Assert.That(Mathf.Abs(inspector.CurrentYaw), Is.GreaterThan(1f), "不能被缓动清零。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>回正曲线是纯函数：端点精确、有界过冲、过冲后收敛。</summary>
    [Test]
    public void EaseOutBackIsPureAndBounded()
    {
        Assert.That(IconInspector.EaseOutBack(0f), Is.EqualTo(0f).Within(1e-6f));
        Assert.That(IconInspector.EaseOutBack(1f), Is.EqualTo(1f).Within(1e-6f));
        Assert.That(IconInspector.EaseOutBack(2f), Is.EqualTo(1f).Within(1e-6f), "越界必须钳到 1。");
        Assert.That(IconInspector.EaseOutBack(-1f), Is.EqualTo(0f).Within(1e-6f), "越界必须钳到 0。");

        float peak = 0f;
        for (int i = 1; i < 100; i++)
        {
            float f = IconInspector.EaseOutBack(i / 100f);
            if (f > peak) peak = f;
            Assert.That(f, Is.GreaterThanOrEqualTo(0f), "缓出曲线全程不得为负。");
        }

        float overshoot = peak - 1f;
        Assert.That(overshoot, Is.GreaterThan(0.015f), "必须有可感知的过冲（> 1.5%）。");
        Assert.That(overshoot, Is.LessThan(0.04f), "过冲必须轻微（< 4%），不能是大幅弹跳。");

        // 过冲只发生一次：过了峰值之后 f 必须单调下降收敛回 1，不得持续振荡。
        // 注意峰值在 t ≈ 0.694（f ≈ 1.0266），t = 0.91 时仍略高于 1，属正常收敛段。
        float prev = IconInspector.EaseOutBack(0.91f);
        Assert.That(prev, Is.LessThan(1.03f), "收敛段必须已经很接近 1。");
        for (int i = 92; i <= 200; i++)
        {
            float f = IconInspector.EaseOutBack(i / 100f);
            Assert.That(f, Is.LessThanOrEqualTo(prev + 1e-6f), "过冲后必须单调收敛，不得持续振荡。");
            Assert.That(f, Is.LessThan(1.03f), "任何时刻都不得大幅越过 1。");
            prev = f;
        }

        Assert.That(IconInspector.EaseOutBack(1f), Is.EqualTo(1f).Within(1e-6f), "终点必须精确为 1。");
    }

    /// <summary>
    /// 回正后必须「钉住」：继续 Tick 也不能被旧目标值拉回歪的角度
    /// （防的正是「只重置 applied、不重置 target」这种半吊子实现）。
    /// </summary>
    [Test]
    public void RestPoseStaysAfterEndDragWhileTicking()
    {
        var inspector = NewInspector(out var root, out var pivot);
        try
        {
            inspector.OnBeginDrag(null);
            inspector.DragBy(new Vector2(400f, 0f));
            for (int i = 0; i < 30; i++) inspector.Tick(.016f);
            Assert.That(Mathf.Abs(inspector.CurrentYaw), Is.GreaterThan(1f));

            inspector.OnEndDrag(null);

            // 松手后再跑 2 秒的 Tick：缓动结束且目标值若没归零，这里会被重新拉歪。
            for (int i = 0; i < 120; i++) inspector.Tick(.016f);

            Assert.That(inspector.CurrentYaw, Is.EqualTo(0f).Within(1e-4f),
                "回正后继续 Tick 必须保持在 0，不能被旧目标值拉回。");
            Assert.That(inspector.IsAtRest, Is.True);
            Assert.That(Mathf.DeltaAngle(pivot.localRotation.eulerAngles.y, 0f), Is.EqualTo(0f).Within(.01f),
                "localRotation 必须持续停在静止朝向。");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>拖动中仍然是平滑跟手，不能被「松手立刻回正」误伤。</summary>
    [Test]
    public void DraggingStillFollowsSmoothlyAndDoesNotSnapBack()
    {
        var inspector = NewInspector(out var root, out _);
        try
        {
            inspector.OnBeginDrag(null);
            inspector.DragBy(new Vector2(200f, 0f));

            // 拖动中只跑一帧：平滑尚未收敛，说明没有被直接置零。
            inspector.Tick(.016f);
            float afterOneFrame = inspector.CurrentYaw;
            Assert.That(Mathf.Abs(afterOneFrame), Is.GreaterThan(0f), "拖动中不应立刻归零。");

            for (int i = 0; i < 60; i++) inspector.Tick(.016f);
            Assert.That(Mathf.Abs(inspector.CurrentYaw), Is.GreaterThan(Mathf.Abs(afterOneFrame)),
                "拖动中应平滑逼近目标，而不是回正。");
            Assert.That(inspector.IsDragging, Is.True, "未松手前必须仍标记为拖动中。");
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

    // ------------------------------------------------------------------ 3D 检视换图 / 底板着色

    /// <summary>建一个带 MeshRenderer + IconLit3D 材质的临时主体，并把 iconPivot 绑到它。</summary>
    private static IconInspector NewMeshInspector(out GameObject root, out MeshRenderer meshRenderer)
    {
        root = new GameObject("IconSubject");

        var pivotGo = new GameObject("IconPivot");
        pivotGo.transform.SetParent(root.transform, false);

        meshRenderer = pivotGo.AddComponent<MeshRenderer>();
        // Shader.Find 在 EditMode 下偶尔拿不到项目 shader；退回 URP/Lit 也足以验证 PropertyBlock 路径。
        var shader = Shader.Find("Expedition/IconLit3D")
                     ?? Shader.Find("Universal Render Pipeline/Lit");
        meshRenderer.sharedMaterial = new Material(shader);

        var inspector = root.AddComponent<IconInspector>();
        var serialized = new UnityEditor.SerializedObject(inspector);
        serialized.FindProperty("iconPivot").objectReferenceValue = pivotGo.transform;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return inspector;
    }

    /// <summary>临时 4×4 精灵，避免依赖项目贴图资产。</summary>
    private static Sprite NewSprite()
    {
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        tex.SetPixels(Enumerable.Repeat(Color.white, 16).ToArray());
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
    }

    [Test]
    public void MeshRendererReceivesIconTextureViaPropertyBlock()
    {
        var sprite = NewSprite();
        var inspector = NewMeshInspector(out var root, out var meshRenderer);
        try
        {
            Material materialBefore = meshRenderer.sharedMaterial;
            var mpbBefore = new MaterialPropertyBlock();
            meshRenderer.GetPropertyBlock(mpbBefore);
            Texture before = mpbBefore.GetTexture("_MainTex");

            inspector.SetIcon(sprite);

            var mpb = new MaterialPropertyBlock();
            meshRenderer.GetPropertyBlock(mpb);
            Assert.That(mpb.GetTexture("_MainTex"), Is.EqualTo(sprite.texture),
                "MeshRenderer 的 _MainTex 必须通过 MaterialPropertyBlock 换成精灵贴图。");
            Assert.That(mpb.GetTexture("_MainTex"), Is.Not.EqualTo(before));
            Assert.That(meshRenderer.sharedMaterial, Is.SameAs(materialBefore),
                "禁止用 renderer.material 造材质实例。");
        }
        finally
        {
            Object.DestroyImmediate(meshRenderer.sharedMaterial);
            Object.DestroyImmediate(sprite.texture);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void NullIconClearsToTransparentTexture()
    {
        var sprite = NewSprite();
        var inspector = NewMeshInspector(out var root, out var meshRenderer);
        try
        {
            inspector.SetIcon(sprite);
            inspector.SetIcon(null);

            var mpb = new MaterialPropertyBlock();
            meshRenderer.GetPropertyBlock(mpb);
            Texture cleared = mpb.GetTexture("_MainTex");

            Assert.That(cleared, Is.Not.Null, "清图必须写透明纹理，不能写 null。");
            Assert.That(cleared, Is.Not.EqualTo(sprite.texture));

            var tex = (Texture2D)cleared;
            Assert.That(tex.GetPixel(0, 0).a, Is.EqualTo(0f).Within(1e-4f), "清图用的纹理必须全透明。");
        }
        finally
        {
            Object.DestroyImmediate(meshRenderer.sharedMaterial);
            Object.DestroyImmediate(sprite.texture);
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ShowPlaneColorForMapsRarity()
    {
        var neutral = new Color(0.5f, 0.5f, 0.5f, 1f);

        var colors = new Color[6];
        for (int r = 1; r <= 5; r++) colors[r] = ItemDetailSheet.ShowPlaneColorFor(r, neutral, 1f);

        for (int r = 1; r <= 5; r++)
        {
            for (int o = r + 1; o <= 5; o++)
            {
                Assert.That(colors[r], Is.Not.EqualTo(colors[o]),
                    $"稀有度 {r} 与 {o} 必须给出不同颜色。");
            }
        }

        Assert.That(ItemDetailSheet.ShowPlaneColorFor(3, neutral, 0f), Is.EqualTo(neutral),
            "strength=0 必须恒为 neutral。");

        Assert.DoesNotThrow(() => ItemDetailSheet.ShowPlaneColorFor(0, neutral, 1f));
        Assert.DoesNotThrow(() => ItemDetailSheet.ShowPlaneColorFor(9, neutral, 1f));
        Assert.That(ItemDetailSheet.ShowPlaneColorFor(0, neutral, 1f),
            Is.EqualTo(ItemDetailSheet.ShowPlaneColorFor(1, neutral, 1f)), "越界必须 clamp 到 1。");
        Assert.That(ItemDetailSheet.ShowPlaneColorFor(9, neutral, 1f),
            Is.EqualTo(ItemDetailSheet.ShowPlaneColorFor(5, neutral, 1f)), "越界必须 clamp 到 5。");
    }
}
