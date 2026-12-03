using System;

namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// 一次性音效的**按 id** 节流：每个 <see cref="SfxId"/> 各自记一个「上次播放时刻」，
    /// 因此同帧不同 id（例如击杀的 <c>EnemyKilled</c> + <c>Drop</c>）不会互相吞掉，
    /// 同 id 仍受 <paramref name="minInterval"/> 约束。
    ///
    /// 纯逻辑、不碰 Unity 对象，EditMode 可直接断言；单次判断规则委托给
    /// <see cref="AudioMath.SfxGate"/>，语义只有一处。
    /// </summary>
    public sealed class SfxThrottle
    {
        private static readonly int SlotCount = Enum.GetValues(typeof(SfxId)).Length;

        private readonly float[] lastPlayed;

        public SfxThrottle()
        {
            lastPlayed = new float[SlotCount];
            for (int i = 0; i < lastPlayed.Length; i++) lastPlayed[i] = float.NegativeInfinity;
        }

        /// <summary>某个 id 上一次被放行的时刻；从未播放过为负无穷。</summary>
        public float LastPlayed(SfxId id) => lastPlayed[Clamp((int)id)];

        /// <summary>
        /// 判断该 id 此刻能否播放。放行时**不**写状态，调用方要显式 <see cref="Mark"/>，
        /// 这样「被拒绝的尝试」不会刷新时间戳、把后续播放越推越远。
        /// </summary>
        public bool CanPlay(SfxId id, bool enabled, float now, float minInterval) =>
            AudioMath.SfxGate(enabled, lastPlayed[Clamp((int)id)], now, minInterval);

        /// <summary>记录一次实际播放。</summary>
        public void Mark(SfxId id, float now) => lastPlayed[Clamp((int)id)] = now;

        /// <summary>清空全部时间戳（清档 / 重新加载后调用，避免旧时间轴串到新档）。</summary>
        public void Reset()
        {
            for (int i = 0; i < lastPlayed.Length; i++) lastPlayed[i] = float.NegativeInfinity;
        }

        private static int Clamp(int index) => index < 0 ? 0 : index >= SlotCount ? SlotCount - 1 : index;
    }
}
