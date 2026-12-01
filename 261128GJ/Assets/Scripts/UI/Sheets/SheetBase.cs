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

        /// <summary>无动画直接落到隐藏态，用于 Awake 初始化。</summary>
        protected void HideImmediate()
        {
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
