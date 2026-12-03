namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// 一次性音效的语义 id。只描述「发生了什么」，不绑定具体音频文件；
    /// 文件由 <see cref="AudioLibrary"/> 资产按 id 映射，换素材不需要改代码。
    /// 每个 id 都必须有真实的播放来源，否则删掉它——不留无法触发的空位。
    /// </summary>
    public enum SfxId
    {
        UiClick = 0,
        UiPage = 1,
        UiConfirm = 2,
        UiBack = 3,
        UiToggle = 4,
        Hit = 5,
        Crit = 6,
        HeroHurt = 7,
        EnemyKilled = 8,
        Drop = 9,
        Descend = 10,
        Victory = 11,
        Defeat = 12
    }
}
