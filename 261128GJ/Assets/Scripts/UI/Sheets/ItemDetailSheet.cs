using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 物品详情表，对应样式表 .item-sheet / .item-card：
    /// 190px 立绘区、稀有度徽章、4 行键值表（堆叠 / 稀有度 / 类型 / 总价值）、描述、关闭按钮。
    /// </summary>
    public sealed class ItemDetailSheet : SheetBase
    {
        [Header("头部")]
        [SerializeField] private Text titleText;
        [SerializeField] private Text rarityBadge;
        [SerializeField] private Image rarityBadgeBackground;

        [Header("立绘")]
        [SerializeField] private Image artImage;
        [SerializeField] private Image artGlyphBackground;
        [SerializeField] private Text artGlyph;

        [Header("信息表 4 行")]
        [SerializeField] private Text stackValue;
        [SerializeField] private Text rarityValue;
        [SerializeField] private Text typeValue;
        [SerializeField] private Text totalValue;

        [Header("描述与关闭")]
        [SerializeField] private Text descriptionText;
        [SerializeField] private Button closeButton;

        private ItemEntry current;

        public ItemEntry Current => current;

        protected override void Awake()
        {
            base.Awake();
            if (closeButton) closeButton.onClick.AddListener(Close);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (closeButton) closeButton.onClick.RemoveListener(Close);
        }

        public void Open(ItemEntry entry)
        {
            current = entry;
            Apply(entry);
            Show();
        }

        public void Close() => Hide();

        private void Apply(ItemEntry entry)
        {
            if (!entry.IsValid)
            {
                if (titleText) titleText.text = string.Empty;
                if (rarityBadge) rarityBadge.text = string.Empty;
                if (descriptionText) descriptionText.text = string.Empty;
                if (stackValue) stackValue.text = string.Empty;
                if (rarityValue) rarityValue.text = string.Empty;
                if (typeValue) typeValue.text = string.Empty;
                if (totalValue) totalValue.text = string.Empty;
                if (artGlyph) artGlyph.text = string.Empty;
                return;
            }

            int rarity = entry.Rarity;
            var badge = UiTheme.RarityBadge(rarity);

            if (titleText) titleText.text = entry.Name;

            if (rarityBadge)
            {
                rarityBadge.text = UiTheme.RarityName(rarity);
                rarityBadge.color = badge;
            }

            if (rarityBadgeBackground)
            {
                var tint = badge;
                tint.a = 0.18f;
                rarityBadgeBackground.color = tint;
            }

            if (artImage)
            {
                var tile = UiTheme.RarityTile(rarity);
                tile.a = 1f;
                artImage.color = tile;
            }

            if (artGlyphBackground)
            {
                var shade = Color.black;
                shade.a = 0.28f;
                artGlyphBackground.color = shade;
            }

            if (artGlyph)
            {
                artGlyph.text = entry.Glyph;
                artGlyph.color = badge;
            }

            if (stackValue) stackValue.text = entry.Quantity.ToString();
            if (rarityValue)
            {
                rarityValue.text = UiTheme.RarityName(rarity);
                rarityValue.color = badge;
            }
            if (typeValue) typeValue.text = entry.Type;
            if (totalValue) totalValue.text = entry.TotalValue.ToString();
            if (descriptionText) descriptionText.text = entry.Description;
        }
    }
}
