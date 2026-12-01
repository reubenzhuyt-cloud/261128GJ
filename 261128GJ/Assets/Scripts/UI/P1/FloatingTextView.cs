using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 战斗飘字（伤害 / 掉落）。由调用方指定预制体与锚点，播完自动销毁。
    /// 动画一律通过 IUiTween 实例完成，本类不直接接触底层补间实现。
    /// </summary>
    public sealed class FloatingTextView : MonoBehaviour
    {
        [SerializeField] private Text text;
        [SerializeField] private CanvasGroup group;
        [SerializeField] private MonoBehaviour tweenProvider;

        private IUiTween tween;
        private bool tweenResolved;

        private IUiTween Tween =>
            P1Tween.Resolve(tweenProvider, this, nameof(FloatingTextView), ref tween, ref tweenResolved);

        public static FloatingTextView Spawn(RectTransform parent, FloatingTextView prefab, string content,
            Color color, Vector2 anchoredPos, float rise, float dur)
        {
            if (!parent || !prefab) return null;

            var view = Instantiate(prefab, parent);
            view.gameObject.SetActive(true);

            var rect = (RectTransform)view.transform;
            rect.anchoredPosition = anchoredPos;

            if (view.text)
            {
                view.text.enabled = true;
                view.text.text = content ?? string.Empty;
                view.text.color = color;
            }
            if (view.group) view.group.alpha = 1f;

            view.Play(anchoredPos, rise, Mathf.Max(0.05f, dur));
            return view;
        }

        private void Play(Vector2 from, float rise, float dur)
        {
            var active = Tween;
            if (active == null)
            {
                Destroy(gameObject);
                return;
            }

            var rect = (RectTransform)transform;
            active.MoveTo(rect, from + new Vector2(0f, Mathf.Abs(rise)), dur);
            if (group) active.FadeOut(group, dur);
            Destroy(gameObject, dur);
        }
    }
}
