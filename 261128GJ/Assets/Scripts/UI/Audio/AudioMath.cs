using UnityEngine;

namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// 音频侧的纯计算，便于 EditMode 直接断言、不依赖任何 AudioSource / 场景对象。
    /// <list type="bullet">
    /// <item><see cref="LinearToDecibel"/>：线性音量 → AudioMixer 的 dB。</item>
    /// <item><see cref="SfxGate"/>：一次性音效的最小间隔节流。</item>
    /// <item><see cref="FadeAlpha"/>：交叉淡入的 0..1 进度。</item>
    /// </list>
    /// </summary>
    public static class AudioMath
    {
        /// <summary>线性 0 对应的 dB 下限。<see cref="AudioMixer"/> 用 -80 dB 表示静音。</summary>
        public const float MinDecibel = -80f;

        /// <summary>线性音量转 dB：0 → -80（clamp 下限），1 → 0，0.5 ≈ -6.02。</summary>
        public static float LinearToDecibel(float linear)
        {
            float value = Mathf.Clamp01(linear);
            if (value <= 0f) return MinDecibel;
            float decibel = 20f * Mathf.Log10(value);
            return decibel < MinDecibel ? MinDecibel : decibel;
        }

        /// <summary>
        /// 音效节流：关闭时一律不播；距上次播放不足 <paramref name="minInterval"/> 秒时也不播。
        /// 间隔为负或零时视为不节流（每帧都可播）。
        /// </summary>
        public static bool SfxGate(bool enabled, float lastPlayed, float now, float minInterval)
        {
            if (!enabled) return false;
            if (minInterval <= 0f) return true;
            return now - lastPlayed >= minInterval;
        }

        /// <summary>淡入进度：<paramref name="duration"/> 非正时立即完成，其余按 elapsed/duration 钳到 0..1。</summary>
        public static float FadeAlpha(float elapsed, float duration)
        {
            if (duration <= 0f) return 1f;
            return Mathf.Clamp01(elapsed / duration);
        }
    }
}
