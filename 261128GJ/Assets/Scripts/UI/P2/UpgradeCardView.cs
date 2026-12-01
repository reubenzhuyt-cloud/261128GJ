using System;
using System.Collections;
using System.Collections.Generic;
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
        public readonly string materialId;

        public UpgradeCardData(string id, string name, string glyph, Sprite icon, int level,
            int currentValue, int nextValue, int costGold, string materialName, int costMaterial,
            string materialId = null)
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
            this.materialId = materialId;
        }
    }

    /// <summary>升级卡上允许出现的 UI 文案（数据层只给 id，中文在这里映射）。</summary>
    public static class UpgradeLabels
    {
        private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
        {
            { "attack", "攻击" },
            { "atk", "攻击" },
            { "defense", "防御" },
            { "def", "防御" },
            { "health", "生命" },
            { "hp", "生命" },
            { "maxhealth", "生命" },
            { "bag", "背包扩容" },
            { "warehouse", "远征仓库扩容" },
            { "training", "训练场" }
        };

        public static string Name(string id, string fallback)
        {
            if (!string.IsNullOrEmpty(id) && Names.TryGetValue(id, out var mapped)) return mapped;
            return fallback;
        }

        public static string Display(UpgradeCardData data)
        {
            var byName = string.IsNullOrEmpty(data.name) ? null : Name(data.name, null);
            if (!string.IsNullOrEmpty(byName)) return byName;
            var byId = string.IsNullOrEmpty(data.id) ? null : Name(data.id, null);
            if (!string.IsNullOrEmpty(byId)) return byId;
            return string.IsNullOrEmpty(data.name) ? data.id ?? string.Empty : data.name;
        }
    }

    public sealed class UpgradeCardView : MonoBehaviour
    {
        private static readonly Color LackBorder = new(.69f, .29f, .25f, .56f);
        private static readonly Color PlaceholderBlock = new(.64f, .51f, .25f, .12f);
        private static readonly Color PlaceholderInk = new(.54f, .42f, .17f, 1f);

        [SerializeField] private Image icon;
        [SerializeField] private Text iconGlyph;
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
            ApplyTextColors();
            Wire();
        }

        private void OnEnable()
        {
            tweenResolved = false;
            tween = null;
            CaptureBorder();
            ApplyTextColors();
            Wire();
        }

        private void ApplyTextColors()
        {
            if (levelLabel) levelLabel.color = UiTheme.TextMutedOnLight;
            if (currentValue) currentValue.color = UiTheme.TextMutedOnLight;
            if (nextValue) nextValue.color = UiTheme.TextMutedOnLight;
            if (costGold) costGold.color = UiTheme.TextMutedOnLight;
            if (costMaterial) costMaterial.color = UiTheme.TextMutedOnLight;
            if (nameLabel) nameLabel.color = UiTheme.TextOnLight;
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
            if (nameLabel) nameLabel.text = UpgradeLabels.Display(data);
            if (levelLabel) levelLabel.text = "Lv." + data.level;
            if (currentValue) currentValue.text = data.currentValue.ToString();
            if (nextValue) nextValue.text = data.nextValue.ToString();
            if (costGold) costGold.text = data.costGold.ToString();
            if (costMaterial)
                costMaterial.text = string.IsNullOrEmpty(data.materialName)
                    ? data.costMaterial.ToString()
                    : data.materialName + " ×" + data.costMaterial;
            ApplyIcon(data);
            if (border) border.color = baseBorder;
            SetUnaffordable(false);
        }

        private void ApplyIcon(UpgradeCardData data)
        {
            bool hasSprite = data.icon != null;
            if (icon)
            {
                icon.enabled = true;
                icon.sprite = data.icon;
                icon.color = hasSprite ? Color.white : PlaceholderBlock;
            }

            if (iconGlyph)
            {
                if (hasSprite)
                {
                    iconGlyph.text = string.Empty;
                    iconGlyph.enabled = false;
                }
                else
                {
                    iconGlyph.enabled = true;
                    iconGlyph.color = PlaceholderInk;
                    iconGlyph.text = string.IsNullOrEmpty(data.glyph)
                        ? FirstChar(UpgradeLabels.Display(data))
                        : data.glyph;
                }
            }
            else if (icon && !hasSprite)
            {
                icon.color = PlaceholderInk * 0.35f + PlaceholderBlock;
            }
        }

        private static string FirstChar(string value)
        {
            if (string.IsNullOrEmpty(value)) return "?";
            return value.Substring(0, 1);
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
