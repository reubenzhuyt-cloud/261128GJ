namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// BGM 的逻辑状态。曲目由 <see cref="AudioLibrary"/> 的状态映射决定，
    /// 一个状态可以映射多首曲目（状态内部随机切歌），<see cref="Silence"/> 表示不播放。
    /// </summary>
    public enum BgmState
    {
        Silence = 0,
        Explore = 1,
        Combat = 2,
        Result = 3
    }
}
