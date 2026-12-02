using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public sealed class EquipSlotView : MonoBehaviour
    {
        private static readonly Color GoldBorder = new(.64f, .51f, .25f, .45f);
        private static readonly Color RejectBorder = new(.69f, .29f, .25f, .6f);

        [SerializeField] private Image background;
        [SerializeField] private Image glyph;
        [SerializeField] private GameObject emptyState;
        [SerializeField] private GameObject filledState;
        [SerializeField] private Text label;
        [SerializeField] private Button button;
        [SerializeField] private MonoBehaviour tweenProvider;

        private bool wired;
        private int index = -1;
        private bool filled;
        private IUiTween tween;
        private bool tweenResolved;

        public event Action<int> Clicked;

        private IUiTween Tween =>
            UiTweenAccess.Resolve(tweenProvider, this, ref tween, ref tweenResolved);

        private void Awake()
        {
            ApplyTextColors();
            Wire();
        }

        private void OnEnable()
        {
            tweenResolved = false;
            tween = null;
            ApplyTextColors();
            Wire();
        }

        private void ApplyTextColors()
        {
            if (label) label.color = UiTheme.TextMutedOnLight;
        }

        private void OnDestroy()
        {
            if (button) button.onClick.RemoveListener(OnClick);
        }

        private void Wire()
        {
            if (wired || !button) return;
            wired = true;
            button.onClick.AddListener(OnClick);
        }

        private void OnClick() => Clicked?.Invoke(index);

        public void Bind(int slotIndex, string slotName, Sprite icon, bool isFilled)
        {
            index = slotIndex;
            filled = isFilled;
            if (emptyState) emptyState.SetActive(!isFilled);
            if (filledState) filledState.SetActive(isFilled);
            if (glyph)
            {
                glyph.sprite = icon;
                glyph.enabled = isFilled && icon;
                // 装备槽 64x64、图标区约 44x36（非正方形）；开 preserveAspect 让精灵按原比例
                // 居中留黑边，而不是被拉伸变形。缩略图为正方形，因此不会明显留边。
                glyph.preserveAspect = true;
            }
            if (label) label.text = slotName ?? string.Empty;
            if (background) background.color = isFilled ? GoldBorder : background.color;
        }

        public void PlayReject()
        {
            if (transform is RectTransform rect)
            {
                var active = Tween;
                if (active != null) active.Shake(rect);
            }
            if (!background || !gameObject.activeInHierarchy) return;
            background.color = RejectBorder;
            StopAllCoroutines();
            StartCoroutine(RestoreBorder());
        }

        private IEnumerator RestoreBorder()
        {
            yield return new WaitForSecondsRealtime(0.32f);
            if (background) background.color = filled ? GoldBorder : background.color;
        }
    }
}
