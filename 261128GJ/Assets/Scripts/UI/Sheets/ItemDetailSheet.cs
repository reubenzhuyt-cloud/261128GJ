using UnityEngine;
using UnityEngine.UI;
using ExpeditionAnew.Data;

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
        [SerializeField] private Image titleBackGround;

        [Header("立绘")]
        [SerializeField] private Image artImage;
        [Tooltip("显示 RenderTexture 的子节点 RawImage（同一 GameObject 上不能再加第二个 Graphic）。")]
        [SerializeField] private RawImage artTexture;
        [Tooltip("立绘使用的 RenderTexture，由检视相机渲染到该纹理。")]
        [SerializeField] private RenderTexture iconTexture;
        [Tooltip("立绘检视旋转（拖动转动物品主体）。")]
        [SerializeField] private IconInspector inspector;
        [SerializeField] private Image artGlyphBackground;
        [SerializeField] private Text artGlyph;

        [Header("展示底板着色")]
        [Tooltip("检视场景里铺在立绘下方的地板（ShowPlane，内置 Plane + URP/Lit）。留空时不改色。")]
        [SerializeField] private Renderer showPlaneRenderer;
        [Tooltip("稀有度对底板底色的着色强度：0 = 完全不染色（恒为 neutral），1 = 完全用稀有度色。")]
        [Range(0f, 1f)]
        [SerializeField] private float showPlaneRarityStrength = 1f;
        [Tooltip("无稀有度 / 关闭时的回落底色，与场景现状 _BaseColor=(0.5,0.5,0.5,1) 一致。")]
        [SerializeField] private Color showPlaneNeutralColor = new Color(0.5f, 0.5f, 0.5f, 1f);

        [Header("信息表 4 行")]
        [SerializeField] private Text stackValue;
        [SerializeField] private Text rarityValue;
        [SerializeField] private Text typeValue;
        [SerializeField] private Text totalValue;

        [Header("描述与关闭")]
        [SerializeField] private Text descriptionText;
        [SerializeField] private Button closeButton;

        private ItemEntry current;
        private bool warnedNoTexture;
        private bool warnedNoIconTexture;
        private bool warnedNoInspector;
        private bool warnedNoShowPlane;

        /// <summary>展示底板 `_BaseColor` 的属性 id（URP/Lit 的主色叫 `_BaseColor`，不是 `_Color`）。</summary>
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>写底板颜色用的复用属性块；绝不用 <c>renderer.material</c>（会造材质实例）。</summary>
        private MaterialPropertyBlock showPlaneBlock;

        public ItemEntry Current => current;

        protected override void Awake()
        {
            base.Awake();
            if (closeButton) closeButton.onClick.AddListener(Close);
            BindIconTexture();
        }

        // SheetBase.Awake 会把自身 SetActive(false)，之后 Show() 重新激活时靠这里补绑一次。
        private void OnEnable() => BindIconTexture();

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (closeButton) closeButton.onClick.RemoveListener(Close);
        }

        public void Open(ItemEntry entry)
        {
            current = entry;
            Apply(entry);
            if (inspector) inspector.ResetInspection();
            Show();
        }

        public void Close() => Hide();

        /// <summary>关闭时把底板颜色复原为中性色，避免下一件物品继承上一件的稀有度色。</summary>
        public override void Hide()
        {
            ApplyShowPlaneColor(showPlaneNeutralColor);
            base.Hide();
        }

        /// <summary>
        /// 稀有度 → 底板底色的纯函数：把 <see cref="UiTheme.RarityBadge"/> 的色按
        /// <paramref name="strength"/> 从 <paramref name="neutral"/> 线性混过去。
        /// rarity 会 clamp 到 [1,5]；strength = 0 时恒等于 neutral。
        /// </summary>
        public static Color ShowPlaneColorFor(int rarity, Color neutral, float strength)
        {
            Color target = UiTheme.RarityBadge(Mathf.Clamp(rarity, 1, 5));
            target.a = neutral.a;
            return Color.Lerp(neutral, target, Mathf.Clamp01(strength));
        }

        /// <summary>把颜色写进底板的 `_BaseColor`；缺引用只告警一次并静默跳过。</summary>
        private void ApplyShowPlaneColor(Color color)
        {
            if (!showPlaneRenderer)
            {
                if (!warnedNoShowPlane)
                {
                    warnedNoShowPlane = true;
                    GameLog.WarnAlways(LogCategory.UI, $"[{nameof(ItemDetailSheet)}] 缺少序列化引用「showPlaneRenderer」，展示底板不随稀有度着色。");
                }
                return;
            }

            if (showPlaneBlock == null) showPlaneBlock = new MaterialPropertyBlock();
            showPlaneRenderer.GetPropertyBlock(showPlaneBlock);
            showPlaneBlock.SetColor(BaseColorId, color);
            showPlaneRenderer.SetPropertyBlock(showPlaneBlock);
        }

        private void Apply(ItemEntry entry)
        {
            if (!inspector && !warnedNoInspector)
            {
                warnedNoInspector = true;
                GameLog.WarnAlways(LogCategory.UI, $"[{nameof(ItemDetailSheet)}] 缺少序列化引用「inspector」，物品检视旋转不可用。");
            }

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
                if (artTexture) artTexture.enabled = false;
                if (inspector) inspector.SetIcon(null);
                ApplyShowPlaneColor(showPlaneNeutralColor);
                return;
            }

            int rarity = entry.Rarity;
            var badge = UiTheme.RarityBadge(rarity);
            var sprite = entry.Icon;
            bool hasIcon = entry.HasIcon && sprite != null;

            if (inspector) inspector.SetIcon(sprite);
            ApplyShowPlaneColor(ShowPlaneColorFor(rarity, showPlaneNeutralColor, showPlaneRarityStrength));

            if (titleText) titleText.text = entry.Name;

            if (rarityBadge)
            {
                rarityBadge.text = UiTheme.RarityName(rarity);
                rarityBadge.color = badge;
            }

            if (titleBackGround)
            {
                var tint = badge;
                tint.a = 0.18f;
                titleBackGround.color = tint;
            }

            if (artImage)
            {
                artImage.sprite = sprite;
                if (sprite != null)
                {
                    artImage.color = Color.white;
                }
                else
                {
                    var tile = UiTheme.RarityTile(rarity);
                    tile.a = 1f;
                    artImage.color = tile;
                }
            }

            // 有立绘时由 RenderTexture 出图，没有立绘时退回稀有度色块 + 字形。
            if (artTexture)
            {
                artTexture.enabled = hasIcon;
                if (hasIcon) BindIconTexture();
            }

            if (artGlyphBackground)
            {
                var shade = Color.black;
                shade.a = 0.28f;
                artGlyphBackground.color = shade;
            }

            if (artGlyph)
            {
                artGlyph.text = entry.HasIcon ? string.Empty : entry.Glyph;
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

        /// <summary>把检视相机的 RenderTexture 交给立绘 RawImage；缺失引用只告警一次。</summary>
        private void BindIconTexture()
        {
            if (!artTexture)
            {
                if (!warnedNoTexture)
                {
                    warnedNoTexture = true;
                    GameLog.WarnAlways(LogCategory.UI, $"[{nameof(ItemDetailSheet)}] 缺少序列化引用「artTexture」，立绘 RenderTexture 无法显示。");
                }
                return;
            }

            if (iconTexture == null && !warnedNoIconTexture)
            {
                warnedNoIconTexture = true;
                GameLog.WarnAlways(LogCategory.UI, $"[{nameof(ItemDetailSheet)}] 缺少序列化引用「iconTexture」，立绘区将为空。");
            }

            if (artTexture.texture != iconTexture) artTexture.texture = iconTexture;
        }
    }
}
