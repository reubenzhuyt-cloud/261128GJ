using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 视觉令牌，数值全部来自 docs/ui/expedition-anew-ui-mockup.html。
    /// 只放常量与纯映射，不持有任何场景对象。
    /// </summary>
    public static class UiTheme
    {
        // ---- 浅色基底 ----
        public static readonly Color Bg = new Color32(0xf4, 0xef, 0xe3, 0xff);
        public static readonly Color Paper = new Color32(0xff, 0xfd, 0xf8, 0xff);
        public static readonly Color PaperWarm = new Color32(0xfd, 0xfa, 0xf3, 0xff);
        public static readonly Color Ink = new Color32(0x2c, 0x27, 0x21, 0xff);
        public static readonly Color Muted = new Color32(0x7d, 0x74, 0x65, 0xff);

        // ---- 浅色卡上的文字（WCAG 对比度，基准底 #fffdf8）----
        /// <summary>主文本 #2c2721，对 #fffdf8 约 14.6:1。</summary>
        public static readonly Color TextOnLight = new Color32(0x2c, 0x27, 0x21, 0xff);
        /// <summary>次文本 #6b6154，对 #fffdf8 约 5.97:1，满足 AA 4.5:1。</summary>
        public static readonly Color TextMutedOnLight = new Color32(0x6b, 0x61, 0x54, 0xff);
        /// <summary>三级文本 #8a7f6d，对 #fffdf8 约 3.87:1；仅可用于大字（≥24px，或 ≥18.66px 粗体）。</summary>
        public static readonly Color TextFaintOnLight = new Color32(0x8a, 0x7f, 0x6d, 0xff);

        // ---- 金色 / 危险 ----
        public static readonly Color Gold = new Color32(0xa3, 0x83, 0x3f, 0xff);
        public static readonly Color GoldDeep = new Color32(0x8a, 0x6a, 0x2c, 0xff);
        public static readonly Color GoldLight = new Color32(0xd8, 0xb8, 0x66, 0xff);
        public static readonly Color GoldButton = new Color32(0xe8, 0xcd, 0x8b, 0xff);
        public static readonly Color GoldButtonText = new Color32(0x33, 0x26, 0x0f, 0xff);
        public static readonly Color Danger = new Color32(0xb0, 0x4a, 0x40, 0xff);
        public static readonly Color Positive = new Color32(0x8f, 0xd8, 0xa0, 0xff);
        public static readonly Color Negative = new Color32(0xd9, 0x8c, 0x82, 0xff);

        // ---- 深色面 ----
        public static readonly Color DarkSurface = new Color32(0x1b, 0x1e, 0x23, 0xff);
        public static readonly Color EmptyCell = new Color32(0x23, 0x27, 0x2d, 0xff);
        public static readonly Color CellBase = new Color32(0x2b, 0x30, 0x37, 0xff);
        public static readonly Color CardDark = new Color32(0x1e, 0x21, 0x27, 0xff);
        public static readonly Color Cream = new Color32(0xef, 0xe7, 0xd6, 0xff);
        public static readonly Color LabelDim = new Color32(0x9a, 0xa0, 0xa9, 0xff);
        public static readonly Color BodyOnDark = new Color32(0xec, 0xe7, 0xd9, 0xff);

        // ---- 仓库格 ----
        public const float GridGap = 3f;
        public const float CellSquare = 1f;
        /// <summary>列数上限（不是实际列数）：实际列数由可用宽度 ÷ 最小格宽推导，见 StorageGridMath。</summary>
        public const int GridColumns = 8;

        // ---- 关卡三态（符号 / 标签共用，勿在视图里硬编码） ----
        /// <summary>进行中：绿 #3fd05a。</summary>
        public static readonly Color StageActive = new Color32(0x3f, 0xd0, 0x5a, 0xff);
        /// <summary>已完成：琥珀 #d8b866。</summary>
        public static readonly Color StageDone = new Color32(0xd8, 0xb8, 0x66, 0xff);
        /// <summary>未挑战：灰 #6b6154。</summary>
        public static readonly Color StagePending = new Color32(0x6b, 0x61, 0x54, 0xff);

        /// <summary>仓库格底色，参数为 1..5 稀有度（1 = 普通）。</summary>
        public static Color RarityTile(int rarity)
        {
            switch (Mathf.Clamp(rarity, 1, 5))
            {
                case 2: return new Color32(0x2c, 0x44, 0x38, 0xff);
                case 3: return new Color32(0x27, 0x3c, 0x57, 0xff);
                case 4: return new Color32(0x3a, 0x2a, 0x52, 0xff);
                case 5: return new Color32(0x4f, 0x36, 0x17, 0xff);
                default: return CellBase;
            }
        }

        /// <summary>仓库格数量角标颜色，参数为 1..5 稀有度。</summary>
        public static Color RarityText(int rarity)
        {
            switch (Mathf.Clamp(rarity, 1, 5))
            {
                case 2: return new Color32(0xa8, 0xe3, 0xb3, 0xff);
                case 3: return new Color32(0xb6, 0xd6, 0xf5, 0xff);
                case 4: return new Color32(0xdc, 0xc4, 0xff, 0xff);
                case 5: return new Color32(0xff, 0xd9, 0x7a, 0xff);
                default: return Color.white;
            }
        }

        /// <summary>稀有度徽章 / 图标文字颜色，参数为 1..5 稀有度。</summary>
        public static Color RarityBadge(int rarity)
        {
            switch (Mathf.Clamp(rarity, 1, 5))
            {
                case 2: return new Color32(0x8f, 0xc7, 0x9a, 0xff);
                case 3: return new Color32(0x8f, 0xb7, 0xe0, 0xff);
                case 4: return new Color32(0xc3, 0xa5, 0xea, 0xff);
                case 5: return new Color32(0xe8, 0xc7, 0x66, 0xff);
                default: return new Color32(0xb8, 0xbe, 0xc6, 0xff);
            }
        }

        public static string RarityName(int rarity)
        {
            switch (Mathf.Clamp(rarity, 1, 5))
            {
                case 2: return "精良";
                case 3: return "稀有";
                case 4: return "史诗";
                case 5: return "传说";
                default: return "普通";
            }
        }

        /// <summary>把规则里的 rarity 字符串映射为 1..5。</summary>
        public static int RarityOf(string rarity)
        {
            switch (rarity)
            {
                case "uncommon": return 2;
                case "rare": return 3;
                case "epic": return 4;
                case "legend": return 5;
                default: return 1;
            }
        }

        /// <summary>圆角半径（px），取自样式表。</summary>
        public static class Radius
        {
            public const float Cell = 4f;
            public const float Chip = 9f;
            public const float Button = 11f;
            public const float ButtonTall = 13f;
            public const float Card = 14f;
            public const float Dialog = 16f;
            public const float Panel = 18f;
            public const float Sheet = 20f;
        }

        /// <summary>字号（px），取自样式表，赋值给 Text 时取整。</summary>
        public static class FontSize
        {
            public const float Tag = 8.5f;
            public const float Micro = 9f;
            public const float Caption = 10f;
            public const float Small = 10.5f;
            public const float Body = 11f;
            public const float BodyPlus = 11.5f;
            public const float Label = 12f;
            public const float LabelPlus = 12.5f;
            public const float Text = 13f;
            public const float TextPlus = 13.5f;
            public const float Button = 14f;
            public const float Large = 15f;
            public const float Heading = 16f;
            public const float Section = 18f;
            public const float Title = 19f;
            public const float Clock = 21f;
            public const float Big = 22f;
            public const float Glyph = 24f;
            public const float Art = 28f;
        }

        public static int Font(float size) => Mathf.Max(1, Mathf.RoundToInt(size));
    }
}
