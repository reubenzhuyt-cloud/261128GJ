using ExpeditionAnew.UI.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// BGM 状态机：幂等、淡入淡出、无曲目兜底、选曲不连续重复。
/// 只构造内存 <see cref="AudioLibrary"/>，曲目片段取工程里真实导入的 ogg，
/// 不启动播放、不依赖音频设备。
/// </summary>
public sealed class BgmDirectorTests
{
    private const string ClipFolder = "Assets/Audio/SFX";

    private AudioLibrary library;
    private readonly System.Collections.Generic.List<Object> spawned = new();

    [TearDown]
    public void Cleanup()
    {
        foreach (var obj in spawned)
            if (obj) Object.DestroyImmediate(obj);
        spawned.Clear();
        library = null;
    }

    private static AudioClip LoadClip(string fileName) =>
        AssetDatabase.LoadAssetAtPath<AudioClip>($"{ClipFolder}/{fileName}");

    private AudioClip NewClip(string fileName)
    {
        var clip = LoadClip(fileName);
        Assert.That(clip, Is.Not.Null, $"测试素材 {fileName} 必须存在且导入为 AudioClip。");
        return clip;
    }

    private AudioLibrary NewLibrary(int trackCount)
    {
        library = ScriptableObject.CreateInstance<AudioLibrary>();
        spawned.Add(library);
        var tracks = new MusicTrack[trackCount];
        for (int i = 0; i < trackCount; i++)
            tracks[i] = new MusicTrack { clip = NewClip("pluck_001.ogg"), loop = true, volume = 1f };
        library.Configure(tracks, new SfxEntry[0], new StateEntry[0]);
        return library;
    }

    // ------------------------------------------------------------------ 幂等

    [Test]
    public void RepeatedRequestForSameStateDoesNotRestart()
    {
        var director = new BgmDirector(NewLibrary(3), new RandomBgmSelector(), 42);
        director.Request(BgmState.Explore);
        int track = director.CurrentTrack;
        var clip = director.CurrentClip;

        director.Request(BgmState.Explore);

        Assert.That(director.Current, Is.EqualTo(BgmState.Explore));
        Assert.That(director.CurrentTrack, Is.EqualTo(track), "同状态重复请求不得换曲。");
        Assert.That(director.CurrentClip, Is.SameAs(clip));
    }

    [Test]
    public void RepeatedRequestDoesNotResetFadeProgress()
    {
        var director = new BgmDirector(NewLibrary(2), new RandomBgmSelector(), 7);
        director.Request(BgmState.Explore);
        director.Tick(0.5f);
        float progress = director.FadeProgress;

        director.Request(BgmState.Explore);

        Assert.That(director.FadeProgress, Is.EqualTo(progress).Within(1e-5f),
            "重复请求必须不打断正在进行的淡入。");
    }

    // ------------------------------------------------------------------ 淡入 / 淡出

    [Test]
    public void SwitchingStateFadesInOverOneSecond()
    {
        var director = new BgmDirector(NewLibrary(2), new RandomBgmSelector(), 3);
        director.Request(BgmState.Explore);
        Assert.That(director.IsFading, Is.True, "切状态必须进入淡入。");
        Assert.That(director.FadeProgress, Is.EqualTo(0f), "淡入必须从 0 开始。");

        director.Tick(0.5f);
        Assert.That(director.FadeProgress, Is.EqualTo(0.5f).Within(1e-4f));

        director.Tick(0.5f);
        Assert.That(director.IsFading, Is.False, "累计 1 秒后必须到位。");
        Assert.That(director.FadeProgress, Is.EqualTo(1f));
    }

    [Test]
    public void SilenceFadesOutAndClearsTrack()
    {
        var director = new BgmDirector(NewLibrary(2), new RandomBgmSelector(), 11);
        director.Request(BgmState.Combat);
        director.Tick(1f);
        Assert.That(director.CurrentClip, Is.Not.Null);

        director.Request(BgmState.Silence);
        Assert.That(director.Current, Is.EqualTo(BgmState.Silence));
        Assert.That(director.IsFading, Is.True, "静音必须走淡出，而不是硬切。");

        director.Tick(1f);
        Assert.That(director.IsFading, Is.False);
        Assert.That(director.CurrentTrack, Is.EqualTo(-1), "淡出结束后曲目必须清空。");
        Assert.That(director.CurrentClip, Is.Null);
    }

    [Test]
    public void SilenceFromSilenceDoesNotThrow()
    {
        var director = new BgmDirector(NewLibrary(1), new RandomBgmSelector(), 0);
        Assert.DoesNotThrow(() => director.Request(BgmState.Silence));
        Assert.That(director.IsFading, Is.False, "本来就没声音时不需要淡出。");
        Assert.That(director.CurrentClip, Is.Null);
    }

