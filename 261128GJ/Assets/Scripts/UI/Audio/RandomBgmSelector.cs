namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// 默认选曲：随机，但曲目多于一首时保证新下标不等于当前下标（不连续重复同一首）。
    /// 找不到可播曲目时返回 -1，由调用方决定如何处理。
    /// </summary>
    public sealed class RandomBgmSelector : IBgmSelector
    {
        public int Pick(int trackCount, int current, System.Random rng)
        {
            if (trackCount <= 0) return -1;
            System.Random random = rng ?? new System.Random();
            if (trackCount == 1) return 0;

            // 先把「除当前曲目以外」的候选收成一个紧凑下标表，再等概率抽一个，
            // 避免用 rejection sampling 在 current 上反复重试。
            int candidateCount = (current >= 0 && current < trackCount) ? trackCount - 1 : trackCount;
            int slot = random.Next(candidateCount);
            if (current < 0 || current >= trackCount) return slot;
            return slot >= current ? slot + 1 : slot;
        }
    }
}
