using ExpeditionAnew.Gameplay;

namespace ExpeditionAnew.UI.Audio
{
    /// <summary>
    /// 战斗事件 → 音效 id 的纯映射。只读事件、不碰 Unity 对象，因此可以用 EditMode 逐条断言。
    /// 一次事件最多两个音效：<see cref="primary"/> 是判定音，<see cref="secondary"/> 是补充音
    /// （击杀同时给掉落、结算同时给胜负）。
    /// </summary>
    public static class CombatSfxMap
    {
        /// <summary>
        /// 映射一次战斗事件。<paramref name="primary"/> 为 null 表示该事件不发声。
        /// <see cref="CombatEventType.HeroAttacked"/> 按 <see cref="CombatEvent.Crit"/> 选暴击/普通命中；
        /// <see cref="CombatEventType.Settled"/> 按 <see cref="CombatEvent.HeroHp"/> 判胜负。
        /// </summary>
        public static (SfxId? primary, SfxId? secondary) For(in CombatEvent ev)
        {
            switch (ev.Type)
            {
                case CombatEventType.HeroAttacked:
                    return (ev.Crit ? SfxId.Crit : SfxId.Hit, null);
                case CombatEventType.EnemyAttacked:
                    return (SfxId.HeroHurt, null);
                case CombatEventType.EnemyKilled:
                    return (SfxId.EnemyKilled, SfxId.Drop);
                case CombatEventType.Descended:
                    return (SfxId.Descend, null);
                case CombatEventType.Settled:
                    return (ev.HeroHp > 0 ? SfxId.Victory : SfxId.Defeat, null);
                case CombatEventType.PotionUsed:
                    return (null, null);
                default:
                    return (null, null);
            }
        }
    }
}
