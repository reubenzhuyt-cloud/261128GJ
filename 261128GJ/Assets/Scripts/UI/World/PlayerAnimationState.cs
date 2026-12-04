namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 玩家角色的动画状态。与具体 clip 无关：状态到 clip 的映射在
    /// <see cref="PlayerAnimationStateMachine.bindings"/> 里配置。
    /// </summary>
    public enum PlayerAnimationState
    {
        Idle,
        Walk,
        Attack,
        Hit,

        /// <summary>使用生命泉（喝药）。单次播完回 <see cref="Idle"/>。</summary>
        Drink
    }
}
