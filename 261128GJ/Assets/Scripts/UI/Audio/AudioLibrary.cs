using System;
using UnityEngine;

namespace ExpeditionAnew.UI.Audio
{
    /// <summary>一首 BGM。索引即 <see cref="AudioLibrary"/> 的曲目下标，状态映射用下标引用它。</summary>
    [Serializable]
    public sealed class MusicTrack
    {
        [Tooltip("音乐片段。为空时该曲目退化为静音，运行期只告警不崩。")]
        public AudioClip clip;

        [Tooltip("是否循环。")]
        public bool loop = true;

        [Range(0f, 1f)]
        [Tooltip("单曲音量系数，与全局音乐音量相乘。")]
        public float volume = 1f;
    }

    /// <summary>一个音效 id 对应的音频片段与播放参数。</summary>
    [Serializable]
    public sealed class SfxEntry
    {
        public SfxId id;
        public AudioClip clip;

        [Range(0f, 1f)]
        [Tooltip("单条音量系数，与全局音效音量相乘。")]
        public float volume = 1f;

        [Range(0.1f, 3f)]
        [Tooltip("音高。当前实现不写入 AudioSource.pitch（PlayOneShot 不接受 pitch），仅作资产元数据。")]
        public float pitch = 1f;
    }

    /// <summary>一个 BGM 状态可用的曲目下标集合。空集合表示回退到全部曲目。</summary>
    [Serializable]
    public sealed class StateEntry
    {
        public BgmState state;

        [Tooltip("Music 数组下标。留空表示该状态使用全部曲目。")]
        public int[] trackIndices = Array.Empty<int>();
    }

    /// <summary>
    /// 音频资产表：曲目、音效映射、状态→曲目映射。只做查表，不做播放；
    /// 播放由 <see cref="AudioService"/> + <see cref="BgmDirector"/> 负责。
    ///
    /// 运行时只读：内容由 Editor 工具（<c>Assets/Editor/AudioSetup.cs</c>）或测试通过
    /// <see cref="Configure"/> 写入，避免视图层在运行期改资产。
    /// </summary>
    [CreateAssetMenu(menuName = "Expedition/Audio Library", fileName = "AudioLibrary")]
    public sealed class AudioLibrary : ScriptableObject
    {
        [SerializeField] private MusicTrack[] music = Array.Empty<MusicTrack>();
        [SerializeField] private SfxEntry[] sfx = Array.Empty<SfxEntry>();
        [SerializeField] private StateEntry[] states = Array.Empty<StateEntry>();

        public int TrackCount => music?.Length ?? 0;

        public System.Collections.Generic.IReadOnlyList<MusicTrack> Tracks =>
            music ?? (System.Collections.Generic.IReadOnlyList<MusicTrack>)Array.Empty<MusicTrack>();

        public System.Collections.Generic.IReadOnlyList<SfxEntry> Sfx =>
            sfx ?? (System.Collections.Generic.IReadOnlyList<SfxEntry>)Array.Empty<SfxEntry>();

        public System.Collections.Generic.IReadOnlyList<StateEntry> States =>
            states ?? (System.Collections.Generic.IReadOnlyList<StateEntry>)Array.Empty<StateEntry>();

        /// <summary>按下标取曲目；越界返回 null。</summary>
        public MusicTrack TrackAt(int index) =>
            music != null && index >= 0 && index < music.Length ? music[index] : null;

        /// <summary>按下标取音频片段；越界返回 null。</summary>
        public AudioClip ClipAt(int index) => TrackAt(index)?.clip;

        /// <summary>按 id 查音效；未映射返回 false（调用方应只告警一次并跳过）。</summary>
        public bool TryGetSfx(SfxId id, out AudioClip clip, out float volume, out float pitch)
        {
            clip = null;
            volume = 1f;
            pitch = 1f;
            if (sfx == null) return false;

            for (int i = 0; i < sfx.Length; i++)
            {
                var entry = sfx[i];
                if (entry == null || entry.id != id) continue;
                clip = entry.clip;
                volume = entry.volume;
                pitch = entry.pitch;
                return clip != null;
            }

            return false;
        }

        /// <summary>
        /// 状态 → 曲目下标。显式映射为空（或全部越界）时回退到全部曲目；
        /// <see cref="BgmState.Silence"/> 恒为空，表示不播放。
        /// </summary>
        public int[] ResolveTracks(BgmState state)
        {
            if (state == BgmState.Silence) return Array.Empty<int>();
            int total = TrackCount;

            if (states != null)
            {
                for (int i = 0; i < states.Length; i++)
                {
                    var entry = states[i];
                    if (entry == null || entry.state != state || entry.trackIndices == null) continue;
                    var valid = Filter(entry.trackIndices, total);
                    if (valid.Length > 0) return valid;
                }
            }

            if (total <= 0) return Array.Empty<int>();
            var all = new int[total];
            for (int i = 0; i < total; i++) all[i] = i;
            return all;
        }

        /// <summary>资产写入入口（Editor 工具与测试共用）。运行期不应调用。</summary>
        public void Configure(MusicTrack[] musicTracks, SfxEntry[] sfxEntries, StateEntry[] stateEntries)
        {
            music = musicTracks ?? Array.Empty<MusicTrack>();
            sfx = sfxEntries ?? Array.Empty<SfxEntry>();
            states = stateEntries ?? Array.Empty<StateEntry>();
        }

        private static int[] Filter(int[] indices, int total)
        {
            if (indices.Length == 0 || total <= 0) return Array.Empty<int>();
            int count = 0;
            for (int i = 0; i < indices.Length; i++)
                if (indices[i] >= 0 && indices[i] < total) count++;
            if (count == 0) return Array.Empty<int>();

            var result = new int[count];
            int cursor = 0;
            for (int i = 0; i < indices.Length; i++)
                if (indices[i] >= 0 && indices[i] < total) result[cursor++] = indices[i];
            return result;
        }
    }
}
