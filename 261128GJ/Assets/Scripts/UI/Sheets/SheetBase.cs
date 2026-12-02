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

        public bool IsOpen { get; private set; }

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
        }
    }
}
