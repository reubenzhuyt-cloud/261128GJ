using System;
using System.Collections.Generic;
using System.Reflection;
using ExpeditionAnew.EditorTools;
using ExpeditionAnew.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Sprite3D 帧动画契约：纯数学（<see cref="SpriteFrameMath"/>）、数据自愈
/// （<see cref="SpriteAnimationData"/>）与播放推进（<see cref="SpriteFrameAnimator"/>）。
///
/// 全部用临时 GameObject / 临时 Texture2D，不依赖场景与 Play Mode。
/// 组件生命周期在 EditMode 下不被派发，因此要推进时间时显式调 <c>Tick(float)</c>，
/// 这样「0.1 秒前进一帧」这类断言完全确定，不受 Time.deltaTime 抖动影响。
/// </summary>
public sealed class SpriteFrameAnimatorTests
{
    private readonly List<Object> cleanup = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = cleanup.Count - 1; i >= 0; i--)
        {
            if (cleanup[i] != null)
            {
                Object.DestroyImmediate(cleanup[i]);
            }
        }

        cleanup.Clear();
    }

    // ------------------------------------------------------------------ 夹具

    private T Track<T>(T value) where T : Object
    {
        cleanup.Add(value);
        return value;
    }

    private Texture2D MakeAtlas(int width, int height)
    {
        return Track(new Texture2D(width, height, TextureFormat.RGBA32, false));
    }

    /// <summary>
    /// 造一个真实的 <see cref="Sprite"/>：<c>Sprite</c> 没有公开构造函数，只能走
    /// <c>Sprite.Create</c>。未打包（无 atlas padding）时 <c>textureRect == rect</c>，
    /// <c>pivot</c> 返回「归一化轴心 × rect 尺寸」的像素值，与 AsepriteImporter 的产出同一语义。
    /// </summary>
    private Sprite MakeSprite(Texture2D texture, Rect rect, Vector2 pivotPx)
    {
        Vector2 normalizedPivot = new Vector2(
            rect.width > 0f ? pivotPx.x / rect.width : 0.5f,
            rect.height > 0f ? pivotPx.y / rect.height : 0.5f);

        Sprite sprite = Track(Sprite.Create(texture, rect, normalizedPivot, 100f, 0, SpriteMeshType.FullRect));

        // 前提自检：后面的断言全部依赖「textureRect 就是传入的 rect、pivot 就是传入的像素轴心」。
        Assert.That(sprite.textureRect, Is.EqualTo(rect), "未打包 Sprite 的 textureRect 必须等于 rect。");
        Assert.That(sprite.pivot.x, Is.EqualTo(pivotPx.x).Within(1e-3f), "pivot 必须按像素回读。");
        Assert.That(sprite.pivot.y, Is.EqualTo(pivotPx.y).Within(1e-3f), "pivot 必须按像素回读。");

        return sprite;
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.That(field, Is.Not.Null, $"{target.GetType().Name} 的私有字段 {fieldName} 必须存在。");
        field.SetValue(target, value);
    }

    private static T GetPrivateField<T>(object target, string fieldName)
    {
        FieldInfo field = target.GetType().GetField(fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.That(field, Is.Not.Null, $"{target.GetType().Name} 的私有字段 {fieldName} 必须存在。");
        return (T)field.GetValue(target);
    }

    private SpriteAnimationData MakeAnimation(
        string name, int frameCount, bool loop = true, float fps = 10f, Texture2D texture = null)
    {
        texture ??= MakeAtlas(256, 256);
        var frames = new Sprite[frameCount];
        for (int i = 0; i < frameCount; i++)
        {
            frames[i] = MakeSprite(texture, new Rect(i % 4 * 64f, i / 4 * 64f, 64f, 64f), new Vector2(32f, 0f));
        }

        return new SpriteAnimationData
        {
            name = name,
            frames = frames,
            fps = fps,
            loop = loop
        };
    }

    /// <summary>
    /// 造一个挂着 <c>MeshRenderer + Sprite3D 材质</c> 的宿主并注入动画表。
    /// <c>animations</c> 是普通 <c>[SerializeField]</c>（非 <c>[SerializeReference]</c>），
    /// SerializedObject 的 <c>managedReferenceValue</c> 不适用，直接反射写字段最直接。
    /// 宿主先置为 inactive，避免 AddComponent 触发 Awake，让每条用例只由显式调用驱动。
    /// </summary>
    private SpriteFrameAnimator CreateAnimator(params SpriteAnimationData[] animations)
    {
        var host = Track(new GameObject("SpriteFrameAnimatorTestHost", typeof(MeshRenderer)));
        host.SetActive(false);

        Material material = Track(new Material(Shader.Find("Expedition/Sprite3D")));
        host.GetComponent<MeshRenderer>().sharedMaterial = material;

        var animator = host.AddComponent<SpriteFrameAnimator>();
        SetPrivateField(animator, "animations", animations);

        Invoke(animator, "Awake");
        return animator;
    }

    private static void Invoke(object target, string methodName)
    {
        MethodInfo method = target.GetType().GetMethod(methodName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.That(method, Is.Not.Null, $"{target.GetType().Name}.{methodName} 必须存在。");
        method.Invoke(target, null);
    }

    private static Vector4 ReadUvRect(SpriteFrameAnimator animator)
    {
        var renderer = animator.GetComponent<MeshRenderer>();
        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);
        return block.GetVector(Shader.PropertyToID("_MainTex_ST"));
    }

    // ------------------------------------------------------------------ ComputeUvRect

    [Test]
    public void ComputeUvRectNormalizesOrdinaryRect()
    {
        // 1024×1024 图集里第 3 帧（每帧 1/12 宽、整高）。
        Vector4 st = SpriteFrameMath.ComputeUvRect(new Rect(3f * 1024f / 12f, 0f, 1024f / 12f, 1024f), new Vector2(1024f, 1024f));

        Assert.That(st.x, Is.EqualTo(1f / 12f).Within(1e-6f), "tilingX = 帧宽 / 图集宽。");
        Assert.That(st.y, Is.EqualTo(1f).Within(1e-6f), "tilingY = 帧高 / 图集高。");
        Assert.That(st.z, Is.EqualTo(0.25f).Within(1e-6f), "offsetX = 帧左边界 / 图集宽。");
        Assert.That(st.w, Is.EqualTo(0f).Within(1e-6f), "offsetY = 帧下边界 / 图集高。");
    }

    [Test]
    public void ComputeUvRectReturnsFullRectForZeroSizedTexture()
    {
        // 零尺寸必须退化成「整张贴图」而不是除零。
        Assert.That(SpriteFrameMath.ComputeUvRect(new Rect(0, 0, 10, 10), Vector2.zero),
            Is.EqualTo(new Vector4(1f, 1f, 0f, 0f)));
        Assert.That(SpriteFrameMath.ComputeUvRect(new Rect(0, 0, 10, 10), new Vector2(0f, 512f)),
            Is.EqualTo(new Vector4(1f, 1f, 0f, 0f)));
        Assert.That(SpriteFrameMath.ComputeUvRect(new Rect(0, 0, 10, 10), new Vector2(512f, 0f)),
            Is.EqualTo(new Vector4(1f, 1f, 0f, 0f)));

        Vector4 negative = SpriteFrameMath.ComputeUvRect(new Rect(0, 0, 10, 10), new Vector2(-8f, 8f));
        Assert.That(float.IsNaN(negative.x) || float.IsInfinity(negative.x), Is.False, "负数尺寸不得产生 NaN/Inf。");
    }

    [Test]
    public void ComputeUvRectCoversWholeTexture()
    {
        Vector4 st = SpriteFrameMath.ComputeUvRect(new Rect(0f, 0f, 512f, 1024f), new Vector2(512f, 1024f));

        Assert.That(st, Is.EqualTo(new Vector4(1f, 1f, 0f, 0f)), "整张贴图就是 _MainTex_ST = (1,1,0,0)。");
    }

    [Test]
    public void ComputeUvRectNeverMirrors()
    {
        // shader 用 _FlipU/_FlipV 在帧内做镜像；这里若提前取反，两者叠加会取到第 N-1-k 帧。
        Vector4 st = SpriteFrameMath.ComputeUvRect(new Rect(256f, 0f, 256f, 256f), new Vector2(1024f, 256f));
        Assert.That(st.z, Is.EqualTo(0.25f).Within(1e-6f), "offsetX 必须是标准左下角，不是 1-tiling-offset。");
        Assert.That(st.x, Is.GreaterThan(0f), "tiling 必须为正。");
    }

    // ------------------------------------------------------------------ ComputeTrimOffset

    [Test]
    public void ComputeTrimOffsetMatchesZhanliFrame0()
    {
        // 实测数字：rect (149,518,130,252)，Aseprite 像素包围盒左下角 = (63, 1)。
        // pivotPx = (0.5*130, -0.003968254*252) = (65, -1) → offset = (128-65, 1) = (63, 1)。
        Texture2D atlas = MakeAtlas(512, 1024);
        Sprite sprite = MakeSprite(atlas, new Rect(149f, 518f, 130f, 252f), new Vector2(65f, -1f));

        Vector2 offset = SpriteFrameMath.ComputeTrimOffset(sprite, new Vector2(256f, 256f));

        Assert.That(offset.x, Is.EqualTo(63f).Within(1e-4f), "zhanli Frame_0 的像素级真值是 X=63。");
        Assert.That(offset.y, Is.EqualTo(1f).Within(1e-4f), "zhanli Frame_0 的像素级真值是 Y=1。");
    }

    [Test]
    public void ComputeTrimOffsetMatchesZhanliFrame3()
    {
        // 实测数字：rect (4,4,137,247)，pivot = (0.50364965, -0.004048583)
        // pivotPx = (69, -1) → offset = (128-69, 1) = (59, 1)。
        Texture2D atlas = MakeAtlas(512, 1024);
        Sprite sprite = MakeSprite(atlas, new Rect(4f, 4f, 137f, 247f), new Vector2(69f, -1f));

        Vector2 offset = SpriteFrameMath.ComputeTrimOffset(sprite, new Vector2(256f, 256f));

        Assert.That(offset.x, Is.EqualTo(59f).Within(1e-4f));
        Assert.That(offset.y, Is.EqualTo(1f).Within(1e-4f));
    }

    [Test]
    public void ComputeTrimOffsetMatchesGongjiTrimmedFrame()
    {
        // gongji Frame_6：rect (4,4,234,255)，pivot = (0.4529915, -0.003921569)
        // pivotPx = (106, -1) → offset = (128-106, 1) = (22, 1)，与 Aseprite 包围盒一致。
        Texture2D atlas = MakeAtlas(1024, 1024);
        Sprite sprite = MakeSprite(atlas, new Rect(4f, 4f, 234f, 255f), new Vector2(106f, -1f));

        Vector2 offset = SpriteFrameMath.ComputeTrimOffset(sprite, new Vector2(256f, 256f));

        Assert.That(offset.x, Is.EqualTo(22f).Within(1e-4f));
        Assert.That(offset.y, Is.EqualTo(1f).Within(1e-4f));
    }

    [Test]
    public void ComputeTrimOffsetHandlesMissingSprite()
    {
        Assert.That(SpriteFrameMath.ComputeTrimOffset(null, new Vector2(256f, 256f)), Is.EqualTo(Vector2.zero));
    }

    // ------------------------------------------------------------------ 几何换算

    [Test]
    public void ComputeLocalScaleUsesCanvasRatio()
    {
        Texture2D atlas = MakeAtlas(1024, 1024);
        Sprite sprite = MakeSprite(atlas, new Rect(0f, 0f, 128f, 64f), Vector2.zero);

        Vector2 scale = SpriteFrameMath.ComputeLocalScale(
            sprite.textureRect, new Vector2(256f, 256f), new Vector3(0.29f, 0.29f, 0.29f));

        Assert.That(scale.x, Is.EqualTo(0.5f * 0.29f).Within(1e-5f), "128/256 × base 0.29。");
        Assert.That(scale.y, Is.EqualTo(0.25f * 0.29f).Within(1e-5f), "64/256 × base 0.29。");
    }

    [Test]
    public void ComputeLocalPositionKeepsFeetAnchor()
    {
        // zhanli Frame_0：trim (63,1)、rect 130×252、canvas 256×256、PPU 100。
        // 内容中心相对脚底轴心 = (63 + 65 - 128, 1 + 126 - 0) = (0, 127) 像素 = (0, 1.27) 单位。
        Vector3 position = SpriteFrameMath.ComputeLocalPosition(
            new Vector2(63f, 1f), new Rect(0f, 0f, 130f, 252f), new Vector2(256f, 256f), 100f,
            Vector3.one, new Vector3(0f, 1.42f, 0f));

        Assert.That(position.x, Is.EqualTo(0f).Within(1e-4f), "X 对称，不产生偏移。");
        Assert.That(position.y, Is.EqualTo(1.42f + 1.27f).Within(1e-4f), "内容中心抬到脚底上方 127px。");
        Assert.That(position.z, Is.EqualTo(0f).Within(1e-6f), "Z 不参与，绝不自作主张换轴。");
    }

    // ------------------------------------------------------------------ 排序

    [Test]
    public void SortCompareUsesNumericIndexNotStringOrder()
    {
        // 字符串排序会把 Frame_10 排到 Frame_2 前面，这是本模块存在的原因。
        Assert.That(string.CompareOrdinal("Frame_10", "Frame_2"), Is.LessThan(0),
            "前提：字符串排序确实是错的。");

        Assert.That(SpriteFrameMath.SortCompare("Frame_2", "Frame_10"), Is.LessThan(0));
        Assert.That(SpriteFrameMath.SortCompare("Frame_10", "Frame_2"), Is.GreaterThan(0));
        Assert.That(SpriteFrameMath.SortCompare("Frame_2", "Frame_2"), Is.EqualTo(0));
    }

    [Test]
    public void SortCompareOrdersFullSequence()
    {
        var names = new List<string> { "Frame_11", "Frame_2", "Frame_0", "Frame_10", "Frame_1" };
        names.Sort(SpriteFrameMath.SortCompare);

        Assert.That(names, Is.EqualTo(new[] { "Frame_0", "Frame_1", "Frame_2", "Frame_10", "Frame_11" }));
    }

    [Test]
    public void TryParseFrameIndexHandlesSuffixedNames()
    {
        Assert.That(SpriteFrameMath.TryParseFrameIndex("Frame_0", out int frame0), Is.True);
        Assert.That(frame0, Is.EqualTo(0));

        Assert.That(SpriteFrameMath.TryParseFrameIndex("gamejamzhujiao_gongji 12", out int twelve), Is.True);
        Assert.That(twelve, Is.EqualTo(12));

        Assert.That(SpriteFrameMath.TryParseFrameIndex("no_digits_here", out _), Is.False);
        Assert.That(SpriteFrameMath.TryParseFrameIndex("", out _), Is.False);
        Assert.That(SpriteFrameMath.TryParseFrameIndex(null, out _), Is.False);
    }

    // ------------------------------------------------------------------ 数据自愈

    [Test]
    public void ValidateDropsDurationsWhenLengthMismatches()
    {
        SpriteAnimationData anim = MakeAnimation("walk", 4);
        anim.frameDurations = new[] { 0.2f, 0.2f };

        anim.Validate();

        Assert.That(anim.frameDurations, Is.Null, "长度不符说明数据已错位，整组丢弃。");
        Assert.That(anim.DurationOf(0), Is.EqualTo(0.1f).Within(1e-6f), "回落到 1/fps。");
    }

    [Test]
    public void ValidateKeepsDurationsWhenLengthMatches()
    {
        SpriteAnimationData anim = MakeAnimation("walk", 3);
        anim.frameDurations = new[] { 0.05f, 0.5f, 0.25f };

        anim.Validate();

        Assert.That(anim.frameDurations, Is.Not.Null);
        Assert.That(anim.DurationOf(1), Is.EqualTo(0.5f).Within(1e-6f));
        Assert.That(anim.TotalDuration, Is.EqualTo(0.8f).Within(1e-6f));
    }

    [Test]
    public void ValidateRemovesNullFrames()
    {
        Texture2D atlas = MakeAtlas(256, 256);
        var anim = new SpriteAnimationData
        {
            name = "walk",
            fps = 10f,
            frames = new[]
            {
                MakeSprite(atlas, new Rect(0, 0, 64, 64), Vector2.zero),
                null,
                MakeSprite(atlas, new Rect(64, 0, 64, 64), Vector2.zero)
            }
        };

        anim.Validate();

        Assert.That(anim.FrameCount, Is.EqualTo(2), "空帧必须被剔除。");
        Assert.That(anim.frames[0], Is.Not.Null);
        Assert.That(anim.frames[1], Is.Not.Null);
    }

    [Test]
    public void DurationOfIsSafeForBadInput()
    {
        var anim = new SpriteAnimationData { name = "x", fps = 10f, frames = Array.Empty<Sprite>() };

        Assert.That(anim.DurationOf(-1), Is.EqualTo(0.1f).Within(1e-6f));
        Assert.That(anim.DurationOf(0), Is.EqualTo(0.1f).Within(1e-6f));
        Assert.That(anim.DurationOf(999), Is.EqualTo(0.1f).Within(1e-6f));

        anim.fps = 0f;
        Assert.That(anim.FallbackFrameDuration, Is.EqualTo(0.1f).Within(1e-6f), "fps 非法时退回 Aseprite 的 100ms。");

        anim.fps = float.NaN;
        Assert.That(anim.FallbackFrameDuration, Is.EqualTo(0.1f).Within(1e-6f));
    }

    // ------------------------------------------------------------------ 播放推进

    [Test]
    public void PlayAdvancesOneFramePerTenthOfSecondAt10Fps()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 8));

        animator.Play("walk");
        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "起播就在第 0 帧。");

        animator.Tick(0.05f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "不到 0.1s 不换帧。");

        animator.Tick(0.05f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(1), "累计 0.1s 前进一帧。");

        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2));
    }

    [Test]
    public void LoopWrapsBackToFirstFrame()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 3, loop: true));

        animator.Play("walk");
        animator.Tick(0.1f);
        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2), "第 3 帧（下标 2）。");

        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "循环回第 0 帧。");
        Assert.That(animator.IsPlaying, Is.True);
    }

    [Test]
    public void NonLoopStopsOnLastFrameAndFiresOnce()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("attack", 3, loop: false));

        int completedCount = 0;
        string completedName = null;
        animator.AnimationCompleted += name =>
        {
            completedCount++;
            completedName = name;
        };

        animator.Play("attack");
        animator.Tick(0.1f);
        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2));
        Assert.That(completedCount, Is.EqualTo(0), "还没播完。");

        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2), "停在最后一帧，不越界。");
        Assert.That(animator.IsPlaying, Is.False, "非循环播完就不再推进。");
        Assert.That(completedCount, Is.EqualTo(1));
        Assert.That(completedName, Is.EqualTo("attack"));

        // 再推时间不得重复触发，也不得越界。
        animator.Tick(1f);
        animator.Tick(1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2));
        Assert.That(completedCount, Is.EqualTo(1), "AnimationCompleted 只触发一次。");
    }

    [Test]
    public void PlayOnceFiresCallbackExactlyOnce()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("attack", 2, loop: true));

        int callbacks = 0;
        animator.PlayOnce("attack", onComplete: () => callbacks++);

        animator.Tick(0.1f);
        Assert.That(callbacks, Is.EqualTo(0));

        animator.Tick(0.1f);
        Assert.That(callbacks, Is.EqualTo(1), "PlayOnce 强制单次播放，即使数据是 loop 也必须停在末尾。");
        Assert.That(animator.IsPlaying, Is.False);

        animator.Tick(0.5f);
        Assert.That(callbacks, Is.EqualTo(1));
    }

    [Test]
    public void LargeDeltaSkipsFramesWithoutRunningAway()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 4, loop: true));

        animator.Play("walk");
        animator.Tick(0.35f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(3), "0.35s / 0.1s = 3.5 帧 → 第 3 帧。");

        animator.Tick(10f);
        Assert.That(animator.CurrentFrame, Is.InRange(0, 3), "跨多圈也必须落在合法帧内。");
    }

    [Test]
    public void FrameChangedFiresPerAdvance()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 4));

        var seen = new List<int>();
        animator.FrameChanged += seen.Add;

        animator.Play("walk");
        animator.Tick(0.1f);
        animator.Tick(0.1f);

        Assert.That(seen, Is.EqualTo(new[] { 0, 1, 2 }), "起播第 0 帧 + 两次推进。");
    }

    [Test]
    public void PlaySameAnimationTwiceWithoutRestartIsIdempotent()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 4));

        animator.Play("walk");
        animator.Tick(0.1f);
        Vector4 afterFirstFrame = ReadUvRect(animator);

        var frameEvents = new List<int>();
        animator.FrameChanged += frameEvents.Add;

        animator.Play("walk");
        Assert.That(animator.CurrentFrame, Is.EqualTo(1), "不重播、不回到第 0 帧。");
        Assert.That(ReadUvRect(animator), Is.EqualTo(afterFirstFrame), "不重写材质。");
        Assert.That(frameEvents, Is.Empty, "幂等重复 Play 不得再派发 FrameChanged。");
    }

    [Test]
    public void PlayOtherAnimationWithRestartReturnsToFirstFrame()
    {
        SpriteFrameAnimator animator = CreateAnimator(
            MakeAnimation("walk", 4), MakeAnimation("idle", 8));

        animator.Play("walk");
        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(1));

        animator.Play("idle", true);
        Assert.That(animator.CurrentFrame, Is.EqualTo(0));
        Assert.That(animator.CurrentAnimation, Is.EqualTo("idle"));
    }

    [Test]
    public void PlayAfterOneShotFinishedRestartsFromFrameZero()
    {
        // 玩家重按攻击键：非循环动画播完后 Play(same, restart:false) 必须重新播。
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("attack", 3, loop: false));

        animator.Play("attack");
        animator.Tick(0.1f);
        animator.Tick(0.1f);
        animator.Tick(0.1f);
        Assert.That(animator.IsPlaying, Is.False, "非循环播完就不再推进。");
        Assert.That(animator.CurrentFrame, Is.EqualTo(2), "停在最后一帧。");

        animator.Play("attack");
        Assert.That(animator.IsPlaying, Is.True, "播完后同名 Play 必须重新播放。");
        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "重播从第 0 帧开始。");

        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(1), "重播后时间正常推进。");
    }

    [Test]
    public void PlayWhileOneShotStillPlayingDoesNotRestart()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("attack", 4, loop: false));

        animator.Play("attack");
        animator.Tick(0.1f);
        animator.Tick(0.05f);   // 累计 0.15s：第 1 帧，且已积 0.05s 进度
        Assert.That(animator.CurrentFrame, Is.EqualTo(1));

        animator.Play("attack");
        Assert.That(animator.CurrentFrame, Is.EqualTo(1), "正在播放时不得回第 0 帧。");

        // 关键：时间不能被重置。再走 0.05s 必须凑满 0.1s 进入第 2 帧。
        animator.Tick(0.05f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2), "重复 Play 不得重置 frameTimer。");
    }

    [Test]
    public void PlayAfterStopRestartsFromFrameZero()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 8));

        animator.Play("walk");
        animator.Tick(0.3f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(3));

        animator.Stop();
        Assert.That(animator.IsPlaying, Is.False);

        animator.Play("walk");
        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "Stop 之后同名 Play 必须重新播放。");
        Assert.That(animator.IsPlaying, Is.True);
    }

    [Test]
    public void PlayAfterPauseRestartsFromFrameZero()
    {
        // 暂停属于「没在推进」，restart:false 的语义同样是从第 0 帧重播。
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 8));

        animator.Play("walk");
        animator.Tick(0.2f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2));

        animator.Pause();
        animator.Play("walk");

        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "暂停后同名 Play 必须从第 0 帧重播。");
        Assert.That(animator.IsPlaying, Is.True, "重播后必须回到推进状态（解除暂停）。");
    }

    [Test]
    public void PlayOnceKeepsRestartSemantics()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("attack", 4));

        animator.PlayOnce("attack");
        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(1));

        int callbacks = 0;
        animator.PlayOnce("attack", onComplete: () => callbacks++);
        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "PlayOnce 默认 restart:true，正在播放也重来。");

        animator.Tick(0.1f);
        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2), "再走两帧到第 3 帧（下标 2）。");
        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(3), "走到最后一帧（下标 3）。");
        Assert.That(callbacks, Is.EqualTo(0), "此时还没越过末帧，回调不应触发。");
        animator.Tick(0.1f);
        Assert.That(callbacks, Is.EqualTo(1), "越过末帧那一拍，重来那一轮的完成回调必须触发一次。");
    }

    // ------------------------------------------------------------------ 设置修复（OnValidate）

    [Test]
    public void RepairSettingsKeepsNonDefaultCanvasSize()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 2));

        // 设计师手填 320×320：OnValidate 绝不能把它冲回 256×256。
        SetPrivateField(animator, "canvasSize", new Vector2(320f, 320f));

        bool changed = animator.RepairSettings();

        Assert.That(changed, Is.False, "合法值不应被判定为需要修复。");
        Assert.That(GetPrivateField<Vector2>(animator, "canvasSize"), Is.EqualTo(new Vector2(320f, 320f)),
            "合法但非默认的 canvasSize 必须原样保留。");
    }

    [Test]
    public void RepairSettingsKeepsNonDefaultPixelsPerUnit()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 2));

        SetPrivateField(animator, "pixelsPerUnit", 64f);

        animator.RepairSettings();

        Assert.That(GetPrivateField<float>(animator, "pixelsPerUnit"), Is.EqualTo(64f).Within(1e-6f),
            "合法但非默认的 pixelsPerUnit 必须原样保留。");
    }

    [Test]
    public void RepairSettingsFixesOnlyIllegalValues()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 2));

        SetPrivateField(animator, "canvasSize", new Vector2(0f, -5f));
        SetPrivateField(animator, "pixelsPerUnit", 0f);

        bool changed = animator.RepairSettings();

        Assert.That(changed, Is.True, "非法值必须被修复。");
        Assert.That(GetPrivateField<Vector2>(animator, "canvasSize"), Is.EqualTo(new Vector2(256f, 256f)));
        Assert.That(GetPrivateField<float>(animator, "pixelsPerUnit"), Is.EqualTo(100f).Within(1e-6f));

        // NaN / Infinity 也算非法。
        SetPrivateField(animator, "canvasSize", new Vector2(float.NaN, 256f));
        SetPrivateField(animator, "pixelsPerUnit", float.PositiveInfinity);
        Assert.That(animator.RepairSettings(), Is.True);
        Assert.That(GetPrivateField<Vector2>(animator, "canvasSize"), Is.EqualTo(new Vector2(256f, 256f)));
        Assert.That(GetPrivateField<float>(animator, "pixelsPerUnit"), Is.EqualTo(100f).Within(1e-6f));
    }

    [Test]
    public void OnValidateDoesNotClobberLegalCanvasSize()
    {
        // 直接跑 OnValidate（反射调用，EditMode 下不会自动派发）。
        // 注意：EditMode 里 new GameObject 落在活动场景，scene.IsValid() 为 true，
        // 所以这条走的是「有场景」路径；修复块无论在守卫前后都不得冲掉合法值。
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 2));
        SetPrivateField(animator, "canvasSize", new Vector2(320f, 320f));
        SetPrivateField(animator, "pixelsPerUnit", 64f);

        Invoke(animator, "OnValidate");

        Assert.That(GetPrivateField<Vector2>(animator, "canvasSize"), Is.EqualTo(new Vector2(320f, 320f)),
            "OnValidate 不得改写合法的非默认 canvasSize。");
        Assert.That(GetPrivateField<float>(animator, "pixelsPerUnit"), Is.EqualTo(64f).Within(1e-6f),
            "OnValidate 不得改写合法的非默认 pixelsPerUnit。");
    }

    [Test]
    public void OnValidateRepairsIllegalValues()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 2));
        SetPrivateField(animator, "canvasSize", Vector2.zero);
        SetPrivateField(animator, "pixelsPerUnit", -1f);

        Invoke(animator, "OnValidate");

        Assert.That(GetPrivateField<Vector2>(animator, "canvasSize"), Is.EqualTo(new Vector2(256f, 256f)),
            "非法 canvasSize 必须被 OnValidate 修回默认。");
        Assert.That(GetPrivateField<float>(animator, "pixelsPerUnit"), Is.EqualTo(100f).Within(1e-6f),
            "非法 pixelsPerUnit 必须被 OnValidate 修回默认。");
    }

    [Test]
    public void PauseResumeAndStopControlAdvance()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 8));

        animator.Play("walk");
        animator.Pause();
        animator.Tick(1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "暂停期间不推进。");
        Assert.That(animator.IsPlaying, Is.False);

        animator.Resume();
        animator.Tick(0.1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(1));
        Assert.That(animator.IsPlaying, Is.True);

        animator.Stop();
        animator.Tick(1f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(1), "停止后不再推进。");
        Assert.That(animator.IsPlaying, Is.False);
    }

    [Test]
    public void PlaybackSpeedScalesAdvance()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 8));
        SetPrivateField(animator, "playbackSpeed", 2f);

        animator.Play("walk");
        animator.Tick(0.05f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(1), "2 倍速下 0.05s 就顶满一帧的 0.1s。");
    }

    // ------------------------------------------------------------------ 材质写入

    [Test]
    public void PlayWritesMainTextureAndUvRectToPropertyBlock()
    {
        Texture2D atlas = MakeAtlas(768, 256);
        Sprite frame0 = MakeSprite(atlas, new Rect(0f, 0f, 256f, 256f), new Vector2(128f, 0f));
        Sprite frame1 = MakeSprite(atlas, new Rect(256f, 0f, 256f, 256f), new Vector2(128f, 0f));

        var anim = new SpriteAnimationData { name = "walk", fps = 10f, loop = true, frames = new[] { frame0, frame1 } };
        SpriteFrameAnimator animator = CreateAnimator(anim);

        animator.Play("walk");

        var renderer = animator.GetComponent<MeshRenderer>();
        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);

        Assert.That(block.GetTexture(Shader.PropertyToID("_MainTex")), Is.SameAs(atlas),
            "同一动画所有帧共用一张图集，所以贴图是共享的那一张。");

        Vector4 st = block.GetVector(Shader.PropertyToID("_MainTex_ST"));
        Assert.That(st, Is.EqualTo(new Vector4(1f / 3f, 1f, 0f, 0f)), "第 0 帧 = 左三分之一。");

        animator.Tick(0.1f);
        renderer.GetPropertyBlock(block);
        st = block.GetVector(Shader.PropertyToID("_MainTex_ST"));
        Assert.That(st.z, Is.EqualTo(1f / 3f).Within(1e-6f), "换帧只改 offset，贴图不变。");
        Assert.That(block.GetTexture(Shader.PropertyToID("_MainTex")), Is.SameAs(atlas));
    }

    [Test]
    public void AlignGeometryOffNeverTouchesTransform()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 4));
        Transform transform = animator.transform;
        Vector3 scaleBefore = transform.localScale = new Vector3(0.29f, 0.29f, 0.29f);
        Vector3 positionBefore = transform.localPosition = new Vector3(0f, 1.42f, 0f);

        animator.Play("walk");
        animator.Tick(0.5f);

        Assert.That(transform.localScale, Is.EqualTo(scaleBefore), "alignGeometry=false 时绝不碰 scale。");
        Assert.That(transform.localPosition, Is.EqualTo(positionBefore), "alignGeometry=false 时绝不碰 position。");
    }

    [Test]
    public void ClearMaterialOverridesResetsPropertyBlock()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 4));

        animator.Play("walk");
        Assert.That(ReadUvRect(animator), Is.Not.EqualTo(Vector4.zero));

        animator.ClearMaterialOverrides();

        Assert.That(ReadUvRect(animator), Is.EqualTo(Vector4.zero), "清空后属性块回到默认值。");
    }

    // ------------------------------------------------------------------ shader UV 复刻（CPU 侧）

    /// <summary>
    /// <c>Sprite3D.shader</c> 的 <c>ResolveSpriteUV</c> 的 CPU 复刻，用于在没有 GPU 的 EditMode 里
    /// 断言「帧内局部镜像」语义。任何一侧改动都必须同步另一侧。
    /// </summary>
    private static Vector2 ResolveSpriteUvCpu(Vector2 rawUv, Vector4 st, bool flipU, bool flipV, float aspectMode = 0f)
    {
        // 与 shader 一致：tiling 退化时返回常量 offset，不做除法。
        if (Mathf.Abs(st.x) < 1e-6f || Mathf.Abs(st.y) < 1e-6f)
        {
            return new Vector2(st.z, st.w);
        }

        Vector2 uv = new Vector2(rawUv.x * st.x + st.z, rawUv.y * st.y + st.w);

        Vector2 local = new Vector2((uv.x - st.z) / st.x, (uv.y - st.w) / st.y);

        if (flipU) local.x = 1f - local.x;
        if (flipV) local.y = 1f - local.y;

        uv = new Vector2(local.x * st.x + st.z, local.y * st.y + st.w);

        if (aspectMode <= 0.5f)
        {
            return uv;
        }

        throw new NotSupportedException("本次只复刻 Stretch 分支，Aspect 校正不影响帧定位断言。");
    }

    [Test]
    public void ShaderFlipKeepsSingleTextureBehaviourBitIdentical()
    {
        // _MainTex_ST = (1,1,0,0) 时必须逐位退化成旧的 `uv.y = 1 - uv.y`。
        var st = new Vector4(1f, 1f, 0f, 0f);

        for (int i = 0; i <= 10; i++)
        {
            float v = i / 10f;
            for (int j = 0; j <= 10; j++)
            {
                float u = j / 10f;
                Vector2 resolved = ResolveSpriteUvCpu(new Vector2(u, v), st, flipU: false, flipV: true);

                Assert.That(resolved.x, Is.EqualTo(u).Within(1e-6f), "单图时 U 不应被旧逻辑改动。");
                Assert.That(resolved.y, Is.EqualTo(1f - v).Within(1e-6f), "单图时 V 与改动前完全一致。");
            }
        }
    }

    [Test]
    public void ShaderFlipUWithFullRectMatchesWholeSpaceMirror()
    {
        var st = new Vector4(1f, 1f, 0f, 0f);
        Vector2 resolved = ResolveSpriteUvCpu(new Vector2(0.25f, 0.5f), st, flipU: true, flipV: false);

        Assert.That(resolved.x, Is.EqualTo(0.75f).Within(1e-6f), "整图时帧内镜像 == 整空间镜像。");
    }

    [Test]
    public void ShaderFlipUOnAtlasFrameStaysInsideSameFrame()
    {
        // 这是本轮最容易错的地方：1/12 宽的帧、offset k/12，镜像后必须还在第 k 帧。
        const float tiling = 1f / 12f;
        for (int k = 0; k < 12; k++)
        {
            var st = new Vector4(tiling, 1f, k * tiling, 0f);

            // 帧内左边缘（局部 u = 0）镜像后必须落到帧内右边缘（局部 u = 1），而不是别的帧。
            Vector2 leftEdge = ResolveSpriteUvCpu(new Vector2(0f, 0.5f), st, flipU: true, flipV: false);
            Vector2 rightEdge = ResolveSpriteUvCpu(new Vector2(1f, 0.5f), st, flipU: true, flipV: false);

            Assert.That(leftEdge.x, Is.EqualTo(k * tiling + tiling).Within(1e-6f),
                $"第 {k} 帧的左边必须镜到同一帧的右边，不能跳到第 {11 - k} 帧。");
            Assert.That(rightEdge.x, Is.EqualTo(k * tiling).Within(1e-6f));

            // 帧中点镜像后仍是同一个点。
            Vector2 center = ResolveSpriteUvCpu(new Vector2(0.5f, 0.5f), st, flipU: true, flipV: false);
            Assert.That(center.x, Is.EqualTo(k * tiling + tiling * 0.5f).Within(1e-6f));
        }
    }

    [Test]
    public void ShaderFlipUDistinguishesFrameKFromMirroredFrame()
    {
        // 用一个「内容左红右蓝」的帧做判别：翻的是帧内像素，不是帧的索引。
        const float tiling = 1f / 12f;
        const int k = 3;
        var st = new Vector4(tiling, 1f, k * tiling, 0f);

        Vector2 frameNearLeft = ResolveSpriteUvCpu(new Vector2(0.1f, 0.5f), st, flipU: true, flipV: false);
        float expectedWrongFrameCenter = (11 - k) * tiling + tiling * 0.5f;

        Assert.That(frameNearLeft.x, Is.GreaterThan(k * tiling), "必须留在第 k 帧内。");
        Assert.That(frameNearLeft.x, Is.LessThan((k + 1) * tiling));
        Assert.That(Mathf.Abs(frameNearLeft.x - expectedWrongFrameCenter), Is.GreaterThan(tiling),
            "绝不能落到对称的第 11-k 帧。");
    }

    [Test]
    public void ShaderFlipVOnAtlasRowStaysInsideSameRow()
    {
        // 多行图集：V 方向同样必须帧内镜像。
        const float tilingY = 0.25f;
        const int row = 2;
        var st = new Vector4(1f, tilingY, 0f, row * tilingY);

        Vector2 bottom = ResolveSpriteUvCpu(new Vector2(0.5f, 0f), st, flipU: false, flipV: true);
        Vector2 top = ResolveSpriteUvCpu(new Vector2(0.5f, 1f), st, flipU: false, flipV: true);

        Assert.That(bottom.y, Is.EqualTo(row * tilingY + tilingY).Within(1e-6f), "第 2 行底边镜到同一行顶边。");
        Assert.That(top.y, Is.EqualTo(row * tilingY).Within(1e-6f));
    }

    [Test]
    public void ShaderZeroTilingReturnsOffsetInsteadOfGarbage()
    {
        // tiling 为 0 时不能走除法（local 会变成天文数字），必须退化成常量采样 offset。
        var degenerate = new Vector4(0f, 0f, 0.3f, 0.7f);

        Vector2 resolved = ResolveSpriteUvCpu(new Vector2(0.5f, 0.5f), degenerate, flipU: true, flipV: true);

        Assert.That(resolved.x, Is.EqualTo(0.3f).Within(1e-6f), "退化时必须直接返回 offset.x，而不是随机采样点。");
        Assert.That(resolved.y, Is.EqualTo(0.7f).Within(1e-6f), "退化时必须直接返回 offset.y。");

        // 同一 frame 内任意 rawUV 都必须映射到同一个点（常量采样）。
        Vector2 other = ResolveSpriteUvCpu(new Vector2(0.9f, 0.1f), degenerate, flipU: true, flipV: true);
        Assert.That(other, Is.EqualTo(resolved), "退化时整片 quad 应取同一个纹素。");
    }

    // ------------------------------------------------------------------ 真实资产：34 帧裁切偏移全表

    /// <summary>
    /// 一个动画的 34 帧裁切偏移期望表。
    /// 期望值全部是**整数像素**，由 `.aseprite.meta` 的 `animatedSpriteImportData` 里
    /// 每帧 `rect` / `pivot` 直接推出（<c>offsetX = canvasW/2 - pivot.x*rect.w</c>、
    /// <c>offsetY = -pivot.y*rect.h</c>），与本类被测函数无关，所以不是「拿被测函数算期望」。
    /// 数组下标即帧号；长度必须等于该动画帧数。
    /// </summary>
    private sealed class TrimTable
    {
        public string Name;
        public string AssetPath;
        public Vector2[] Offsets;   // 像素
        public Vector4[] Rects;     // (x, y, w, h)，用于脚部锚点不漂移断言
    }

    private static readonly TrimTable[] AllTrimTables =
    {
        new TrimTable
        {
            Name = "zhanli",
            AssetPath = "Assets/Textures/主角动作/待机/gamejamzhujiao_zhanli.aseprite",
            // rect (149,518,130,252) pivot(0.5,-0.003968254) ...
            Offsets = new[]
            {
                new Vector2(63f, 1f), new Vector2(60f, 1f), new Vector2(60f, 1f), new Vector2(59f, 1f),
                new Vector2(59f, 1f), new Vector2(60f, 1f), new Vector2(60f, 1f), new Vector2(63f, 1f)
            },
            Rects = new[]
            {
                new Vector4(149f, 518f, 130f, 252f), new Vector4(4f, 514f, 135f, 249f),
                new Vector4(4f, 771f, 135f, 249f), new Vector4(4f, 4f, 137f, 247f),
                new Vector4(4f, 259f, 137f, 247f), new Vector4(149f, 4f, 135f, 249f),
                new Vector4(149f, 261f, 135f, 249f), new Vector4(292f, 4f, 130f, 252f)
            }
        },
        new TrimTable
        {
            Name = "gongji",
            AssetPath = "Assets/Textures/主角动作/攻击/gamejamzhujiao_gongji.aseprite",
            // 10 种不同 rect、pivot 0.425..0.752，是最容易漂移的一组。
            Offsets = new[]
            {
                new Vector2(63f, 1f), new Vector2(65f, 1f), new Vector2(61f, 1f), new Vector2(24f, 1f),
                new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(22f, 1f), new Vector2(32f, 1f),
                new Vector2(27f, 1f), new Vector2(34f, 1f), new Vector2(32f, 1f), new Vector2(32f, 1f)
            },
            Rects = new[]
            {
                new Vector4(477f, 510f, 130f, 252f), new Vector4(656f, 4f, 130f, 251f),
                new Vector4(477f, 255f, 136f, 247f), new Vector4(477f, 4f, 171f, 243f),
                new Vector4(246f, 482f, 169f, 254f), new Vector4(246f, 744f, 170f, 246f),
                new Vector4(4f, 4f, 234f, 255f), new Vector4(4f, 506f, 223f, 231f),
                new Vector4(4f, 267f, 227f, 231f), new Vector4(246f, 243f, 221f, 231f),
                new Vector4(4f, 745f, 223f, 231f), new Vector4(246f, 4f, 223f, 231f)
            }
        },
        new TrimTable
        {
            Name = "zoulu",
            AssetPath = "Assets/Textures/主角动作/走路/gamejamzhujiao_zoulu.aseprite",
            // 注意 4 帧 pivot.y 恰为 0，offsetY = -0 必须落成 0 而不是 -0.0 的别名问题。
            Offsets = new[]
            {
                new Vector2(51f, 1f), new Vector2(52f, 1f), new Vector2(53f, 0f), new Vector2(52f, 1f),
                new Vector2(51f, 1f), new Vector2(52f, 0f), new Vector2(53f, 0f), new Vector2(52f, 0f)
            },
            Rects = new[]
            {
                new Vector4(300f, 4f, 141f, 249f), new Vector4(300f, 518f, 140f, 250f),
                new Vector4(4f, 264f, 139f, 253f), new Vector4(152f, 4f, 140f, 251f),
                new Vector4(300f, 261f, 141f, 249f), new Vector4(152f, 263f, 140f, 250f),
                new Vector4(4f, 525f, 139f, 253f), new Vector4(4f, 4f, 140f, 252f)
            }
        },
        new TrimTable
        {
            Name = "shouji",
            AssetPath = "Assets/Textures/主角动作/受击/gamejamzhujiao_shouji.aseprite",
            Offsets = new[]
            {
                new Vector2(63f, 1f), new Vector2(63f, 1f), new Vector2(17f, 1f),
                new Vector2(35f, 1f), new Vector2(44f, 1f), new Vector2(54f, 1f)
            },
            Rects = new[]
            {
                new Vector4(196f, 4f, 130f, 252f), new Vector4(196f, 264f, 130f, 252f),
                new Vector4(4f, 4f, 184f, 255f), new Vector4(4f, 267f, 149f, 244f),
                new Vector4(4f, 519f, 148f, 245f), new Vector4(4f, 772f, 136f, 247f)
            }
        }
    };

    /// <summary>
    /// 四个动画共 34 帧的裁切偏移全表断言。期望值硬编码在上面的表里，
    /// 与被测函数完全独立，因此这条测试真正验证了公式本身，而不只是自证。
    /// </summary>
    [Test]
    public void ComputeTrimOffsetMatchesAllThirtyFourFrames()
    {
        int checkedFrames = 0;

        foreach (TrimTable table in AllTrimTables)
        {
            if (!AssetExists(table.AssetPath))
            {
                Assert.Ignore($"资产不存在：{table.AssetPath}");
                return;
            }

            Sprite[] frames = SpriteFrameImportUtility.LoadFramesInOrder(table.AssetPath);

            Assert.That(frames.Length, Is.EqualTo(table.Offsets.Length),
                $"{table.Name} 的帧数必须是 {table.Offsets.Length}。");
            Assert.That(frames.Length, Is.EqualTo(table.Rects.Length),
                $"{table.Name} 的帧数与期望 rect 表长度不一致（测试表写错了）。");

            for (int i = 0; i < frames.Length; i++)
            {
                Vector2 expected = table.Offsets[i];
                Vector2 actual = SpriteFrameMath.ComputeTrimOffset(frames[i], new Vector2(256f, 256f));

                Assert.That(actual.x, Is.EqualTo(expected.x).Within(0.01f),
                    $"{table.Name} Frame_{i} 裁切偏移 X 应为 {expected.x}，实际 {actual.x}。");
                Assert.That(actual.y, Is.EqualTo(expected.y).Within(0.01f),
                    $"{table.Name} Frame_{i} 裁切偏移 Y 应为 {expected.y}，实际 {actual.y}。");

                // 同时核对 textureRect 与表里的 rect 一致，保证期望值与真实资产是同一份数据。
                Rect rect = frames[i].textureRect;
                Vector4 expectedRect = table.Rects[i];
                Assert.That(rect.x, Is.EqualTo(expectedRect.x).Within(0.01f), $"{table.Name} Frame_{i} rect.x");
                Assert.That(rect.y, Is.EqualTo(expectedRect.y).Within(0.01f), $"{table.Name} Frame_{i} rect.y");
                Assert.That(rect.width, Is.EqualTo(expectedRect.z).Within(0.01f), $"{table.Name} Frame_{i} rect.w");
                Assert.That(rect.height, Is.EqualTo(expectedRect.w).Within(0.01f), $"{table.Name} Frame_{i} rect.h");

                checkedFrames++;
            }
        }

        Assert.That(checkedFrames, Is.EqualTo(34), "四个动画合计必须是 34 帧。");
    }

    /// <summary>
    /// 脚部锚点不漂移：按 <see cref="SpriteFrameMath.ComputeLocalPosition"/> 逐帧算出位置后，
    /// 反推「脚底」（画布 y=0 处）在 local space 的 Y。
    ///
    /// 内容框中心相对画布脚底的像素偏移是 <c>trimOffset.y + h/2</c>，换算到世界单位要除 PPU、
    /// 再乘 <c>baseScale.y</c>（<c>ComputeLocalPosition</c> 的最后一乘）。
    /// 所以 <c>feetY = pos.y - (trim.y + h/2) / ppu * baseScale.y</c>，
    /// 34 帧里必须恒等于 <c>basePosition.y</c>，容差 1px（= 1/ppu）。
    ///
    /// 注意不能拿 <c>ComputeLocalScale</c> 的结果当高度：它算的是「相对画布的缩放比」，
    /// 内容框的世界高度是 <c>h / ppu</c>，两者不是一回事。
    /// </summary>
    [Test]
    public void AllThirtyFourFramesKeepFeetAnchorFixed()
    {
        var canvas = new Vector2(256f, 256f);
        const float ppu = 100f;
        var baseScale = new Vector3(1f, 1f, 1f);
        var basePosition = new Vector3(0f, 1.42f, 0f);
        float tolerancePx = 1f;

        int checkedFrames = 0;

        foreach (TrimTable table in AllTrimTables)
        {
            if (!AssetExists(table.AssetPath))
            {
                Assert.Ignore($"资产不存在：{table.AssetPath}");
                return;
            }

            Sprite[] frames = SpriteFrameImportUtility.LoadFramesInOrder(table.AssetPath);
            float referenceFeetY = float.NaN;

            for (int i = 0; i < frames.Length; i++)
            {
                Rect rect = frames[i].textureRect;
                Vector2 trim = SpriteFrameMath.ComputeTrimOffset(frames[i], canvas);
                Vector3 pos = SpriteFrameMath.ComputeLocalPosition(trim, rect, canvas, ppu, baseScale, basePosition);

                // 内容框中心相对脚底的像素偏移 → 世界单位 → 乘 baseScale。
                float centerOffsetPx = trim.y + rect.height * 0.5f;
                float feetY = pos.y - centerOffsetPx / ppu * baseScale.y;

                if (float.IsNaN(referenceFeetY))
                {
                    referenceFeetY = feetY;
                }

                // 漂移量换算回像素再和 1px 比较，报错信息更直观。
                float driftPx = Mathf.Abs(feetY - referenceFeetY) * ppu;

                Assert.That(driftPx, Is.LessThanOrEqualTo(tolerancePx),
                    $"{table.Name} Frame_{i} 的脚底 Y 漂移了 {driftPx:F4}px（{feetY:F6} vs {referenceFeetY:F6}）。");
                checkedFrames++;
            }
        }

        Assert.That(checkedFrames, Is.EqualTo(34));
    }

    /// <summary>
    /// gongji 里 pivot 最极端的两帧（Frame_4 ≈ 0.751、Frame_9 ≈ 0.425），
    /// 单独立断言，避免全表测试被表本身的问题掩盖。
    /// </summary>
    [Test]
    public void GongjiExtremePivotFramesMatchHardcodedOffsets()
    {
        const string path = "Assets/Textures/主角动作/攻击/gamejamzhujiao_gongji.aseprite";
        if (!AssetExists(path))
        {
            Assert.Ignore($"资产不存在：{path}");
            return;
        }

        Sprite[] frames = SpriteFrameImportUtility.LoadFramesInOrder(path);
        Assert.That(frames.Length, Is.EqualTo(12));

        // Frame_4: pivot ≈ 0.7514793 → 裁切偏移 (1, 1)
        Assert.That(frames[4].pivot.x / frames[4].textureRect.width, Is.EqualTo(0.7514793f).Within(1e-4f),
            "Frame_4 的归一化 pivot.x 应约 0.751。");
        Vector2 frame4 = SpriteFrameMath.ComputeTrimOffset(frames[4], new Vector2(256f, 256f));
        Assert.That(frame4.x, Is.EqualTo(1f).Within(0.01f));
        Assert.That(frame4.y, Is.EqualTo(1f).Within(0.01f));

        // Frame_9: pivot ≈ 0.42533937 → 裁切偏移 (34, 1)
        Assert.That(frames[9].pivot.x / frames[9].textureRect.width, Is.EqualTo(0.42533937f).Within(1e-4f),
            "Frame_9 的归一化 pivot.x 应约 0.425。");
        Vector2 frame9 = SpriteFrameMath.ComputeTrimOffset(frames[9], new Vector2(256f, 256f));
        Assert.That(frame9.x, Is.EqualTo(34f).Within(0.01f));
        Assert.That(frame9.y, Is.EqualTo(1f).Within(0.01f));
    }

    // ------------------------------------------------------------------ 真实资产：帧顺序与 canvasSize

    private const string ZhanliPath =
        "Assets/Textures/主角动作/待机/gamejamzhujiao_zhanli.aseprite";

    private const string GongjiPath =
        "Assets/Textures/主角动作/攻击/gamejamzhujiao_gongji.aseprite";

    /// <summary>
    /// 真实 Aseprite 资产的帧填充：数字顺序、帧数、canvasSize 全部对照 brief 里核实过的硬事实。
    /// 这些断言一旦失败，说明「按数字排序」或 pivot/canvasSize 的假设崩了。
    /// </summary>
    [Test]
    public void LoadFramesInOrderUsesNumericOrderOnRealAsset()
    {
        if (!AssetExists(ZhanliPath))
        {
            Assert.Ignore($"资产不存在：{ZhanliPath}");
        }

        int[] indices = SpriteFrameImportUtility.FrameIndicesInOrder(ZhanliPath);

        Assert.That(indices.Length, Is.EqualTo(8), "待机动画是 8 帧。");
        Assert.That(indices, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }),
            "必须按数字升序，而不是字符串序。");
    }

    [Test]
    public void LoadFramesInOrderHandlesTwoDigitFrames()
    {
        if (!AssetExists(GongjiPath))
        {
            Assert.Ignore($"资产不存在：{GongjiPath}");
        }

        int[] indices = SpriteFrameImportUtility.FrameIndicesInOrder(GongjiPath);

        Assert.That(indices.Length, Is.EqualTo(12), "攻击动画是 12 帧。");
        Assert.That(indices, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }),
            "Frame_10 必须排在 Frame_2 之后；字符串排序会把它排到前面。");
    }

    [Test]
    public void ReadCanvasSizeReadsAsepriteImporterField()
    {
        if (!AssetExists(ZhanliPath))
        {
            Assert.Ignore($"资产不存在：{ZhanliPath}");
        }

        Vector2Int canvasSize = SpriteFrameImportUtility.ReadCanvasSize(ZhanliPath);

        Assert.That(canvasSize, Is.EqualTo(new Vector2Int(256, 256)),
            "AsepriteImporter 的 m_CanvasSize 必须是 256×256；读不到会返回 0，本断言会失败。");
    }

    /// <summary>
    /// 真实资产的 pivot 与裁切偏移：用 zhanli 的第 0 帧与第 3 帧交叉验证
    /// 「pivotPx = (canvasW/2 - offsetX, -offsetY)」这条公式，而不是只看人造 Sprite。
    /// </summary>
    [Test]
    public void RealFramePivotsMatchTrimOffsets()
    {
        if (!AssetExists(ZhanliPath))
        {
            Assert.Ignore($"资产不存在：{ZhanliPath}");
        }

        Sprite[] frames = SpriteFrameImportUtility.LoadFramesInOrder(ZhanliPath);
        Assert.That(frames.Length, Is.EqualTo(8));

        // 第 0 帧：rect (149,518,130,252)、pivot (0.5, -0.003968254) → 裁切偏移 (63, 1)。
        Vector2 frame0 = SpriteFrameMath.ComputeTrimOffset(frames[0], new Vector2(256f, 256f));
        Assert.That(frame0.x, Is.EqualTo(63f).Within(0.01f), "zhanli Frame_0 裁切偏移 X。");
        Assert.That(frame0.y, Is.EqualTo(1f).Within(0.01f), "zhanli Frame_0 裁切偏移 Y。");

        // 第 3 帧：rect (4,4,137,247)、pivot (0.50364965, -0.004048583) → 裁切偏移 (59, 1)。
        Vector2 frame3 = SpriteFrameMath.ComputeTrimOffset(frames[3], new Vector2(256f, 256f));
        Assert.That(frame3.x, Is.EqualTo(59f).Within(0.01f), "zhanli Frame_3 裁切偏移 X。");
        Assert.That(frame3.y, Is.EqualTo(1f).Within(0.01f), "zhanli Frame_3 裁切偏移 Y。");

        // 同一动画所有帧共用一张图集，这是「只换 _MainTex_ST 就能切帧」的前提。
        for (int i = 1; i < frames.Length; i++)
        {
            Assert.That(frames[i].texture, Is.SameAs(frames[0].texture), "同一动画必须共用一个图集贴图。");
        }
    }

    private static bool AssetExists(string assetPath) =>
        !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath));
}
