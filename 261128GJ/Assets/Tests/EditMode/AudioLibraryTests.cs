using System.Linq;
using ExpeditionAnew.UI.Audio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 音频资产查询：缺失音效返回 false、状态映射为空时回退全部曲目、下标越界不抛。
/// 曲目片段用工程里真实导入的 ogg，音效表用内存构造，不触发任何播放。
/// </summary>
public sealed class AudioLibraryTests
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

    private static AudioClip LoadClip(string fileName)
    {
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{ClipFolder}/{fileName}");
        Assert.That(clip, Is.Not.Null, $"测试素材 {fileName} 必须存在且导入为 AudioClip。");
        return clip;
    }

    private AudioLibrary NewLibrary(MusicTrack[] music, SfxEntry[] sfx, StateEntry[] states)
    {
        library = ScriptableObject.CreateInstance<AudioLibrary>();
        spawned.Add(library);
        library.Configure(music, sfx, states);
        return library;
    }

    private static MusicTrack[] NewTracks(int count)
    {
        var clip = LoadClip("knifeSlice.ogg");
        var tracks = new MusicTrack[count];
        for (int i = 0; i < count; i++) tracks[i] = new MusicTrack { clip = clip };
        return tracks;
    }

    // ------------------------------------------------------------------ TryGetSfx

    [Test]
    public void UnknownSfxIdReturnsFalse()
    {
        var lib = NewLibrary(NewTracks(1),
            new[] { new SfxEntry { id = SfxId.UiClick, clip = LoadClip("click_002.ogg") } },
            System.Array.Empty<StateEntry>());

        Assert.That(lib.TryGetSfx(SfxId.Hit, out var clip, out var volume, out var pitch), Is.False,
            "未映射的 id 必须返回 false。");
        Assert.That(clip, Is.Null);
        Assert.That(volume, Is.EqualTo(1f), "失败时输出参数必须回到安全默认值。");
        Assert.That(pitch, Is.EqualTo(1f));
    }

    [Test]
    public void KnownSfxIdReturnsEntryValues()
    {
        var lib = NewLibrary(NewTracks(1),
            new[]
            {
                new SfxEntry { id = SfxId.Crit, clip = LoadClip("knifeSlice2.ogg"), volume = 0.7f, pitch = 1.2f }
            },
            System.Array.Empty<StateEntry>());

        Assert.That(lib.TryGetSfx(SfxId.Crit, out var clip, out var volume, out var pitch), Is.True);
        Assert.That(clip, Is.Not.Null);
        Assert.That(volume, Is.EqualTo(0.7f).Within(1e-5f));
        Assert.That(pitch, Is.EqualTo(1.2f).Within(1e-5f));
    }

    [Test]
    public void SfxEntryWithoutClipReturnsFalse()
    {
        var lib = NewLibrary(NewTracks(1), new[] { new SfxEntry { id = SfxId.UiPage, clip = null } },
            System.Array.Empty<StateEntry>());

        Assert.That(lib.TryGetSfx(SfxId.UiPage, out var clip, out _, out _), Is.False,
            "映射存在但片段为空时也必须返回 false，让调用方告警跳过。");
        Assert.That(clip, Is.Null);
    }

    [Test]
    public void EmptySfxTableReturnsFalse()
    {
        var lib = NewLibrary(NewTracks(1), System.Array.Empty<SfxEntry>(), System.Array.Empty<StateEntry>());
        Assert.That(lib.TryGetSfx(SfxId.Victory, out _, out _, out _), Is.False);
    }

    // ------------------------------------------------------------------ ResolveTracks

    [Test]
    public void EmptyStateMappingFallsBackToAllTracks()
    {
        var lib = NewLibrary(NewTracks(3), System.Array.Empty<SfxEntry>(), System.Array.Empty<StateEntry>());

        var tracks = lib.ResolveTracks(BgmState.Explore);
        Assert.That(tracks, Is.EqualTo(new[] { 0, 1, 2 }), "空映射必须回退到全部曲目。");
    }

    [Test]
    public void ExplicitStateMappingIsRespected()
    {
        var lib = NewLibrary(NewTracks(3), System.Array.Empty<SfxEntry>(),
            new[] { new StateEntry { state = BgmState.Combat, trackIndices = new[] { 2 } } });

        Assert.That(lib.ResolveTracks(BgmState.Combat), Is.EqualTo(new[] { 2 }));
        Assert.That(lib.ResolveTracks(BgmState.Explore), Is.EqualTo(new[] { 0, 1, 2 }),
            "未映射的状态仍回退到全部曲目。");
    }

    [Test]
    public void OutOfRangeIndicesAreFiltered()
    {
        var lib = NewLibrary(NewTracks(2), System.Array.Empty<SfxEntry>(),
            new[] { new StateEntry { state = BgmState.Result, trackIndices = new[] { 0, 5, -1, 1 } } });

        Assert.That(lib.ResolveTracks(BgmState.Result), Is.EqualTo(new[] { 0, 1 }),
            "越界下标必须被过滤，而不是抛异常。");
    }

    [Test]
    public void AllIndicesOutOfRangeFallsBackToAllTracks()
    {
        var lib = NewLibrary(NewTracks(2), System.Array.Empty<SfxEntry>(),
            new[] { new StateEntry { state = BgmState.Combat, trackIndices = new[] { 9, 42 } } });

        Assert.That(lib.ResolveTracks(BgmState.Combat), Is.EqualTo(new[] { 0, 1 }),
            "映射全无效时回退到全部曲目，避免整档静音。");
    }

    [Test]
    public void SilenceAlwaysResolvesToEmpty()
    {
        var lib = NewLibrary(NewTracks(3), System.Array.Empty<SfxEntry>(), System.Array.Empty<StateEntry>());
        Assert.That(lib.ResolveTracks(BgmState.Silence), Is.Empty, "Silence 恒为空。");
    }

    [Test]
    public void EmptyLibraryResolvesToEmpty()
    {
        var lib = NewLibrary(System.Array.Empty<MusicTrack>(), System.Array.Empty<SfxEntry>(),
            System.Array.Empty<StateEntry>());
        Assert.That(lib.ResolveTracks(BgmState.Explore), Is.Empty);
        Assert.That(lib.TrackCount, Is.Zero);
    }

    // ------------------------------------------------------------------ ClipAt

    [Test]
    public void ClipAtHandlesOutOfRange()
    {
        var lib = NewLibrary(NewTracks(2), System.Array.Empty<SfxEntry>(), System.Array.Empty<StateEntry>());

        Assert.That(lib.ClipAt(0), Is.Not.Null);
        Assert.That(lib.ClipAt(-1), Is.Null);
        Assert.That(lib.ClipAt(2), Is.Null);
    }

    [Test]
    public void TrackAtSkipsNullEntries()
    {
        var tracks = NewTracks(2);
        tracks[1] = null;
        var lib = NewLibrary(tracks, System.Array.Empty<SfxEntry>(), System.Array.Empty<StateEntry>());

        Assert.That(lib.TrackCount, Is.EqualTo(2), "空元素仍然占位，下标不能错位。");
        Assert.That(lib.TrackAt(1), Is.Null);
        Assert.That(lib.ClipAt(1), Is.Null);
    }

    // ------------------------------------------------------------------ 真实素材

    [Test]
    public void EveryMappedSfxFileImportsAsClip()
    {
        var expected = new (string file, SfxId id)[]
        {
            ("click_002.ogg", SfxId.UiClick),
            ("bookFlip1.ogg", SfxId.UiPage),
            ("confirmation_001.ogg", SfxId.UiConfirm),
            ("back_001.ogg", SfxId.UiBack),
            ("toggle_001.ogg", SfxId.UiToggle),
            ("knifeSlice.ogg", SfxId.Hit),
            ("knifeSlice2.ogg", SfxId.Crit),
            ("chop.ogg", SfxId.HeroHurt),
            ("cloth4.ogg", SfxId.EnemyKilled),
            ("handleCoins.ogg", SfxId.Drop),
            ("doorOpen_1.ogg", SfxId.Descend),
            ("jingles_STEEL00.ogg", SfxId.Victory),
            ("jingles_SAX00.ogg", SfxId.Defeat)
        };

        Assert.That(expected.Length, Is.EqualTo(System.Enum.GetValues(typeof(SfxId)).Length),
            "映射表必须覆盖 SfxId 的每一个值，不多不少。");

        var entries = expected
            .Select(pair => new SfxEntry { id = pair.id, clip = LoadClip(pair.file) })
            .ToArray();
        var lib = NewLibrary(NewTracks(1), entries, System.Array.Empty<StateEntry>());

        foreach (var (file, id) in expected)
        {
            Assert.That(lib.TryGetSfx(id, out var clip, out _, out _), Is.True, $"{id} 未映射（{file}）。");
            Assert.That(clip, Is.Not.Null);
            Assert.That(clip.name, Is.EqualTo(System.IO.Path.GetFileNameWithoutExtension(file)));
        }
    }

    [Test]
    public void ShippedLibraryCoversEverySfxId()
    {
        var lib = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioLibrary>(
            "Assets/Data/Audio/AudioLibrary.asset");
        Assert.That(lib, Is.Not.Null, "AudioLibrary.asset 必须存在（由 Expedition/Audio/Setup 生成）。");

        foreach (SfxId id in System.Enum.GetValues(typeof(SfxId)))
            Assert.That(lib.TryGetSfx(id, out var clip, out _, out _), Is.True, $"资产里缺少 {id}。");
    }
}
