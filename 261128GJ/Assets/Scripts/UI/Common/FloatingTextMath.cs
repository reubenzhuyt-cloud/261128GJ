using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 跳字的全部纯计算：颜色、字号、错开偏移、掉落文本解析。
    /// 刻意不碰任何 Unity 对象，便于 EditMode 直接断言（真实池化在 PlayMode 验）。
    /// </summary>
    public static class FloatingTextMath
    {
        /// <summary>判定「暴击」用的金色闪烁阈值之类的业务侧常量不放这里；本类只管表现映射。</summary>
        public const int CritFontBonus = 4;

        /// <summary>同帧多条跳字的横向/纵向步长（px）。</summary>
        public const float StackStepX = 18f;
        public const float StackStepY = 14f;

        /// <summary>错开最多用几个档位，之后循环复用（防止长连击飞出屏幕）。</summary>
        public const int StackSlots = 5;

        /// <summary>单条跳字的最小水平间隔（px），用于「不重叠」判定的下界。</summary>
        public const float MinHorizontalGap = 16f;

        /// <summary>单条跳字的最小纵向间隔（px）。</summary>
        public const float MinVerticalGap = 12f;

        /// <summary>一条掉落跳字里「名字×数量」的展示形态。</summary>
        public readonly struct DropLine
        {
            public readonly string Text;
            public readonly int Rarity;

            public DropLine(string text, int rarity)
            {
                Text = text;
                Rarity = rarity;
            }
        }

        // ------------------------------------------------------------------ 颜色

        /// <summary>伤害色：暴击用金色，普通用白。</summary>
        public static Color DamageColor(bool crit) => crit ? UiTheme.GoldLight : Color.white;

        /// <summary>字号：普通用正文，暴击加粗放大。</summary>
        public static int DamageFontSize(bool crit) =>
            UiTheme.Font(crit ? UiTheme.FontSize.Body + CritFontBonus : UiTheme.FontSize.Body);

        /// <summary>掉落色：按稀有度取令牌；<paramref name="rarity"/> 1..5。</summary>
        public static Color DropColor(int rarity) => UiTheme.RarityText(rarity);

        /// <summary>金币单独用金色（与「普通掉落」区分）。</summary>
        public static Color CoinColor() => UiTheme.GoldLight;

        /// <summary>回血用正向绿。</summary>
        public static Color HealColor() => UiTheme.Positive;

        /// <summary>掉落字号：比伤害小一档，避免盖住伤害。</summary>
        public static int DropFontSize() => UiTheme.Font(UiTheme.FontSize.Caption);

        // ------------------------------------------------------------------ 错开

        /// <summary>扇形扩散的层数上限：超过后循环复用最外两层，保证长连击不会飞出屏幕。</summary>
        public const int MaxStackLayers = 6;

        /// <summary>
        /// 第 <paramref name="index"/> 条跳字的 2D 偏置（确定性的斜向扇形扩散）。
        ///
        /// 形态：<c>(0,0)</c> → <c>(+18,+14)</c> → <c>(−18,+14)</c> → <c>(+36,+28)</c> → <c>(−36,+28)</c> …
        /// （即 index 1 起左右交替、逐层升高，每层步长 <see cref="StackStepX"/>/<see cref="StackStepY"/>）。
        /// 层数封顶 <see cref="MaxStackLayers"/>，之后在最外两层之间循环，避免长连击冲上屏幕外。
        ///
        /// **刻意不用随机**：同一个怪物每次掉落的排版必须一致，否则既难看也没法测。
        /// </summary>
        public static Vector2 OffsetFor(int index)
        {
            if (index <= 0) return Vector2.zero;

            int layer = (index - 1) / 2 + 1;          // 1,1,2,2,3,3,…
            int sign = (index - 1) % 2 == 0 ? 1 : -1; // +,−,+,−,…

            if (layer > MaxStackLayers)
            {
                // 超过上限后在最外两层之间来回，保持可读且不越界。
                layer = MaxStackLayers - ((index - 1) / 2) % 2;
            }

            return new Vector2(sign * layer * StackStepX, layer * StackStepY);
        }

        /// <summary>
        /// 两条偏置是否足够分开（水平差 ≥ <see cref="MinHorizontalGap"/> **或** 垂直差 ≥
        /// <see cref="MinVerticalGap"/> 即视为不重叠）。供测试与 spawner 的避让判定共用。
        /// </summary>
        public static bool IsSeparated(Vector2 a, Vector2 b) =>
            Mathf.Abs(a.x - b.x) >= MinHorizontalGap || Mathf.Abs(a.y - b.y) >= MinVerticalGap;

        /// <summary>第 <paramref name="index"/> 条跳字的纵向偏移（每条略高一点，避免完全重叠）。</summary>
        public static float StackLiftFor(int index) => Mathf.Min(24f, Mathf.Max(0, index) * 6f);

        // ------------------------------------------------------------------ 掉落文本

        /// <summary>
        /// 解析 <see cref="Gameplay.CombatEvent.Detail"/> 形态的掉落串，例如
        /// <c>"coin×12 slime_gel×2"</c> → <c>["coin×12", "slime_gel×2"]</c>。
        ///
        /// 分隔符兼容半角/全角空格、逗号与 <c>·</c>；条目内保留原文（不做 id→名字翻译，
        /// 那是调用方用 catalog 的事，本纯函数只在测试里固定行为）。
        /// </summary>
        public static List<string> SplitDropParts(string detail)
        {
            var parts = new List<string>();
            if (string.IsNullOrWhiteSpace(detail)) return parts;

            var current = new StringBuilder();
            foreach (char c in detail)
            {
                bool separator = c == ' ' || c == '\t' || c == ',' || c == '，' || c == '·' || c == '、';
                if (separator)
                {
                    if (current.Length > 0)
                    {
                        parts.Add(current.ToString());
                        current.Clear();
                    }
                    continue;
                }

                current.Append(c);
            }

            if (current.Length > 0) parts.Add(current.ToString());
            return parts;
        }

        /// <summary>
        /// 从 <c>"coin×12"</c> 这类条目里拆出 id 与数量。
        /// 认不出数量时按 1 处理（宁可显示 `id` 也不丢信息）。
        /// </summary>
        public static bool TryParseDropPart(string part, out string id, out int count)
        {
            id = null;
            count = 1;
            if (string.IsNullOrWhiteSpace(part)) return false;

            int mark = part.IndexOfAny(new[] { '×', 'x', 'X', '*' });
            if (mark <= 0)
            {
                id = part.Trim();
                return id.Length > 0;
            }

            id = part.Substring(0, mark).Trim();
            string tail = part.Substring(mark + 1).Trim();

            if (int.TryParse(tail, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed > 0)
                count = parsed;

            return id.Length > 0;
        }

        /// <summary>构造展示文案：<c>名字×N</c>（数量为 1 时省略后缀，减少噪声）。</summary>
        public static string FormatDrop(string displayName, int count)
        {
            string name = string.IsNullOrWhiteSpace(displayName) ? "?" : displayName.Trim();
            return count > 1 ? name + "×" + count.ToString(CultureInfo.InvariantCulture) : name;
        }

        /// <summary>金币条目的 id 判定（掉落串里 coin 是唯一走金色 + 专属名字的条目）。</summary>
        public static bool IsCoin(string id) =>
            !string.IsNullOrEmpty(id) && string.Equals(id.Trim(), "coin", System.StringComparison.OrdinalIgnoreCase);
    }
}
