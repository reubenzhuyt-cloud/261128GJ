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
/// （<see cref="SpriteAnimationClip"/> / <see cref="SpriteAnimationLibrary"/>）、
/// 播放推进（<see cref="SpriteFrameAnimator"/>）与状态机（<see cref="PlayerAnimationStateMachine"/>）。
///
/// 全部用临时 GameObject / 临时 Texture2D / 临时 ScriptableObject，不依赖场景与 Play Mode。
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

    private SpriteAnimationClip MakeAnimation(
        string id, int frameCount, bool loop = true, float fps = 10f, Texture2D texture = null)
    {
        texture ??= MakeAtlas(256, 256);
        var frames = new Sprite[frameCount];
        for (int i = 0; i < frameCount; i++)
        {
            frames[i] = MakeSprite(texture, new Rect(i % 4 * 64f, i / 4 * 64f, 64f, 64f), new Vector2(32f, 0f));
        }

        SpriteAnimationClip clip = Track(ScriptableObject.CreateInstance<SpriteAnimationClip>());
        clip.id = id;
        clip.frames = frames;
        clip.fps = fps;
        clip.loop = loop;
        return clip;
    }

    private SpriteAnimationLibrary MakeLibrary(string defaultClipId, params SpriteAnimationClip[] clips)
    {
        SpriteAnimationLibrary library = Track(ScriptableObject.CreateInstance<SpriteAnimationLibrary>());
        library.clips = clips;
        library.defaultClipId = defaultClipId;
        return library;
    }

    /// <summary>
    /// 造一个挂着 <c>MeshRenderer + Sprite3D 材质</c> 的宿主并注入动画库。
    /// 宿主先置为 inactive，避免 AddComponent 触发 Awake，让每条用例只由显式调用驱动。
    /// </summary>
    private SpriteFrameAnimator CreateAnimator(params SpriteAnimationClip[] clips)
    {
        return CreateAnimatorWithLibrary(MakeLibrary(clips.Length > 0 ? clips[0].id : null, clips));
    }

    private SpriteFrameAnimator CreateAnimatorWithLibrary(SpriteAnimationLibrary library)
    {
        var host = Track(new GameObject("SpriteFrameAnimatorTestHost", typeof(MeshRenderer), typeof(MeshFilter)));
        host.SetActive(false);

        Material material = Track(new Material(Shader.Find("Expedition/Sprite3D")));
        host.GetComponent<MeshRenderer>().sharedMaterial = material;
        host.GetComponent<MeshFilter>().sharedMesh = Track(MakeQuadMesh());

        var animator = host.AddComponent<SpriteFrameAnimator>();
        SetPrivateField(animator, "library", library);

        Invoke(animator, "Awake");
        return animator;
    }

    /// <summary>
    /// 造一个 local XY 平面的四边形（UV ∈ [0,1]²），与内置 Quad 同构。
    /// 几何补偿靠 mesh 的 UV 基推轴，没有 mesh 就退化成「不动几何」，测试会假通过。
    /// </summary>
    private static Mesh MakeQuadMesh()
    {
        var mesh = new Mesh();
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
            new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
        };
        mesh.uv = new[]
        {
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f)
        };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateNormals();
        return mesh;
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
    public void ComputeUvRectNormalizesSingleRowFrame()
    {
        // 2048×256 的单行贴图（8 列 × 1 行，每帧 256×256），取第 3 帧。
        Vector4 st = SpriteFrameMath.ComputeUvRect(new Rect(768f, 0f, 256f, 256f), new Vector2(2048f, 256f));

        Assert.That(st.x, Is.EqualTo(0.125f).Within(1e-6f), "tilingX = 256 / 2048。");
        Assert.That(st.y, Is.EqualTo(1f).Within(1e-6f), "tilingY = 256 / 256，单行占满整高。");
        Assert.That(st.z, Is.EqualTo(0.375f).Within(1e-6f), "offsetX = 768 / 2048。");
        Assert.That(st.w, Is.EqualTo(0f).Within(1e-6f), "offsetY = 0，单行贴底。");
    }

    [Test]
    public void ComputeUvRectSupportsMultiRowGrid()
    {
        // 1024×1024 的 4 列 × 3 行网格（每帧 256×256），取第 2 行第 2 列那块。
        Vector4 st = SpriteFrameMath.ComputeUvRect(new Rect(512f, 256f, 256f, 256f), new Vector2(1024f, 1024f));

        Assert.That(st.x, Is.EqualTo(0.25f).Within(1e-6f), "tilingX = 256 / 1024。");
        Assert.That(st.y, Is.EqualTo(0.25f).Within(1e-6f), "tilingY = 256 / 1024，多行不再是 1。");
        Assert.That(st.z, Is.EqualTo(0.5f).Within(1e-6f), "offsetX = 512 / 1024。");
        Assert.That(st.w, Is.EqualTo(0.25f).Within(1e-6f), "offsetY = 256 / 1024。");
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
        SpriteAnimationClip anim = MakeAnimation("walk", 4);
        anim.frameDurations = new[] { 0.2f, 0.2f };

        anim.Validate();

        Assert.That(anim.frameDurations, Is.Null, "长度不符说明数据已错位，整组丢弃。");
        Assert.That(anim.DurationOf(0), Is.EqualTo(0.1f).Within(1e-6f), "回落到 1/fps。");
    }

    [Test]
    public void ValidateKeepsDurationsWhenLengthMatches()
    {
        SpriteAnimationClip anim = MakeAnimation("walk", 3);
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
        SpriteAnimationClip anim = Track(ScriptableObject.CreateInstance<SpriteAnimationClip>());
        anim.id = "walk";
        anim.fps = 10f;
        anim.frames = new[]
        {
            MakeSprite(atlas, new Rect(0, 0, 64, 64), Vector2.zero),
            null,
            MakeSprite(atlas, new Rect(64, 0, 64, 64), Vector2.zero)
        };

        anim.Validate();

        Assert.That(anim.FrameCount, Is.EqualTo(2), "空帧必须被剔除。");
        Assert.That(anim.frames[0], Is.Not.Null);
        Assert.That(anim.frames[1], Is.Not.Null);
    }

    [Test]
    public void ValidateRepairsIllegalFps()
    {
        SpriteAnimationClip anim = MakeAnimation("walk", 2);
        anim.fps = 0f;
        anim.Validate();
        Assert.That(anim.fps, Is.EqualTo(10f).Within(1e-6f), "fps <= 0 必须回落到 10。");

        anim.fps = float.NaN;
        anim.Validate();
        Assert.That(anim.fps, Is.EqualTo(10f).Within(1e-6f), "fps = NaN 必须回落到 10。");
    }

    [Test]
    public void DurationOfIsSafeForBadInput()
    {
        SpriteAnimationClip anim = MakeAnimation("x", 0);

        Assert.That(anim.DurationOf(-1), Is.EqualTo(0.1f).Within(1e-6f));
        Assert.That(anim.DurationOf(0), Is.EqualTo(0.1f).Within(1e-6f));
        Assert.That(anim.DurationOf(999), Is.EqualTo(0.1f).Within(1e-6f));

        anim.fps = 0f;
        Assert.That(anim.FallbackFrameDuration, Is.EqualTo(0.1f).Within(1e-6f), "fps 非法时退回 Aseprite 的 100ms。");

        anim.fps = float.NaN;
        Assert.That(anim.FallbackFrameDuration, Is.EqualTo(0.1f).Within(1e-6f));
    }

    // ------------------------------------------------------------------ 动画库

    [Test]
    public void LibraryFindReturnsMatchingClip()
    {
        SpriteAnimationClip idle = MakeAnimation("idle", 2);
        SpriteAnimationClip walk = MakeAnimation("walk", 3);
        SpriteAnimationLibrary library = MakeLibrary("idle", idle, walk);

        Assert.That(library.Find("walk"), Is.SameAs(walk));
        Assert.That(library.Find("idle"), Is.SameAs(idle));
        Assert.That(library.Find("nope"), Is.Null, "未命中必须返回 null。");
        Assert.That(library.Find(null), Is.Null, "null id 必须安全返回 null。");
        Assert.That(library.Find(""), Is.Null, "空串必须安全返回 null。");
    }

    [Test]
    public void LibraryFindSkipsNullEntries()
    {
        SpriteAnimationClip idle = MakeAnimation("idle", 2);
        SpriteAnimationLibrary library = MakeLibrary("idle", null, idle, null);

        Assert.That(library.Find("idle"), Is.SameAs(idle), "null 项必须被跳过而不是抛异常。");
        Assert.That(library.ClipIds, Is.EqualTo(new[] { "idle" }), "ClipIds 只列非空项。");
    }

    [Test]
    public void LibraryRemoveNullEntriesCompactsArray()
    {
        SpriteAnimationClip a = MakeAnimation("a", 1);
        SpriteAnimationClip b = MakeAnimation("b", 1);
        SpriteAnimationLibrary library = MakeLibrary(null, a, null, b);

        bool changed = library.RemoveNullEntries();

        Assert.That(changed, Is.True);
        Assert.That(library.clips, Is.EqualTo(new[] { a, b }));
        Assert.That(library.RemoveNullEntries(), Is.False, "无可剔时不得再报告改动。");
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

        SpriteAnimationClip anim = Track(ScriptableObject.CreateInstance<SpriteAnimationClip>());
        anim.id = "walk";
        anim.fps = 10f;
        anim.loop = true;
        anim.frames = new[] { frame0, frame1 };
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
    public void PlayingNeverTouchesTransformGeometryWhenAlignmentOff()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 4));
        SetPrivateField(animator, "alignGeometry", false);
        Transform t = animator.transform;

        // 立牌在场景里被摆成 (90,0,180) 旋转、非 1 的缩放、抬高到 1.42 的位置。
        t.localRotation = Quaternion.Euler(90f, 0f, 180f);
        t.localPosition = new Vector3(0.3f, 1.42f, -0.17f);
        t.localScale = new Vector3(0.29f, 0.29f, 0.29f);

        Vector3 scale0 = t.localScale;
        Vector3 position0 = t.localPosition;
        Quaternion rotation0 = t.localRotation;
        float scaleZ0 = t.localScale.z;

        animator.Play("walk");

        // 三次采样：起播、推进一帧、再推进一帧。
        for (int sample = 0; sample < 3; sample++)
        {
            Assert.That(t.localScale, Is.EqualTo(scale0), $"第 {sample} 次采样：关闭补偿后播放不得改写 localScale。");
            Assert.That(t.localPosition, Is.EqualTo(position0), $"第 {sample} 次采样：关闭补偿后播放不得改写 localPosition。");
            Assert.That(t.localScale.z, Is.EqualTo(scaleZ0), $"第 {sample} 次采样：关闭补偿后播放不得改写 localScale.z。");
            Assert.That(t.localRotation, Is.EqualTo(rotation0), $"第 {sample} 次采样：关闭补偿后播放不得改写 localRotation。");

            animator.Tick(0.1f);
        }

        // 确认三次采样确实覆盖了不同的帧，否则这条回归锁形同虚设。
        Assert.That(animator.CurrentFrame, Is.EqualTo(3), "三轮 Tick 必须真的推进到了第 3 帧。");
    }

    [Test]
    public void PlayingKeepsTransformWhenFrameFillsCanvas()
    {
        // 预导出等宽 PNG 网格：帧 = canvasSize → 补偿必须恒等，即使 alignGeometry 打开。
        Texture2D atlas = MakeAtlas(512, 256);
        SpriteAnimationClip clip = Track(ScriptableObject.CreateInstance<SpriteAnimationClip>());
        clip.id = "idle";
        clip.fps = 10f;
        clip.loop = true;
        clip.frames = new[]
        {
            MakeSprite(atlas, new Rect(0f, 0f, 256f, 256f), new Vector2(128f, 128f)),
            MakeSprite(atlas, new Rect(256f, 0f, 256f, 256f), new Vector2(128f, 128f))
        };

        SpriteFrameAnimator animator = CreateAnimator(clip);
        SetPrivateField(animator, "alignGeometry", true);

        Transform t = animator.transform;
        t.localPosition = new Vector3(0.3f, 1.42f, -0.17f);
        t.localScale = new Vector3(0.29f, 0.29f, 0.29f);
        Vector3 scale0 = t.localScale;
        Vector3 position0 = t.localPosition;

        animator.Play("idle");
        animator.Tick(0.1f);

        Assert.That(t.localScale, Is.EqualTo(scale0), "帧铺满画布时补偿必须是恒等变换。");
        Assert.That(t.localPosition, Is.EqualTo(position0), "帧铺满画布时不得平移角色。");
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

    // ------------------------------------------------------------------ 几何补偿 / 朝向

    [Test]
    public void UvBasisRecoversPlaneAxes()
    {
        // 内置 Plane：local XZ 平面，uv ∈ [0,1]²，Y 恒 0。
        var vertices = new[]
        {
            new Vector3(-5f, 0f, -5f), new Vector3(5f, 0f, -5f),
            new Vector3(-5f, 0f, 5f), new Vector3(5f, 0f, 5f)
        };
        var uvs = new[]
        {
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f)
        };

        Assert.That(SpriteFrameMath.TryComputeUvBasis(vertices, uvs, out Vector3 du, out Vector3 dv), Is.True);
        Assert.That(du, Is.EqualTo(new Vector3(10f, 0f, 0f)), "+u 沿 local X 走满 10 单位。");
        Assert.That(dv, Is.EqualTo(new Vector3(0f, 0f, 10f)), "+v 沿 local Z 走满 10 单位，Y 不参与。");
    }

    [Test]
    public void CanvasScaleNeverTouchesDepthAxis()
    {
        // Plane 的 UV 基是 (X, Z)：缩放只能落在 X/Z 上，Y（朝向深度）必须原样。
        var baseScale = new Vector3(0.13f, 0.13f, 0.13f);
        Vector3 scale = SpriteFrameMath.ComputeCanvasScale(
            baseScale, new Vector3(10f, 0f, 0f), new Vector3(0f, 0f, 10f),
            SpriteFrameMath.ComputeUvSpan(new Rect(0f, 0f, 130f, 252f), new Vector2(256f, 256f)));

        Assert.That(scale.y, Is.EqualTo(0.13f), "深度轴必须保持基准缩放。");
        Assert.That(scale.x, Is.EqualTo(0.13f * 130f / 256f).Within(1e-5f), "宽度按帧/画布比例。");
        Assert.That(scale.z, Is.EqualTo(0.13f * 252f / 256f).Within(1e-5f), "高度按帧/画布比例。");
    }

    [Test]
    public void CanvasScaleIsIdentityForFullCanvasFrame()
    {
        var baseScale = new Vector3(0.29f, 0.29f, 0.29f);
        Vector3 scale = SpriteFrameMath.ComputeCanvasScale(
            baseScale, new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f),
            SpriteFrameMath.ComputeUvSpan(new Rect(0f, 0f, 256f, 256f), new Vector2(256f, 256f)));

        Assert.That(scale, Is.EqualTo(baseScale), "等宽 PNG 网格的补偿必须是恒等变换。");
    }

    [Test]
    public void UvBasisRejectsDegenerateInput()
    {
        Assert.That(SpriteFrameMath.TryComputeUvBasis(null, null, out _, out _), Is.False);
        Assert.That(SpriteFrameMath.TryComputeUvBasis(new Vector3[0], new Vector2[0], out _, out _), Is.False);

        // 所有 UV 相同（退化四边形）：不能解出基。
        var vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
        var uvs = new[] { Vector2.zero, Vector2.zero, Vector2.zero };
        Assert.That(SpriteFrameMath.TryComputeUvBasis(vertices, uvs, out _, out _), Is.False);
    }

    [Test]
    public void FallbackUvBasisPicksPlaneAndQuadPlanes()
    {
        // 内置 Plane 的 bounds.size = (10, 0, 10)：厚度在 Y，可见平面是 XZ。
        Assert.That(SpriteFrameMath.TryFallbackUvBasis(new Vector3(10f, 0f, 10f), out Vector3 planeU, out Vector3 planeV), Is.True);
        Assert.That(planeU, Is.EqualTo(Vector3.right), "Plane 的屏幕横向是 local X。");
        Assert.That(planeV, Is.EqualTo(Vector3.forward), "Plane 的屏幕纵向是 local Z。");

        // Quad 的 bounds.size = (1, 1, 0)：厚度在 Z，可见平面是 XY。
        Assert.That(SpriteFrameMath.TryFallbackUvBasis(new Vector3(1f, 1f, 0f), out Vector3 quadU, out Vector3 quadV), Is.True);
        Assert.That(quadU, Is.EqualTo(Vector3.right));
        Assert.That(quadV, Is.EqualTo(Vector3.up));

        Assert.That(SpriteFrameMath.TryFallbackUvBasis(Vector3.zero, out _, out _), Is.False, "退化的 bounds 不能猜轴。");
    }

    [Test]
    public void CanvasScaleRestoresFrameAspectRatio()
    {
        // 130×252 的帧铺到 1×1 的 quad 上后，quad 的宽高比必须等于帧的宽高比。
        var baseScale = Vector3.one;
        Vector3 scale = SpriteFrameMath.ComputeCanvasScale(
            baseScale, new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 1f),
            SpriteFrameMath.ComputeUvSpan(new Rect(0f, 0f, 130f, 252f), new Vector2(256f, 256f)));

        Assert.That(scale.x / scale.z, Is.EqualTo(130f / 252f).Within(1e-4f),
            "补偿后 quad 的宽高比必须等于帧的宽高比，否则就是用户说的「拉伸」。");
    }

    [Test]
    public void SetFlipUDrivesShaderPropertyAndKeepsGeometry()
    {
        SpriteFrameAnimator animator = CreateAnimator(MakeAnimation("walk", 4));
        SetPrivateField(animator, "alignGeometry", false);

        Transform t = animator.transform;
        t.localScale = new Vector3(0.29f, 0.29f, 0.29f);
        t.localPosition = new Vector3(0.3f, 1.42f, -0.17f);

        animator.Play("walk");
        animator.SetFlipU(true);

        var block = new MaterialPropertyBlock();
        animator.GetComponent<MeshRenderer>().GetPropertyBlock(block);

        Assert.That(block.GetFloat(Shader.PropertyToID("_FlipU")), Is.EqualTo(1f), "翻 U 走 MPB，不改材质资产。");
        Assert.That(t.localScale, Is.EqualTo(new Vector3(0.29f, 0.29f, 0.29f)), "翻 U 不得改几何。");
        Assert.That(t.localPosition, Is.EqualTo(new Vector3(0.3f, 1.42f, -0.17f)), "翻 U 不得改位置。");

        animator.SetFlipU(false);
        animator.GetComponent<MeshRenderer>().GetPropertyBlock(block);
        Assert.That(block.GetFloat(Shader.PropertyToID("_FlipU")), Is.EqualTo(0f), "可复位。");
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

    // ------------------------------------------------------------------ 状态机

    /// <summary>
    /// 造一个带状态机的宿主（<c>SpriteFrameAnimator</c> 由状态机自动 Require 得到）。
    /// 绑定表用反射写入，避免为测试加公开 setter。
    /// </summary>
    private (SpriteFrameAnimator animator, PlayerAnimationStateMachine machine) CreateStateMachine(
        SpriteAnimationLibrary library, params PlayerAnimationStateMachine.StateBinding[] bindings)
    {
        SpriteFrameAnimator animator = CreateAnimatorWithLibrary(library);
        PlayerAnimationStateMachine machine = animator.gameObject.AddComponent<PlayerAnimationStateMachine>();
        SetPrivateField(machine, "bindings", bindings);
        Invoke(machine, "Awake");
        Invoke(machine, "OnEnable");
        return (animator, machine);
    }

    private static PlayerAnimationStateMachine.StateBinding Bind(
        PlayerAnimationState state, string clipId, bool loop, PlayerAnimationState next)
    {
        return new PlayerAnimationStateMachine.StateBinding
        {
            state = state,
            clipId = clipId,
            loop = loop,
            nextWhenFinished = next
        };
    }

    [Test]
    public void RequestSameStateDoesNotRestart()
    {
        SpriteAnimationLibrary library = MakeLibrary("idle",
            MakeAnimation("idle", 4), MakeAnimation("walk", 4));

        var (animator, machine) = CreateStateMachine(library,
            Bind(PlayerAnimationState.Idle, "idle", true, PlayerAnimationState.Idle),
            Bind(PlayerAnimationState.Walk, "walk", true, PlayerAnimationState.Walk));

        machine.Request(PlayerAnimationState.Idle);
        animator.Tick(0.2f);
        int frameBefore = animator.CurrentFrame;

        int changes = 0;
        machine.StateChanged += (_, _) => changes++;

        machine.Request(PlayerAnimationState.Idle);

        Assert.That(changes, Is.EqualTo(0), "同状态 Request 不得派发 StateChanged。");
        Assert.That(animator.CurrentFrame, Is.EqualTo(frameBefore), "同状态 Request 不得重播回第 0 帧。");
    }

    [Test]
    public void RequestDifferentStatePlaysItsClip()
    {
        SpriteAnimationLibrary library = MakeLibrary("idle",
            MakeAnimation("idle", 4), MakeAnimation("walk", 4));

        var (animator, machine) = CreateStateMachine(library,
            Bind(PlayerAnimationState.Idle, "idle", true, PlayerAnimationState.Idle),
            Bind(PlayerAnimationState.Walk, "walk", true, PlayerAnimationState.Walk));

        machine.Request(PlayerAnimationState.Idle);
        animator.Tick(0.2f);

        PlayerAnimationState from = default;
        PlayerAnimationState to = default;
        machine.StateChanged += (f, t) =>
        {
            from = f;
            to = t;
        };

        machine.Request(PlayerAnimationState.Walk);

        Assert.That(machine.Current, Is.EqualTo(PlayerAnimationState.Walk));
        Assert.That(animator.CurrentClipId, Is.EqualTo("walk"), "状态机必须把 clipId 交给播放器。");
        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "切状态从新 clip 的第 0 帧开始。");
        Assert.That(from, Is.EqualTo(PlayerAnimationState.Idle));
        Assert.That(to, Is.EqualTo(PlayerAnimationState.Walk));
    }

    [Test]
    public void NonLoopStateReturnsToNextWhenFinished()
    {
        SpriteAnimationLibrary library = MakeLibrary("idle",
            MakeAnimation("idle", 2), MakeAnimation("attack", 2, loop: false));

        var (animator, machine) = CreateStateMachine(library,
            Bind(PlayerAnimationState.Idle, "idle", true, PlayerAnimationState.Idle),
            Bind(PlayerAnimationState.Attack, "attack", false, PlayerAnimationState.Idle));

        machine.Request(PlayerAnimationState.Attack);
        Assert.That(machine.Current, Is.EqualTo(PlayerAnimationState.Attack));

        // 2 帧 × 0.1s：再推一格越过末帧触发完成。
        animator.Tick(0.1f);
        Assert.That(machine.Current, Is.EqualTo(PlayerAnimationState.Attack), "还没播完。");
        animator.Tick(0.1f);

        Assert.That(machine.Current, Is.EqualTo(PlayerAnimationState.Idle), "非循环播完必须回到 nextWhenFinished。");
        Assert.That(animator.CurrentClipId, Is.EqualTo("idle"));
    }

    [Test]
    public void MissingClipIdKeepsCurrentState()
    {
        SpriteAnimationLibrary library = MakeLibrary("idle", MakeAnimation("idle", 2));

        var (_, machine) = CreateStateMachine(library,
            Bind(PlayerAnimationState.Idle, "idle", true, PlayerAnimationState.Idle),
            Bind(PlayerAnimationState.Attack, "does_not_exist", false, PlayerAnimationState.Idle));

        machine.Request(PlayerAnimationState.Idle);
        PlayerAnimationState before = machine.Current;

        UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
        try
        {
            machine.Request(PlayerAnimationState.Attack);
        }
        finally
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false;
        }

        Assert.That(machine.Current, Is.EqualTo(before), "找不到 clipId 时必须保持当前状态，不静默切走。");
    }

    [Test]
    public void ForceSameStateRestartsFromFrameZero()
    {
        SpriteAnimationLibrary library = MakeLibrary("idle", MakeAnimation("idle", 4));

        var (animator, machine) = CreateStateMachine(library,
            Bind(PlayerAnimationState.Idle, "idle", true, PlayerAnimationState.Idle));

        machine.Request(PlayerAnimationState.Idle);
        animator.Tick(0.2f);
        Assert.That(animator.CurrentFrame, Is.EqualTo(2));

        machine.Force(PlayerAnimationState.Idle);

        Assert.That(animator.CurrentFrame, Is.EqualTo(0), "Force 即使同状态也要从第 0 帧重播。");
    }

    // ------------------------------------------------------------------ 真实资产：网格填充

    private const string ZhanliPath =
        "Assets/Textures/主角动作/待机/gamejamzhujiao_zhanli.aseprite";

    private const string GongjiPath =
        "Assets/Textures/主角动作/攻击/gamejamzhujiao_gongji.aseprite";

    private const string ZhanliPngPath =
        "Assets/Textures/主角动作/精灵图/gamejamzhujiao_zhanli.png";

    private const string GongjiPngPath =
        "Assets/Textures/主角动作/精灵图/gamejamzhujiao_gongji.png";

    /// <summary>
    /// 预导出 PNG 的网格切片：帧数按「列数」为准，顺序按 rect 阅读顺序，
    /// 单帧尺寸必须是 256×256（未裁切网格）。
    /// </summary>
    [Test]
    public void GridFillReadsSingleRowPngInReadingOrder()
    {
        if (!AssetExists(ZhanliPngPath))
        {
            Assert.Ignore($"资产不存在：{ZhanliPngPath}");
        }

        SpriteFrameImportUtility.GridFrames grid =
            SpriteFrameImportUtility.LoadFramesFromTextureGrid(ZhanliPngPath, 8);

        Assert.That(grid.Frames.Length, Is.EqualTo(8), "2048×256 的 256×256 网格是 8 帧。");
        Assert.That(grid.FrameSize, Is.EqualTo(new Vector2Int(256, 256)), "未裁切网格的单帧恒为 256×256。");

        for (int i = 0; i < grid.Frames.Length; i++)
        {
            Assert.That(grid.Frames[i].rect.x, Is.EqualTo(i * 256f).Within(0.01f),
                $"第 {i} 帧必须按 rect.x 升序排在第 {i} 格。");
            Assert.That(grid.Frames[i].textureRect, Is.EqualTo(new Rect(i * 256f, 0f, 256f, 256f)),
                "PNG 切片必须铺满整格，不带裁切。");
        }
    }

    [Test]
    public void GridFillHandlesTwelveFramePng()
    {
        if (!AssetExists(GongjiPngPath))
        {
            Assert.Ignore($"资产不存在：{GongjiPngPath}");
        }

        SpriteFrameImportUtility.GridFrames grid =
            SpriteFrameImportUtility.LoadFramesFromTextureGrid(GongjiPngPath, 12);

        Assert.That(grid.Frames.Length, Is.EqualTo(12), "3072×256 的 256×256 网格是 12 帧。");
        Assert.That(grid.FrameSize, Is.EqualTo(new Vector2Int(256, 256)));
    }

    [Test]
    public void GridFillDerivesFpsFromSiblingJson()
    {
        if (!AssetExists(ZhanliPngPath))
        {
            Assert.Ignore($"资产不存在：{ZhanliPngPath}");
        }

        Assert.That(SpriteFrameImportUtility.ReadFpsFromSiblingJson(ZhanliPngPath, out float fps), Is.True,
            "Aseprite 导出的同名 .json 里必须有 duration。");
        Assert.That(fps, Is.EqualTo(10f).Within(1e-4f), "duration = 100ms → 10 fps。");
    }

    /// <summary>
    /// 真实 Aseprite 资产的帧填充：数字顺序与帧数，对照核实过的硬事实。
    /// 这些断言一旦失败，说明「按数字排序」崩了。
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
    /// 真实资产的共享图集前提：只换 <c>_MainTex_ST</c> 就能切帧，靠的是同一动画的所有帧
    /// 指向同一张贴图。
    /// </summary>
    [Test]
    public void RealFramesShareSingleTexture()
    {
        if (!AssetExists(ZhanliPath))
        {
            Assert.Ignore($"资产不存在：{ZhanliPath}");
        }

        Sprite[] frames = SpriteFrameImportUtility.LoadFramesInOrder(ZhanliPath);
        Assert.That(frames.Length, Is.EqualTo(8));

        for (int i = 1; i < frames.Length; i++)
        {
            Assert.That(frames[i].texture, Is.SameAs(frames[0].texture), "同一动画必须共用一个图集贴图。");
        }
    }

    /// <summary>
    /// 回归锁：真实 .aseprite clip 的帧是**紧致裁切**，同一 clip 内尺寸不一致 ——
    /// 这说明几何补偿必须打开，否则播放时逐帧拉伸。主角喝药与怪物同源。
    /// </summary>
    [Test]
    public void RealAsepriteClipsHaveUnevenFrameSizes()
    {
        var clips = new[]
        {
            "Assets/Data/Animations/gamejamzhujiao_drink.asset",
            "Assets/Data/Animations/chongzuchiwei_idle.asset",
            "Assets/Data/Animations/gebulingushou_attack.asset",
            "Assets/Data/Animations/yingcong_idle.asset"
        };

        int checkedClips = 0;
        foreach (string path in clips)
        {
            var clip = AssetDatabase.LoadAssetAtPath<SpriteAnimationClip>(path);
            if (clip == null || clip.frames == null || clip.frames.Length < 2)
            {
                continue;
            }

            bool uneven = false;
            Rect first = clip.frames[0].textureRect;
            for (int i = 1; i < clip.frames.Length; i++)
            {
                Rect rect = clip.frames[i].textureRect;
                if (!Mathf.Approximately(rect.width, first.width) ||
                    !Mathf.Approximately(rect.height, first.height))
                {
                    uneven = true;
                    break;
                }
            }

            Assert.That(uneven, Is.True,
                $"{path} 的帧尺寸应当不一致（紧致裁切）；若一致则说明图源已换成等宽网格，" +
                "需要同步检查 alignGeometry 是否还有意义。");
            checkedClips++;
        }

        Assert.That(checkedClips, Is.GreaterThan(0), "至少要有真实 clip 参与校验，否则本用例形同虚设。");
    }

    private static bool AssetExists(string assetPath) =>
        !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath));
}
