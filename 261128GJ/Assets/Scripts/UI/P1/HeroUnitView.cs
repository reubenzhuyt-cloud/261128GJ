using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 战斗区的英雄占位角色。九个部件全部由预制体摆放，代码只改颜色、缩放与血条表现。
    /// </summary>
    public sealed class HeroUnitView : MonoBehaviour
    {
        [SerializeField] private Image aura;
        [SerializeField] private Image shadow;
        [SerializeField] private Image head;
        [SerializeField] private Image cape;
        [SerializeField] private Image torso;
        [SerializeField] private Image belt;
        [SerializeField] private Image legL;
        [SerializeField] private Image legR;
        [SerializeField] private Image armBlade;

        [SerializeField] private MonoBehaviour tweenProvider;

        private IUiTween tween;
        private bool tweenResolved;
        private RectTransform root;
        private RectTransform bladeRect;
        private int theme;

        private static readonly Color[] TorsoTheme =
        {
            new(.33f, .38f, .44f), new(.36f, .33f, .30f), new(.30f, .36f, .40f)
        };
        private static readonly Color[] CapeTheme =
        {
            new(.62f, .35f, .31f), new(.55f, .40f, .28f), new(.34f, .38f, .52f)
        };
        private static readonly Color BeltColor = new(.36f, .28f, .13f);

        private IUiTween Tween =>
            P1Tween.Resolve(tweenProvider, this, nameof(HeroUnitView), ref tween, ref tweenResolved);

        private void Awake()
        {
            root = transform as RectTransform;
            if (armBlade) bladeRect = armBlade.rectTransform;
            ApplyTheme();
            if (belt) belt.color = BeltColor;
        }

        /// <summary>血量只影响光环浓度；血条数值由 PlayerHudView 负责。</summary>
        public void SetHp(int cur, int max)
        {
            if (!aura) return;
            float ratio = max > 0 ? Mathf.Clamp01(cur / (float)max) : 0f;
            var c = aura.color;
            c.a = Mathf.Lerp(.28f, .85f, ratio);
            aura.color = c;
        }

        public void PlaySwing()
        {
            var active = Tween;
            if (active == null) return;
            if (bladeRect) active.PunchScale(bladeRect, .3f, .28f);
            if (root) active.PunchScale(root, .05f, .36f);
        }

        public void PlayHit()
        {
            if (root) Tween?.Shake(root, 4f, .22f);
        }

        public void SetTheme(int chapter)
        {
            theme = Mathf.Abs(chapter) % TorsoTheme.Length;
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            if (torso) torso.color = TorsoTheme[theme];
            if (cape) cape.color = CapeTheme[theme];
            if (head) head.color = Color.Lerp(TorsoTheme[theme], Color.white, .18f);
            if (legL) legL.color = Color.Lerp(TorsoTheme[theme], Color.black, .35f);
            if (legR) legR.color = Color.Lerp(TorsoTheme[theme], Color.black, .35f);
        }
    }
}
