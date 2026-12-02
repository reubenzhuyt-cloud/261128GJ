using System;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 仓库单格。尺寸由预制体上的 AspectRatioFitter 保证为正方形，代码不改 size。
    /// 版式取自 docs/ui/expedition-anew-ui-mockup.html 的 .cell / .val / .cnt。
    /// </summary>
    public sealed class StorageCellView : MonoBehaviour
    {
        [SerializeField] private Image background;
        [SerializeField] private Image icon;
        [SerializeField] private Text valueText;
        [SerializeField] private Text countText;
        [SerializeField] private GameObject emptyState;
        [SerializeField] private Button button;
        [SerializeField] private Text iconText;

        private int index = -1;
        private ItemEntry entry;

        public event Action<int> Clicked;

        public int Index => index;
        public ItemEntry Entry => entry;

        private void Awake()
        {
            if (!button) button = GetComponent<Button>();
            if (button) button.onClick.AddListener(RaiseClicked);
        }

        private void OnDestroy()
        {
            if (button) button.onClick.RemoveListener(RaiseClicked);
        }

        private void RaiseClicked() => Clicked?.Invoke(index);

        public void Bind(ItemEntry item, int cellIndex)
        {
            entry = item;
            index = cellIndex;

            bool valid = item.IsValid;
            if (background)
            {
                background.enabled = true;
                background.color = valid ? UiTheme.RarityTile(item.Rarity) : UiTheme.CellBase;
            }

            if (emptyState) emptyState.SetActive(!valid);

            if (icon)
            {
                var sprite = valid ? item.Thumb : null;
                icon.enabled = valid && sprite != null;
                if (sprite != null)
                {
                    icon.sprite = sprite;
                    icon.color = Color.white;
                    // 缩略图是 64x64 正方形，格子由 AspectRatioFitter 保证 1:1；
                    // 仍开 preserveAspect，避免将来换成非正方形贴图时被拉伸。
                    icon.preserveAspect = true;
                }
                else if (valid) icon.color = UiTheme.RarityBadge(item.Rarity);
            }

            if (iconText)
            {
                iconText.enabled = valid && !item.HasThumb;
                if (valid) iconText.text = item.Glyph;
            }

            if (valueText)
            {
                valueText.text = valid ? item.TotalValue.ToString() : string.Empty;
                valueText.enabled = valid;
            }

            if (countText)
            {
                // 规则：可堆叠物品（非装备）始终显示数量，包括 1；装备为唯一件，不显示数量。
                bool showCount = valid && !item.IsEquipment;
                countText.text = showCount ? "×" + item.Quantity : string.Empty;
                countText.enabled = showCount;
                if (valid) countText.color = UiTheme.RarityText(item.Rarity);
            }

            if (button) button.interactable = valid;
        }

        public void BindEmpty()
        {
            entry = default;
            if (background)
            {
                background.enabled = true;
                background.color = UiTheme.CellBase;
            }
            if (emptyState) emptyState.SetActive(true);
            if (icon) icon.enabled = false;
            if (iconText) iconText.enabled = false;
            if (valueText)
            {
                valueText.text = string.Empty;
                valueText.enabled = false;
            }
            if (countText)
            {
                countText.text = string.Empty;
                countText.enabled = false;
            }
            if (button) button.interactable = false;
        }

        /// <summary>新物品入包时播放一次 pop 动效（见样式表 .cell.new）。</summary>
        public void PlayNewPulse()
        {
            var rt = transform as RectTransform;
            if (!rt) return;
            rt.localScale = Vector3.one * 0.6f;
            var tween = FindTween();
            if (tween != null) tween.PunchScale(rt, 0.08f, 0.3f);
            else rt.localScale = Vector3.one;
        }

        private UiTween cachedTween;

        private IUiTween FindTween()
        {
            if (cachedTween) return cachedTween;
            cachedTween = GetComponentInParent<UiTween>();
            return cachedTween;
        }
    }
}