    [Test]
    public void FadeCompletesExactlyAtOneSecond()
    {
        var director = new BgmDirector(NewLibrary(2), new RandomBgmSelector(), 17);
        director.Request(BgmState.Explore);
        Assert.That(director.IsFading, Is.True);

        director.Tick(1f);

        Assert.That(director.IsFading, Is.False, "满 1 秒后不得仍在淡入。");
        Assert.That(director.FadeProgress, Is.EqualTo(1f));
        Assert.That(director.CurrentClip, Is.Not.Null, "非静音状态到期后曲目必须保留。");
    }

    [Test]
    public void SameTrackAcrossStatesKeepsFadeProgress()
    {
        var lib = ScriptableObject.CreateInstance<AudioLibrary>();
        spawned.Add(lib);
        var clip = NewClip("pluck_001.ogg");
        lib.Configure(
            new[] { new MusicTrack { clip = clip, volume = 1f }, new MusicTrack { clip = clip, volume = 1f } },
            new SfxEntry[0],
            new[]
            {
                new StateEntry { state = BgmState.Explore, trackIndices = new[] { 0 } },
                new StateEntry { state = BgmState.Combat, trackIndices = new[] { 0 } }
            });

        var director = new BgmDirector(lib, new RandomBgmSelector(), 0);
        director.Request(BgmState.Explore);
        director.Tick(0.4f);
        float progress = director.FadeProgress;

        director.Request(BgmState.Combat);

        Assert.That(director.CurrentTrack, Is.EqualTo(0), "两个状态都只映射下标 0。");
        Assert.That(director.FadeProgress, Is.EqualTo(progress).Within(1e-4f),
            "换状态落到同一首时必须续用已有淡入进度，不得从 0 重来（否则听得到音量塌陷）。");
    }

    [Test]
    public void SwitchingToDifferentTrackRestartsFadeIn()
    {
        var lib = ScriptableObject.CreateInstance<AudioLibrary>();
        spawned.Add(lib);
        var a = NewClip("pluck_001.ogg");
        var b = NewClip("click_002.ogg");
        lib.Configure(
            new[] { new MusicTrack { clip = a }, new MusicTrack { clip = b } },
            new SfxEntry[0],
            new[]
            {
                new StateEntry { state = BgmState.Explore, trackIndices = new[] { 0 } },
                new StateEntry { state = BgmState.Combat, trackIndices = new[] { 1 } }
            });

        var director = new BgmDirector(lib, new RandomBgmSelector(), 0);
        director.Request(BgmState.Explore);
        director.Tick(0.6f);

        director.Request(BgmState.Combat);

        Assert.That(director.CurrentTrack, Is.EqualTo(1), "Combat 只映射下标 1。");
        Assert.That(director.IsFading, Is.True);
        Assert.That(director.FadeProgress, Is.EqualTo(0f), "换到另一首必须从 0 重新淡入。");
    }

    // ------------------------------------------------------------------ 兜底

    [Test]
    public void EmptyLibraryStaysSilentWithoutThrowing()
    {
        var director = new BgmDirector(NewLibrary(0), new RandomBgmSelector(), 0);
        Assert.DoesNotThrow(() => director.Request(BgmState.Explore));
        Assert.That(director.Current, Is.EqualTo(BgmState.Explore), "状态仍要记录，便于上层重试。");
        Assert.That(director.CurrentClip, Is.Null);
        Assert.That(director.CurrentTrack, Is.EqualTo(-1));
        Assert.That(director.IsFading, Is.False);
    }

    [Test]
    public void NullLibraryStaysSilentWithoutThrowing()
    {
        var director = new BgmDirector(null, new RandomBgmSelector(), 0);
        Assert.DoesNotThrow(() => director.Request(BgmState.Combat));
        Assert.That(director.CurrentClip, Is.Null);
    }

    [Test]
    public void UnknownStateFallsBackToAllTracks()
    {
        var director = new BgmDirector(NewLibrary(3), new RandomBgmSelector(), 5);
        director.Request(BgmState.Result);
        Assert.That(director.CurrentClip, Is.Not.Null, "没有显式状态映射时必须回退到全部曲目。");
        Assert.That(director.CurrentTrack, Is.InRange(0, 2));
    }

    [Test]
    public void TrackWithoutClipStaysSilent()
    {
        var lib = ScriptableObject.CreateInstance<AudioLibrary>();
        spawned.Add(lib);
        lib.Configure(new[] { new MusicTrack { clip = null }, new MusicTrack { clip = null } },
            new SfxEntry[0], new StateEntry[0]);

        var director = new BgmDirector(lib, new RandomBgmSelector(), 0);
        Assert.DoesNotThrow(() => director.Request(BgmState.Explore));
        Assert.That(director.CurrentClip, Is.Null, "映射到的曲目没有片段时必须保持静音。");
        Assert.That(director.IsFading, Is.False);
        Assert.That(director.IsSilencing, Is.True, "解析不到曲目时淡入目标必须是静音。");
    }

    // ------------------------------------------------------------------ 边缘态

