using UnityEngine;

namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// 曲目挑选策略。与 <see cref="BgmDirector"/> 解耦，便于测试注入固定随机源。
    /// </summary>
    public interface IBgmSelector
    {
        /// <summary>
        /// 从 <paramref name="trackCount"/> 首曲目里挑一首。
        /// <paramref name="current"/> 是当前播放的曲目下标（无曲目时为 -1），用于避免连续重复。
        /// </summary>
        int Pick(int trackCount, int current, System.Random rng);
    }
}
