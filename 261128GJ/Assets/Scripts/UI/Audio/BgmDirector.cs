using System;
using ExpeditionAnew.Data;
using UnityEngine;
using Random = System.Random;

namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// BGM 的纯逻辑状态机：不持有 <see cref="AudioSource"/>，只决定「现在该放哪首、淡入到几分」。
    /// 具体的交叉淡入由 <see cref="AudioService"/> 按 <see cref="FadeProgress"/> 写两个 AudioSource。
    ///
    /// 规则：
    /// <list type="bullet">
    /// <item>同状态重复 <see cref="Request"/> 是幂等的，不会重播。</item>
    /// <item>换曲从 0 起淡入，默认 <see cref="DefaultFadeSeconds"/> 秒到位。</item>
    /// <item>换状态但选到同一首时**保留**已有淡入进度，不重头淡入（否则会听到一次音量塌陷）。</item>
    /// <item><see cref="BgmState.Silence"/> 只淡出，不选新曲；淡完后清空曲目。</item>
    /// <item>状态没有任何可播曲目时，只 <c>GameLog.Warn</c> 一次并保持静音。</item>
    /// </list>
    /// </summary>
    public sealed class BgmDirector
    {
        /// <summary>默认交叉淡入时长（秒）。</summary>
        public const float DefaultFadeSeconds = 1f;

        private readonly AudioLibrary library;
        private readonly IBgmSelector selector;
        private readonly Random rng;
        private readonly float fadeSeconds;

        private BgmState state = BgmState.Silence;
        private int currentTrack = -1;
        private int lastTrack = -1;
        private AudioClip currentClip;
        private bool fading;
        private float fadeElapsed;
        private BgmState fadeTarget = BgmState.Silence;
        private bool warnedNoTrack;

        public BgmDirector(AudioLibrary library, IBgmSelector selector = null, int seed = 0,
            float fadeSeconds = DefaultFadeSeconds)
            : this(library, selector, new Random(seed), fadeSeconds)
        {
        }

        /// <summary>测试专用：直接注入随机源，保证选曲可复现。</summary>
        public BgmDirector(AudioLibrary library, IBgmSelector selector, Random rng,
            float fadeSeconds = DefaultFadeSeconds)
        {
            this.library = library;
            this.selector = selector ?? new RandomBgmSelector();
            this.rng = rng ?? new Random(0);
            this.fadeSeconds = fadeSeconds > 0f ? fadeSeconds : DefaultFadeSeconds;
        }

        /// <summary>交叉淡入时长（秒）。</summary>
        public float FadeSeconds => fadeSeconds;

        /// <summary>当前逻辑状态（<see cref="Request"/> 的目标态，不是淡入中的中间态）。</summary>
        public BgmState Current => state;

        /// <summary>当前曲目下标；无曲目为 -1。</summary>
        public int CurrentTrack => currentTrack;

        /// <summary>当前音频片段；静音时为 null。</summary>
        public AudioClip CurrentClip => currentClip;

        /// <summary>是否正在淡入/淡出。</summary>
        public bool IsFading => fading;

        /// <summary>
        /// 当前是否朝着「静音」淡出：<see cref="BgmState.Silence"/> 本身，
        /// 或新状态解析不到任何可播曲目（此时保留旧曲淡出，不把它留在满音量）。
        /// </summary>
        public bool IsSilencing => fadeTarget == BgmState.Silence;

        /// <summary>淡入进度 0..1；不在淡入时为 1（表示「已经到位」）。</summary>
        public float FadeProgress => fading ? AudioMath.FadeAlpha(fadeElapsed, fadeSeconds) : 1f;

        /// <summary>
        /// 请求切到某个状态。与当前状态相同时什么都不做（不重播、不打断淡入）。
        /// </summary>
        public void Request(BgmState requested)
        {
            if (requested == state) return;

            state = requested;
            fadeTarget = requested;

            if (requested == BgmState.Silence)
            {
                fadeElapsed = 0f;
                fading = currentClip != null;
                if (!fading) currentTrack = -1;
                return;
            }

            int[] tracks = library != null ? library.ResolveTracks(requested) : Array.Empty<int>();
            if (tracks.Length == 0)
            {
                WarnOnce($"状态 {requested} 没有可播曲目，BGM 保持静音。");
                BeginSilenceOut();
                return;
            }

            int previous = MapCurrent(tracks, currentTrack >= 0 ? currentTrack : lastTrack);
            int picked = selector.Pick(tracks.Length, previous, rng);
            if (picked < 0 || picked >= tracks.Length)
            {
                WarnOnce($"状态 {requested} 选曲失败，BGM 保持静音。");
                BeginSilenceOut();
                return;
            }

            int nextTrack = tracks[picked];
            var nextClip = library?.ClipAt(nextTrack);
            if (nextClip == null)
            {
                WarnOnce($"状态 {requested} 的曲目 {nextTrack} 没有音频片段，BGM 保持静音。");
                BeginSilenceOut();
                return;
            }

            // 换状态但落到同一首：保留当前淡入进度，不重头淡入（否则会听到一次音量塌陷）。
            bool sameClip = nextTrack == currentTrack && ReferenceEquals(nextClip, currentClip);
            if (!sameClip) fadeElapsed = 0f;

            currentTrack = nextTrack;
            lastTrack = nextTrack;
            currentClip = nextClip;
            fading = true;
        }

        /// <summary>推进淡入/淡出。到达终点后 <see cref="IsFading"/> 变 false。</summary>
        public void Tick(float deltaSeconds)
        {
            if (!fading) return;

            fadeElapsed += Mathf.Max(0f, deltaSeconds);
            if (fadeElapsed < fadeSeconds) return;

            fadeElapsed = fadeSeconds;
            fading = false;
            if (fadeTarget == BgmState.Silence)
            {
                currentTrack = -1;
                currentClip = null;
            }
        }

        /// <summary>当前曲目在给定候选表里的下标；不在表内返回 -1（让选曲器不受旧曲目干扰）。</summary>
        private static int MapCurrent(int[] tracks, int track)
        {
            if (track < 0) return -1;
            for (int i = 0; i < tracks.Length; i++)
                if (tracks[i] == track) return i;
            return -1;
        }

        /// <summary>
        /// 新状态没有任何可播曲目：把 <see cref="fadeTarget"/> 指向静音并开始淡出，
        /// 旧曲不会停在满音量。没有旧曲时直接落到静音（无声音可淡）。
        /// </summary>
        private void BeginSilenceOut()
        {
            fadeTarget = BgmState.Silence;
            fadeElapsed = 0f;
            fading = currentClip != null;
            if (fading) return;

            currentTrack = -1;
            currentClip = null;
        }

        private void WarnOnce(string message)
        {
            if (warnedNoTrack) return;
            warnedNoTrack = true;
            GameLog.WarnAlways(LogCategory.UI, "[BgmDirector] " + message);
        }
    }
}