    [Test]
    public void UnresolvableStateRampsDownInsteadOfKeepingOldTrack()
    {
        var lib = ScriptableObject.CreateInstance<AudioLibrary>();
        spawned.Add(lib);
        lib.Configure(
            new[] { new MusicTrack { clip = NewClip("pluck_001.ogg") } },
            new SfxEntry[0],
            new[]
            {
                new StateEntry { state = BgmState.Explore, trackIndices = new[] { 0 } },
                // Combat 显式映射到一个越界下标：ResolveTracks 会回退到全部曲目，
                // 因此这里改用「曲目存在但 clip 为空」的状态来制造解析失败。
                new StateEntry { state = BgmState.Result, trackIndices = new[] { 0 } }
            });

        var director = new BgmDirector(lib, new RandomBgmSelector(), 0);
        director.Request(BgmState.Explore);
        director.Tick(1f);
        Assert.That(director.CurrentClip, Is.Not.Null, "前置：Explore 有曲目在放。");

        // 把唯一曲目的 clip 抹掉，制造「新状态解析不到可播曲目」。
        var tracks = new[] { new MusicTrack { clip = null } };
        lib.Configure(tracks, new SfxEntry[0],
            new[] { new StateEntry { state = BgmState.Combat, trackIndices = new[] { 0 } } });

        director.Request(BgmState.Combat);

        Assert.That(director.IsSilencing, Is.True, "无曲目时必须朝静音淡出，而不是把旧曲留在满音量。");
        Assert.That(director.IsFading, Is.True, "有旧曲在场时必须走淡出，而不是硬切。");
        Assert.That(director.CurrentClip, Is.Not.Null, "淡出期间旧曲仍在，直到淡完才清空。");

        director.Tick(1f);

        Assert.That(director.IsFading, Is.False);
        Assert.That(director.CurrentClip, Is.Null, "淡出结束后旧曲必须清空。");
        Assert.That(director.CurrentTrack, Is.EqualTo(-1));
        Assert.That(director.Current, Is.EqualTo(BgmState.Combat), "状态本身仍记录为新请求的状态。");
    }

    [Test]
    public void SilenceStateIsSilencing()
    {
        var director = new BgmDirector(NewLibrary(2), new RandomBgmSelector(), 0);
        director.Request(BgmState.Silence);
        Assert.That(director.IsSilencing, Is.True, "Silence 状态必须标记为朝静音收。");
    }

    // ------------------------------------------------------------------ 选曲

    [Test]
    public void RandomSelectorNeverRepeatsConsecutively()
    {
        var director = new BgmDirector(NewLibrary(4), new RandomBgmSelector(), 12345);
        var previous = -1;
        var states = new[] { BgmState.Explore, BgmState.Combat, BgmState.Result, BgmState.Explore };

        for (int round = 0; round < 40; round++)
        {
            var state = states[round % states.Length];
            director.Request(BgmState.Silence);
            director.Tick(1f);
            director.Request(state);

            int track = director.CurrentTrack;
            Assert.That(track, Is.Not.EqualTo(previous), $"第 {round} 轮选曲不得与上一首相同。");
            previous = track;
        }
    }

    [Test]
    public void SelectorWithSingleTrackAlwaysReturnsZero()
    {
        var selector = new RandomBgmSelector();
        var rng = new System.Random(1);
        Assert.That(selector.Pick(1, 0, rng), Is.EqualTo(0), "只有一首时只能选它（即使会重复）。");
        Assert.That(selector.Pick(0, -1, rng), Is.EqualTo(-1), "没有曲目时返回 -1。");
    }

    [Test]
    public void SelectorAvoidsCurrentIndex()
    {
        var selector = new RandomBgmSelector();
        var rng = new System.Random(99);
        for (int i = 0; i < 200; i++)
        {
            int picked = selector.Pick(3, 1, rng);
            Assert.That(picked, Is.Not.EqualTo(1), "选曲器必须避开 current。");
            Assert.That(picked, Is.InRange(0, 2));
        }
    }

    [Test]
    public void SameSeedProducesSameTrack()
    {
        var trackA = 0;
        {
            var first = new BgmDirector(NewLibrary(5), new RandomBgmSelector(), 2026);
            first.Request(BgmState.Explore);
            trackA = first.CurrentTrack;
        }

        var secondLibrary = ScriptableObject.CreateInstance<AudioLibrary>();
        spawned.Add(secondLibrary);
        var tracks = new MusicTrack[5];
        for (int i = 0; i < 5; i++) tracks[i] = new MusicTrack { clip = NewClip("click_002.ogg"), volume = 1f };
        secondLibrary.Configure(tracks, new SfxEntry[0], new StateEntry[0]);
        var second = new BgmDirector(secondLibrary, new RandomBgmSelector(), 2026);
        second.Request(BgmState.Explore);

        Assert.That(second.CurrentTrack, Is.EqualTo(trackA), "同一 seed 必须选出同一首。");
    }
}
