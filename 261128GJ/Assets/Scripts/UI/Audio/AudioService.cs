using System.Collections.Generic;
using ExpeditionAnew.Data;
using UnityEngine;
using UnityEngine.Audio;

namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// 运行期音频服务：把 <see cref="BgmDirector"/> 的纯逻辑结果写进两个 <see cref="AudioSource"/>
    /// 做交叉淡入，并把一次性音效交给 <c>PlayOneShot</c>。
    ///
    /// 所有引用都由场景/预制体序列化注入，**绝不**运行时建对象或 <c>Resources.Load</c>（AGENTS.md §9）。
    /// 引用缺失时只 <c>GameLog.Warn</c> 一次并停用对应子系统，不影响游戏逻辑。
    ///
    /// 注意：<c>PlayOneShot</c> 不接受 pitch，因此 <see cref="SfxEntry.pitch"/> 目前只作为资产元数据，
    /// 不改写 <c>AudioSource.pitch</c>（改写会串到同帧其它音效）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioService : MonoBehaviour
    {
        [Header("资产")]
        [SerializeField] private AudioLibrary library;

        [Tooltip("音频混音器。为空时退化为直接写 AudioSource.volume（音乐）与音效开关（音效）。")]
        [SerializeField] private AudioMixer mixer;

        [Header("输出")]
        [SerializeField] private AudioSource musicA;
        [SerializeField] private AudioSource musicB;
        [SerializeField] private AudioSource sfx;

        [Header("混音器参数名")]
        [SerializeField] private string musicParam = "MusicVolume";
        [SerializeField] private string sfxParam = "SfxVolume";

        [Tooltip("混音器分组名。音频源会被路由到这两个分组；找不到分组时只告警一次，不影响播放。")]
        [SerializeField] private string musicGroupName = "Music";

        [SerializeField] private string sfxGroupName = "SFX";

        [Header("调参")]
        [Tooltip("交叉淡入时长（秒）。")]
        [SerializeField] private float crossfadeSeconds = 1f;

        [Tooltip("同一音效两次播放的最小间隔（秒），防止一帧内多次命中糊成噪音。")]
        [SerializeField] private float sfxMinInterval = 0.06f;

        [Tooltip("BGM 选曲随机种子。0 表示使用固定默认种子（可复现）。")]
        [SerializeField] private int randomSeed;

        private BgmDirector director;
        private readonly HashSet<SfxId> warnedSfx = new();
        private readonly SfxThrottle throttle = new();
        private bool warnedLibrary;
        private bool warnedMusicSource;
        private bool warnedSfxSource;
        private bool warnedMixer;
        private bool bgmReady;
        private bool sfxReady;

        private float music01 = 1f;
        private bool sfxEnabled = true;

        /// <summary>正在淡出的槽位（0 = musicA，1 = musicB），-1 表示没有。</summary>
        private int fadingSlot = -1;
        private float fadingBase;

        /// <summary>当前承载 BGM 的槽位，-1 表示静音。</summary>
        private int activeSlot = -1;
        private float activeBase;

        /// <summary>已启动的曲目下标，用于幂等：同一首不重复启动。</summary>
        private int appliedTrack = -1;

        /// <summary>当前活动槽位是否仍处在淡入阶段；淡入到位后置 false，直接写满音量。</summary>
        private bool activeFadeIn;

        public BgmState CurrentState => director?.Current ?? BgmState.Silence;
        public float MusicVolume01 => music01;
        public bool SoundEffectsEnabled => sfxEnabled;
        public bool BgmReady => bgmReady;
        public bool SfxReady => sfxReady;

        private void Awake()
        {
            if (library == null) WarnOnce(ref warnedLibrary, "AudioLibrary 引用为空，音频整体停用。");
            if (musicA == null || musicB == null)
                WarnOnce(ref warnedMusicSource, "musicA/musicB 未接线，BGM 停用。");
            if (sfx == null) WarnOnce(ref warnedSfxSource, "sfx AudioSource 未接线，音效停用。");
            if (mixer == null)
                WarnOnce(ref warnedMixer, "mixer 引用为空，改用 AudioSource.volume 控制音量。");

            bgmReady = library != null && musicA != null && musicB != null;
            sfxReady = library != null && sfx != null;

            director = new BgmDirector(library, new RandomBgmSelector(), new System.Random(randomSeed),
                Mathf.Max(0.01f, crossfadeSeconds));
            RouteMixerGroups();
            ApplyMixerVolumes();
        }

        /// <summary>
        /// 把三个 AudioSource 路由到 mixer 的 Music / SFX 分组。
        /// mixer 的暴露参数只作用于进入该分组的信号，不路由的话音量参数等于没生效。
        /// 分组找不到时只告警一次并保留默认（Master）路由，播放照常。
        /// </summary>
        private void RouteMixerGroups()
        {
            if (mixer == null) return;

            var musicGroup = FindGroup(musicGroupName);
            var sfxGroup = FindGroup(sfxGroupName);
            if (musicGroup == null && !string.IsNullOrEmpty(musicGroupName))
                GameLog.WarnAlways(LogCategory.UI,
                    $"[AudioService] mixer 里找不到分组「{musicGroupName}」，音乐音量参数不会生效。");
            if (sfxGroup == null && !string.IsNullOrEmpty(sfxGroupName))
                GameLog.WarnAlways(LogCategory.UI,
                    $"[AudioService] mixer 里找不到分组「{sfxGroupName}」，音效音量参数不会生效。");

            if (musicGroup != null)
            {
                if (musicA != null) musicA.outputAudioMixerGroup = musicGroup;
                if (musicB != null) musicB.outputAudioMixerGroup = musicGroup;
            }

            if (sfxGroup != null && sfx != null) sfx.outputAudioMixerGroup = sfxGroup;
        }

        /// <summary>在 mixer 的分组树里按名字找分组；找不到返回 null。只读遍历，不改任何东西。</summary>
        private UnityEngine.Audio.AudioMixerGroup FindGroup(string groupName)
        {
            if (mixer == null || string.IsNullOrEmpty(groupName)) return null;
            var groups = mixer.FindMatchingGroups(groupName);
            if (groups == null) return null;
            for (int i = 0; i < groups.Length; i++)
                if (groups[i] != null && groups[i].name == groupName) return groups[i];
            return groups.Length > 0 ? groups[0] : null;
        }

        /// <summary>
        /// 应用玩家偏好：<paramref name="musicVolume01"/> 为 0..1 线性音乐音量，<paramref name="enabled"/> 为音效开关。
        /// 有 mixer 时写暴露参数（线性转 dB），没有时退化为 <c>AudioSource.volume</c> 与音效开关。
        /// </summary>
        public void ApplyProfile(float musicVolume01, bool enabled)
        {
            music01 = Mathf.Clamp01(musicVolume01);
            sfxEnabled = enabled;
            ApplyMixerVolumes();
        }

        /// <summary>请求一个 BGM 状态。同状态重复请求不重播（由 <see cref="BgmDirector"/> 保证）。</summary>
        public void RequestBgm(BgmState state)
        {
            if (director == null) return;
            director.Request(state);

            // Director 若朝静音收（Silence，或新状态解析不到可播曲目），旧曲必须进淡出槽位，
            // 否则它会停在满音量。先判这个，再判曲目。
            if (director.IsSilencing)
            {
                BeginSilenceOut();
                return;
            }

            int track = director.CurrentTrack;
            if (track < 0 || director.CurrentClip == null)
            {
                BeginSilenceOut();
                return;
            }

            if (track == appliedTrack)
            {
                // 曲目没变（例如 Silence 淡出中途又切回原状态）：把正在淡出的槽位复活，避免静音到底。
                if (activeSlot < 0 && fadingSlot >= 0)
                {
                    activeSlot = fadingSlot;
                    activeBase = fadingBase;
                    fadingSlot = -1;
                    activeFadeIn = director.IsFading;
                    Slot(activeSlot).Play();
                }

                return;
            }

            appliedTrack = track;
            if (!bgmReady) return;

            // 新槽位 = 当前不在承载 BGM 的那一个；若它还在淡出，先停掉复用。
            int nextSlot = activeSlot == 0 ? 1 : 0;
            if (fadingSlot == nextSlot)
            {
                Slot(fadingSlot).Stop();
                fadingSlot = -1;
            }

            var entry = library.TrackAt(track);
            var target = Slot(nextSlot);
            target.Stop();
            target.clip = director.CurrentClip;
            target.loop = entry == null || entry.loop;
            target.volume = 0f;
            target.Play();

            if (activeSlot >= 0)
            {
                fadingSlot = activeSlot;
                fadingBase = activeBase;
            }

            activeSlot = nextSlot;
            activeFadeIn = true;
            activeBase = entry != null ? Mathf.Clamp01(entry.volume) : 1f;
        }

        /// <summary>
        /// 把当前活动曲目挪进「淡出槽位」，由 <see cref="ApplyBgmGains"/> 按进度衰减到 0。
        /// 没有活动曲目时什么都不做（本来就没声音可收）。
        /// </summary>
        private void BeginSilenceOut()
        {
            if (!director.IsFading) appliedTrack = -1;
            if (activeSlot < 0) return;

            if (fadingSlot >= 0) Slot(fadingSlot).Stop();
            fadingSlot = activeSlot;
            fadingBase = activeBase;
            activeSlot = -1;
            activeBase = 1f;
            activeFadeIn = false;
        }

        /// <summary>
        /// 播放一次性音效。节流**按 id 独立**（见 <see cref="SfxThrottle"/>）：同帧不同 id 都放行，
        /// 同 id 在 <see cref="sfxMinInterval"/> 内只放行一次。未映射的 id 只告警一次并跳过。
        /// </summary>
        public void Play(SfxId id)
        {
            if (!sfxReady) return;
            if (mixer == null && sfx.volume <= 0f) return;
            if (!library.TryGetSfx(id, out var clip, out var volume, out _))
            {
                WarnSfx(id);
                return;
            }

            float now = Time.unscaledTime;
            if (!throttle.CanPlay(id, sfxEnabled, now, sfxMinInterval)) return;

            throttle.Mark(id, now);
            sfx.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private void Update()
        {
            if (director == null) return;
            director.Tick(Time.unscaledDeltaTime);
            if (bgmReady) ApplyBgmGains();
        }

        /// <summary>按 <see cref="BgmDirector.FadeProgress"/> 写两个槽位的音量。</summary>
        private void ApplyBgmGains()
        {
            float progress = director.IsFading ? director.FadeProgress : 1f;
            bool finished = !director.IsFading;

            if (fadingSlot >= 0)
            {
                var fading = Slot(fadingSlot);
                fading.volume = GainFor(1f - progress, fadingBase);
                if (finished || fadingSlot == activeSlot)
                {
                    fading.Stop();
                    fadingSlot = -1;
                }
            }

            bool silent = director.IsSilencing;
            if (silent && finished) appliedTrack = -1;
            if (finished) activeFadeIn = false;

            if (activeSlot < 0) return;

            var active = Slot(activeSlot);
            float crossfade = silent ? 1f - progress : activeFadeIn ? progress : 1f;
            active.volume = GainFor(crossfade, activeBase);
            if (silent && finished)
            {
                active.Stop();
                activeSlot = -1;
                activeBase = 1f;
                activeFadeIn = false;
            }
        }

        /// <summary>交叉淡入系数 × 单曲系数；无 mixer 时再乘全局音乐音量。</summary>
        private float GainFor(float crossfade, float baseVolume)
        {
            float gain = Mathf.Clamp01(crossfade * baseVolume);
            if (mixer == null) gain *= music01;
            return gain;
        }

        private AudioSource Slot(int index) => index == 0 ? musicA : musicB;

        private void ApplyMixerVolumes()
        {
            if (mixer != null)
            {
                if (!string.IsNullOrEmpty(musicParam))
                    mixer.SetFloat(musicParam, AudioMath.LinearToDecibel(music01));
                if (!string.IsNullOrEmpty(sfxParam))
                    mixer.SetFloat(sfxParam, sfxEnabled ? 0f : AudioMath.MinDecibel);
                return;
            }

            // 没有 mixer 时退化为直接写 AudioSource：音乐音量与音效开关各自落到音量上。
            if (sfx != null) sfx.volume = sfxEnabled ? 1f : 0f;
            if (bgmReady) RefreshBgmGainWithoutMixer();
        }

        /// <summary>无 mixer 时把全局音乐音量立刻写进两个音乐槽位，不等下一帧。</summary>
        private void RefreshBgmGainWithoutMixer()
        {
            float progress = director?.IsFading == true ? director.FadeProgress : 1f;
            if (activeSlot >= 0)
                Slot(activeSlot).volume = GainFor(activeFadeIn ? progress : 1f, activeBase);
            if (fadingSlot >= 0)
                Slot(fadingSlot).volume = GainFor(1f - progress, fadingBase);
        }

        private void WarnSfx(SfxId id)
        {
            if (!warnedSfx.Add(id)) return;
            GameLog.WarnAlways(LogCategory.UI, $"[AudioService] 音效 {id} 未在 AudioLibrary 中映射，已跳过。");
        }

        private static void WarnOnce(ref bool flag, string message)
        {
            if (flag) return;
            flag = true;
            GameLog.WarnAlways(LogCategory.UI, "[AudioService] " + message);
        }

#if UNITY_EDITOR
        private static bool validatedOnce;

        /// <summary>Inspector 里只做空值与范围提示，绝不建对象（AGENTS.md §9）。每次域重载只提示一次，避免刷屏。</summary>
        private void OnValidate()
        {
            crossfadeSeconds = Mathf.Max(0f, crossfadeSeconds);
            sfxMinInterval = Mathf.Max(0f, sfxMinInterval);
            if (validatedOnce || Application.isPlaying) return;
            validatedOnce = true;

            if (library == null) GameLog.WarnAlways(LogCategory.UI, "[AudioService] 尚未指定 AudioLibrary。");
            if (mixer == null) GameLog.WarnAlways(LogCategory.UI, "[AudioService] 尚未指定 AudioMixer。");
            if (musicA != null && musicA == musicB)
                GameLog.WarnAlways(LogCategory.UI, "[AudioService] musicA 与 musicB 指向同一个 AudioSource，交叉淡入会互相覆盖。");
            if (musicA != null && musicA == sfx)
                GameLog.WarnAlways(LogCategory.UI, "[AudioService] musicA 与 sfx 指向同一个 AudioSource。");
            if (musicB != null && musicB == sfx)
                GameLog.WarnAlways(LogCategory.UI, "[AudioService] musicB 与 sfx 指向同一个 AudioSource。");
        }
#endif
    }
}
