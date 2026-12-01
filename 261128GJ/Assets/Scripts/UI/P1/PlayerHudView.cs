using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>战斗区下方的玩家 HUD：名字、血量数字与血条。</summary>
    public sealed class PlayerHudView : MonoBehaviour
    {
        [SerializeField] private Text label;
        [SerializeField] private Image hpFill;
        [SerializeField] private Text hpText;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private MonoBehaviour tweenProvider;

        private IUiTween tween;
        private bool tweenResolved;
        private float hpAnchorMaxY = 1f;

        private static readonly Color HealthyFill = new(.55f, .78f, .45f);
        private static readonly Color HurtFill = new(.69f, .33f, .29f);

        private IUiTween Tween =>
            P1Tween.Resolve(tweenProvider, this, nameof(PlayerHudView), ref tween, ref tweenResolved);

        private void Awake()
        {
            if (hpFill) hpAnchorMaxY = hpFill.rectTransform.anchorMax.y;
            if (group) group.alpha = 1f;
        }

        public void SetHp(int cur, int max)
        {
            float ratio = max > 0 ? Mathf.Clamp01(cur / (float)max) : 0f;
            if (hpFill)
            {
                hpFill.rectTransform.anchorMax = new Vector2(ratio, hpAnchorMaxY);
                hpFill.color = Color.Lerp(HurtFill, HealthyFill, ratio);
            }
            if (hpText)
            {
                hpText.enabled = true;
                hpText.text = string.Format(CultureInfo.InvariantCulture, "{0} / {1}",
                    Mathf.Max(0, cur), Mathf.Max(0, max));
            }
        }

        public void Show(bool visible)
        {
            gameObject.SetActive(visible);
            if (!visible) return;
            if (group)
            {
                group.alpha = 1f;
                group.blocksRaycasts = false;
                group.interactable = false;
                Tween?.FadeIn(group, .18f);
            }
        }
    }
}
