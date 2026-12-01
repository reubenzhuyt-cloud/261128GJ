using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public readonly struct UpgradeCardData
    {
        public readonly string id;
        public readonly string name;
        public readonly string glyph;
        public readonly Sprite icon;
        public readonly int level;
        public readonly int currentValue;
        public readonly int nextValue;
        public readonly int costGold;
        public readonly string materialName;
        public readonly int costMaterial;

        public UpgradeCardData(string id, string name, string glyph, Sprite icon, int level,
            int currentValue, int nextValue, int costGold, string materialName, int costMaterial)
        {
            this.id = id;
            this.name = name;
            this.glyph = glyph;
            this.icon = icon;
            this.level = level;
            this.currentValue = currentValue;
            this.nextValue = nextValue;
            this.costGold = costGold;
            this.materialName = materialName;
            this.costMaterial = costMaterial;
        }
    }

    public sealed class UpgradeCardView : MonoBehaviour
    {
        private static readonly Color LackBorder = new(.69f, .29f, .25f, .56f);

        [SerializeField] private Image icon;
        [SerializeField] private Text nameLabel;
        [SerializeField] private Text levelLabel;
        [SerializeField] private Text currentValue;
        [SerializeField] private Text nextValue;
        [SerializeField] private Text costGold;
        [SerializeField] private Text costMaterial;
        [SerializeField] private Image border;
        [SerializeField] private Button button;
        [SerializeField] private MonoBehaviour tweenProvider;

        private bool wired;
        private Color baseBorder = Color.clear;
        private bool baseCaptured;
        private IUiTween tween;
        private bool tweenResolved;

        public UpgradeCardData Data { get; private set; }
        public event Action<UpgradeCardData> Clicked;

        private IUiTween Tween =>
            UiTweenAccess.Resolve(tweenProvider, this, ref tween, ref tweenResolved);

        private void Awake()
        {
            CaptureBorder();
            Wire();
        }

        private void OnEnable()
        {
            tweenResolved = false;
            tween = null;
            CaptureBorder();
            Wire();
        }

        private void OnDestroy()
        {
            if (button) button.onClick.RemoveListener(OnClick);
        }

        private void CaptureBorder()
        {
            if (baseCaptured || !border) return;
            baseBorder = border.color;
            baseCaptured = true;
        }

        private void Wire()
        {
            if (wired || !button) return;
            wired = true;
            button.onClick.AddListener(OnClick);
        }

        private void OnClick() => Clicked?.Invoke(Data);

        public void Bind(UpgradeCardData data)
        {
            Data = data;
            CaptureBorder();
            if (nameLabel) nameLabel.text = data.name ?? string.Empty;
            if (levelLabel) levelLabel.text = "Lv." + data.level;
            if (currentValue) currentValue.text = data.currentValue.ToString();
            if (nextValue) nextValue.text = data.nextValue.ToString();
            if (costGold) costGold.text = data.costGold.ToString();
            if (costMaterial)
                costMaterial.text = string.IsNullOrEmpty(data.materialName)
                    ? data.costMaterial.ToString()
                    : data.materialName + " ×" + data.costMaterial;
            if (icon)
            {
                icon.sprite = data.icon;
                icon.enabled = data.icon;
            }
            if (border) border.color = baseBorder;
            SetUnaffordable(false);
        }

        public void SetUnaffordable(bool unaffordable)
        {
            CaptureBorder();
            if (!border) return;
            border.color = unaffordable ? LackBorder : baseBorder;
        }

        public void PlayReject()
        {
            if (transform is RectTransform rect)
            {
                var active = Tween;
                if (active != null) active.Shake(rect);
            }
            if (!gameObject.activeInHierarchy) return;
            StopAllCoroutines();
            StartCoroutine(FlashLack());
        }

        private IEnumerator FlashLack()
        {
            if (!border) yield break;
            border.color = LackBorder;
            yield return new WaitForSecondsRealtime(0.38f);
            if (border) border.color = baseBorder;
        }
    }
}
