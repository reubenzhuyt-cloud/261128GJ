using System;
using UnityEngine;
using ExpeditionAnew.Data;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 玩家动画状态机。**只做状态决策**：决定该播哪个 clip、什么时候切回来。
    ///
    /// 它不写材质、不认识 <see cref="Sprite"/> / <see cref="Material"/>，只调
    /// <see cref="SpriteFrameAnimator.Play"/>；反过来 <see cref="SpriteFrameAnimator"/> 也
    /// 不认识状态机。两者的唯一契约是 <c>clipId</c> 字符串，这就是解耦点。
    ///
    /// 行为约定：
    /// <list type="bullet">
    /// <item><see cref="Request"/> 同状态直接 return（不打断正在播的动画）。</item>
    /// <item>非循环 clip 播完 → 回到该绑定声明的 <see cref="StateBinding.nextWhenFinished"/>。</item>
    /// <item>clipId 在动画库里找不到 → 警告一次并保持当前状态，不静默失败。</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpriteFrameAnimator))]
    public sealed class PlayerAnimationStateMachine : MonoBehaviour
    {
        [Serializable]
        public struct StateBinding
        {
            [Tooltip("状态。")]
            public PlayerAnimationState state;

            [Tooltip("该状态播放的 clip id（对应动画库里的 clip.id）。")]
            public string clipId;

            [Tooltip("是否循环。关闭时播完会回到 nextWhenFinished。")]
            public bool loop;

            [Tooltip("非循环播完后回到哪个状态。循环状态忽略此项。")]
            public PlayerAnimationState nextWhenFinished;
        }

        [Tooltip("状态 → clip 的映射。顺序不影响查找。")]
        [SerializeField] private StateBinding[] bindings = Array.Empty<StateBinding>();

        [Tooltip("启用时初始进入的状态。")]
        [SerializeField] private PlayerAnimationState initialState = PlayerAnimationState.Idle;

        [Tooltip("组件启用时自动进入 initialState。")]
        [SerializeField] private bool enterInitialOnEnable = true;

        private SpriteFrameAnimator animator;
        private PlayerAnimationState current;
        private bool hasCurrent;
        private Action<string> completedHandler;
        private string warnedMissingClipId;
        private string warnedMissingState;

        /// <summary>状态切换时派发 (from, to)。</summary>
        public event Action<PlayerAnimationState, PlayerAnimationState> StateChanged;

        /// <summary>当前状态。</summary>
        public PlayerAnimationState Current => current;

        /// <summary>是否已经进入过某个状态。</summary>
        public bool HasCurrent => hasCurrent;

        /// <summary>
        /// 请求切换到某状态。与当前状态相同时直接返回（幂等，不重播）。
        /// </summary>
        public void Request(PlayerAnimationState state)
        {
            if (hasCurrent && current == state)
            {
                return;
            }

            Transition(state);
        }

        /// <summary>
        /// 强制切换到某状态，即使与当前状态相同也从第 0 帧重播（例如连按攻击键）。
        /// </summary>
        public void Force(PlayerAnimationState state)
        {
            Transition(state);
        }

        private void Awake()
        {
            animator = GetComponent<SpriteFrameAnimator>();
            completedHandler = OnAnimationCompleted;
        }

        private void OnEnable()
        {
            if (animator != null)
            {
                animator.AnimationCompleted += completedHandler;
            }

            if (enterInitialOnEnable && !hasCurrent)
            {
                Transition(initialState);
            }
        }

        private void OnDisable()
        {
            if (animator != null && completedHandler != null)
            {
                animator.AnimationCompleted -= completedHandler;
            }
        }

        private void Transition(PlayerAnimationState state)
        {
            if (!TryFindBinding(state, out StateBinding binding))
            {
                WarnMissingBindingOnce(state);
                return;
            }

            if (string.IsNullOrEmpty(binding.clipId))
            {
                WarnMissingBindingOnce(state);
                return;
            }

            if (animator == null)
            {
                animator = GetComponent<SpriteFrameAnimator>();
                if (animator == null)
                {
                    return;
                }
            }

            if (animator.Library == null || animator.Library.Find(binding.clipId) == null)
            {
                // 动画库里没有这个 clip：保持当前状态，只警告一次。
                WarnMissingClipOnce(binding.clipId);
                return;
            }

            PlayerAnimationState previous = hasCurrent ? current : state;
            current = state;
            hasCurrent = true;
            warnedMissingClipId = null;
            warnedMissingState = null;

            // 状态机不关心 loop 由谁执行：一次性播放走 PlayOnce，循环走 Play。
            if (binding.loop)
            {
                animator.Play(binding.clipId, restart: true);
            }
            else
            {
                animator.PlayOnce(binding.clipId, restart: true);
            }

            if (previous != state)
            {
                StateChanged?.Invoke(previous, state);
            }
        }

        private void OnAnimationCompleted(string clipId)
        {
            if (!hasCurrent)
            {
                return;
            }

            if (!TryFindBinding(current, out StateBinding binding))
            {
                return;
            }

            if (binding.loop)
            {
                return;
            }

            // 只有「刚播完的正是当前状态的 clip」才推进，避免旧回调串状态。
            if (!string.IsNullOrEmpty(binding.clipId) && binding.clipId != clipId)
            {
                return;
            }

            Request(binding.nextWhenFinished);
        }

        private bool TryFindBinding(PlayerAnimationState state, out StateBinding binding)
        {
            if (bindings != null)
            {
                for (int i = 0; i < bindings.Length; i++)
                {
                    if (bindings[i].state == state)
                    {
                        binding = bindings[i];
                        return true;
                    }
                }
            }

            binding = default;
            return false;
        }

        private void WarnMissingBindingOnce(PlayerAnimationState state)
        {
            string key = state.ToString();
            if (warnedMissingState == key)
            {
                return;
            }

            warnedMissingState = key;
            GameLog.WarnAlways(LogCategory.Animation,
                $"[PlayerAnimationStateMachine] 状态「{state}」没有配置 clipId（{name}），保持当前状态。");
        }

        private void WarnMissingClipOnce(string clipId)
        {
            if (warnedMissingClipId == clipId)
            {
                return;
            }

            warnedMissingClipId = clipId;
            GameLog.WarnAlways(LogCategory.Animation,
                $"[PlayerAnimationStateMachine] 动画库里找不到 clip「{clipId}」（{name}），保持当前状态。");
        }
    }
}
