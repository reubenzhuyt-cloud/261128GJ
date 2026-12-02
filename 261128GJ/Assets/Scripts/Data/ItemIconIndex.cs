using System;
using System.Collections.Generic;
using UnityEngine;

namespace ExpeditionAnew.Data
{
    /// <summary>
    /// 物品 ID → 图标精灵的只读索引。物品定义本身（<see cref="ExpeditionAnew.Core.ExpeditionRules.Item"/>）
    /// 住在 Core 层不能带 UnityEngine 类型，所以图标单独走这条旁路，由
    /// <see cref="ExpeditionItemCatalog.LoadRules"/> 在每次构建规则时刷新。
    /// </summary>
    public static class ItemIconIndex
    {
        private static Dictionary<string, Sprite> icons = new(StringComparer.Ordinal);
        private static Dictionary<string, Sprite> thumbs = new(StringComparer.Ordinal);

        internal static void Rebuild(IEnumerable<ExpeditionItemAsset> items)
        {
            var nextIcons = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            var nextThumbs = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            if (items != null)
            {
                foreach (var item in items)
                {
                    if (!item || string.IsNullOrWhiteSpace(item.Id)) continue;
                    nextIcons[item.Id] = item.Icon;
                    nextThumbs[item.Id] = item.IconThumb;
                }
            }
            icons = nextIcons;
            thumbs = nextThumbs;
        }

        /// <summary>取大图精灵；未注册或未绑定返回 null。供物品详情等大尺寸视图使用。</summary>
        public static Sprite Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return icons.TryGetValue(id, out var sprite) ? sprite : null;
        }

        /// <summary>
        /// 取小尺寸显示用精灵：优先缩略图，缺失时回退大图，都没有返回 null（调用方回退到 glyph 文本）。
        /// </summary>
        public static Sprite GetThumb(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (thumbs.TryGetValue(id, out var thumb) && thumb != null) return thumb;
            return Get(id);
        }

        /// <summary>是否有缩略图（不含大图回退）。</summary>
        public static bool HasThumb(string id) =>
            !string.IsNullOrEmpty(id) && thumbs.TryGetValue(id, out var thumb) && thumb != null;
    }
}
