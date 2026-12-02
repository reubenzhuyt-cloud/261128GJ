using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 弹层基类：淡入淡出 + 背景点击关闭。只做表现，不暂停任何东西、不改 Time.timeScale。
    /// </summary>
    public abstract class SheetBase : MonoBehaviour
    {
        [SerializeField] protected CanvasGroup group;
        [SerializeField] protected RectTransform card;
        [SerializeField] protected Button backdropButton;

        protected const float FadeInDuration = 0.2f;
        protected const float FadeOutDuration = 0.16f;

        private UiTween tweenSource;
        private Coroutine closing;
        private int openToken;
        private bool openNotified;

        public bool IsOpen { get; private set; }

        /// <summary>
        /// 当前处于打开状态的 SheetBase 数量。**这是零接线的自动发现源**：
        /// <see cref="PagePager"/> 直接读它屏蔽手势，不需要在 Inspector 里拖任何引用，
        /// 新增弹层只要继承本类就自动计入，不可能漏接。
        ///
        /// 维护严格配平：<see cref="NotifyOpened"/> 加一，<see cref="NotifyClosed"/> 减一
        /// （并 clamp 到 0 防负）。每个实例由 <see cref="openNotified"/> 保证最多各加减一次，
        /// 因此重复 <see cref="Show"/> 不会重复计数，重复关闭也不会把计数减成负数。
        /// </summary>
        public static int OpenCount { get; private set; }

        /// <summary>
        /// 有任一弹层刚打开。`PagePager` 订阅它以便**即时**取消正在进行的拖拽 ——
        /// 每帧轮询只能保证「下一帧不再响应」，事件负责消除这一帧的漏网。
        /// 静态事件在域重载时由 <see cref="ResetStatics"/> 置空。
        /// </summary>
        public static event Action AnyOpened;

        /// <summary>
        /// 域重载兜底：关闭 Domain Reload 时静态字段会跨 Play 残留，必须显式归零，
        /// 否则上一次 Play 遗留的计数会让新一次 Play 永久屏蔽手势。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ResetStatics()
        {
            OpenCount = 0;
            AnyOpened = null;
        }

        /// <summary>
        /// 开关状态变化通知（true = 已打开，false = 已真正关闭），供订阅**单个**弹层的场景使用。
        /// `PagePager` 不再依赖它（改用静态 <see cref="OpenCount"/> / <see cref="AnyOpened"/>），
        /// 但保留给需要精确区分「哪一张表开了」的调用方。
        /// </summary>
        public event Action<bool> OpenChanged;

        protected IUiTween Tween
        {
            get
            {
                if (tweenSource) return tweenSource;
                tweenSource = GetComponentInParent<UiTween>();
                return tweenSource;
            }
        }

        protected virtual void Awake()
        {
            if (!group) group = GetComponent<CanvasGroup>();
            if (backdropButton) backdropButton.onClick.AddListener(OnBackdropClicked);
            HideImmediate();
        }

        protected virtual void OnDestroy()
        {
            if (backdropButton) backdropButton.onClick.RemoveListener(OnBackdropClicked);
            // 弹层被直接销毁（而非 Hide）时也要解除屏蔽，否则订阅方的计数会永久卡住。
            NotifyClosed();
        }

        /// <summary>
        /// 防泄漏：弹层在打开状态下被 <c>SetActive(false)</c> 直接关掉（绕过 <see cref="Hide"/>）
        /// 时不会再走到任何关闭路径，静态计数会永久 +1 从而锁死手势。
        /// 这里用 <see cref="openNotified"/> 与 <see cref="NotifyClosed"/> 的幂等位兜底，
        /// 正常 <see cref="Hide"/> 已经先通知过，本方法随即变成空操作。
        /// </summary>
        protected virtual void OnDisable()
        {
            if (!openNotified) return;
            // 绕过 Hide 的强制关停：可见性已不属于本类，一并收敛到关闭态，避免留下「假打开」。
            IsOpen = false;
            NotifyClosed();
        }

        private void OnBackdropClicked() => Hide();

        public virtual void Show()
        {
            openToken++;
            if (closing != null)
            {
                StopCoroutine(closing);
                closing = null;
            }

            IsOpen = true;

            // 先计数再激活：SetActive(true) 会同步触发 Awake → HideImmediate，
            // 而 HideImmediate 看到 IsOpen 已为 true 会直接放弃接管，不会误发关闭。
            NotifyOpened();

            gameObject.SetActive(true);

            if (group)
            {
                group.blocksRaycasts = true;
                group.interactable = true;
            }

            if (Tween != null && group) Tween.FadeIn(group, FadeInDuration);
            else if (group) group.alpha = 1f;

            if (Tween != null && card) Tween.PopIn(card);
            else if (card) card.localScale = Vector3.one;
        }

        public virtual void Hide()
        {
            if (!IsOpen) return;
            IsOpen = false;

            if (group)
            {
                group.blocksRaycasts = false;
                group.interactable = false;
            }

            if (Tween == null || !group || !isActiveAndEnabled)
            {
                if (group) group.alpha = 0f;
                gameObject.SetActive(false);
                NotifyClosed();
                return;
            }

            Tween.FadeOut(group, FadeOutDuration);
            if (closing != null) StopCoroutine(closing);
            closing = StartCoroutine(FinishHide(openToken));
        }

        private IEnumerator FinishHide(int token)
        {
            yield return new WaitForSecondsRealtime(FadeOutDuration);
            closing = null;
            if (token != openToken || IsOpen) yield break;
            gameObject.SetActive(false);
            NotifyClosed();
        }

        /// <summary>
        /// 真正落到关闭态时通知一次。重复关闭不会再发（<see cref="openNotified"/> 清空后才可能重发），
        /// 因此静态计数 <see cref="OpenCount"/> 不会因为多发事件而失衡或减成负数。
        /// </summary>
        private void NotifyClosed()
        {
            if (!openNotified) return;
            openNotified = false;
            OpenCount = Mathf.Max(0, OpenCount - 1);
            OpenChanged?.Invoke(false);
        }

        /// <summary>
        /// 真正进入打开态时通知一次。<see cref="openNotified"/> 保证重复 <see cref="Show"/>
        /// （淡出未完成时再次打开等）不会重复加计数，<see cref="AnyOpened"/> 也只发一次。
        /// </summary>
        private void NotifyOpened()
        {
            if (openNotified) return;
            openNotified = true;
            OpenCount++;
            OpenChanged?.Invoke(true);
            AnyOpened?.Invoke();
        }

        /// <summary>
        /// 无动画直接落到隐藏态，用于 Awake 初始化。
        ///
        /// <see cref="Show"/> 是激活状态的唯一权威：它先把 <see cref="IsOpen"/> 置 true，再
        /// <c>SetActive(true)</c>。而首次激活会在这次 SetActive 内部同步触发 <see cref="Awake"/>
        /// → 本方法，若在此处继续 <c>SetActive(false)</c> 就会把刚打开的表立刻关回去
        /// （表现为 IsOpen 仍为 false、面板永不出现）。因此 Show 进行中一律不接管。
        /// </summary>
        protected void HideImmediate()
        {
            if (IsOpen) return;
            IsOpen = false;
            if (group)
            {
                group.alpha = 0f;
                group.blocksRaycasts = false;
                group.interactable = false;
            }
            if (card) card.localScale = Vector3.one;
            gameObject.SetActive(false);
            NotifyClosed();
        }
    }
}
