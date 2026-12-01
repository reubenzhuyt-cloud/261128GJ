using System;
using UnityEngine;
using UnityEngine.UI;
using System.Collections;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 单个敌对单位。部件尺寸全部由预制体决定，代码只做状态与动画。
    /// </summary>
    public sealed class MobUnitView : MonoBehaviour
    {
        [SerializeField] private Image shadow;
        [SerializeField] private Image body;
        [SerializeField] private Image footL;
        [SerializeField] private Image footR;
        [SerializeField] private Image clawL;
        [SerializeField] private Image clawR;
        [SerializeField] private Image hpFill;
        [SerializeField] private GameObject slash;

        [SerializeField] private MonoBehaviour tweenProvider;

        private IUiTween tween;
        private bool tweenResolved;
        private RectTransform root;
        private LayoutElement layout;
        private float hpAnchorMaxY = 1f;

        private const float NormalWidth = 54f;
        private const float NormalHeight = 50f;
        private const float BossWidth = 68f;
        private const float BossHeight = 60f;

        private static readonly Color NormalBody = new(.34f, .28f, .40f);
        private static readonly Color BossBody = new(.48f, .24f, .28f);

        private IUiTween Tween =>
            P1Tween.Resolve(tweenProvider, this, nameof(MobUnitView), ref tween, ref tweenResolved);

        private void Awake()
        {
            root = transform as RectTransform;
            if (root) layout = root.GetComponent<LayoutElement>();
            if (slash) slash.SetActive(false);
            if (hpFill) hpAnchorMaxY = hpFill.rectTransform.anchorMax.y;
        }

        public void Bind(MobSpec spec)
        {
            if (body) body.color = spec.IsBoss ? BossBody : NormalBody;
            ApplySize(spec.IsBoss);
            SetHp(spec.Hp, spec.MaxHp);
            if (slash) slash.SetActive(false);
            transform.localScale = Vector3.one;
        }

        // 视觉稿：普通怪 54x50，Boss 68x60。只改尺寸，不碰 anchoredPosition（由容器布局决定）。
        private void ApplySize(bool isBoss)
        {
            float w = isBoss ? BossWidth : NormalWidth;
            float h = isBoss ? BossHeight : NormalHeight;
            if (!root && !(transform is RectTransform)) root = transform as RectTransform;
            if (layout)
            {
                layout.preferredWidth = w;
                layout.preferredHeight = h;
                return;
            }
            if (root) root.sizeDelta = new Vector2(w, h);
        }


        public void SetCurrent(bool isCurrent)
        {
            Tween?.KillAll(this);
            transform.localScale = Vector3.one * (isCurrent ? 1.06f : .84f);
        }

        public void SetHp(int cur, int max)
        {
            if (!hpFill) return;
            float ratio = max > 0 ? Mathf.Clamp01(cur / (float)max) : 0f;
            hpFill.rectTransform.anchorMax = new Vector2(ratio, hpAnchorMaxY);
            hpFill.enabled = cur > 0;
        }

        public void PlayAttack()
        {
            if (root) Tween?.PunchScale(root, .12f, .28f);
        }

        public void PlayHit()
        {
            if (!body || !gameObject.activeInHierarchy) return;
            Color original = body.color;
            body.color = Color.white;
            StartCoroutine(RestoreBody(original, .09f));
        }

        public void PlaySlash()
        {
            if (!slash) return;
            slash.SetActive(false);
            slash.SetActive(true);
            StartCoroutine(HideSlash(.3f));
        }

        public void PlayDying(Action onDone)
        {
            if (!root || Tween == null)
            {
                gameObject.SetActive(false);
                onDone?.Invoke();
                return;
            }
            StartCoroutine(DyingRoutine(onDone));
        }

        private IEnumerator DyingRoutine(Action onDone)
        {
            Tween?.PunchScale(root, -.3f, .24f);
            yield return new WaitForSecondsRealtime(.24f);
            gameObject.SetActive(false);
            onDone?.Invoke();
        }

        private IEnumerator RestoreBody(Color original, float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (body) body.color = original;
        }

        private IEnumerator HideSlash(float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            if (slash) slash.SetActive(false);
        }
    }
}
