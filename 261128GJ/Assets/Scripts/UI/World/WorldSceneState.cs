namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 界面背后「世界画面」的显式状态。与页号一一对应，但用语义命名，
    /// 使「哪一页画什么世界」不再靠散落的 SetActive 决定。
    ///
    /// 0 = <see cref="Battle"/>（P1 远征）、1 = <see cref="Camp"/>（P2 角色/营地）、
    /// 2 = <see cref="Settings"/>（P3 设置）。
    /// </summary>
    public enum WorldSceneState
    {
        Battle = 0,
        Camp = 1,
        Settings = 2
    }

    internal static class WorldSceneStateMap
    {
        /// <summary>页号 → 世界状态。越界一律落到 <see cref="WorldSceneState.Battle"/>，与 pager 的钳制一致。</summary>
        public static WorldSceneState FromPage(int page) => page switch
        {
            1 => WorldSceneState.Camp,
            2 => WorldSceneState.Settings,
            _ => WorldSceneState.Battle
        };
    }
}
