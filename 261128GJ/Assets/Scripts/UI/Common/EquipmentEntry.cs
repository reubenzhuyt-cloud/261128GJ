using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using UnityEngine;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// UI 层装备条目。战力按设计稿取 value（`powerTotal` 累加的是 value）。
    /// </summary>
    public readonly struct EquipmentEntry
    {
        public readonly string Id;
        public readonly ExpeditionRules.Item Definition;

        public EquipmentEntry(string id, ExpeditionRules.Item definition)
        {
            Id = id;
            Definition = definition;
        }

        public bool IsValid => Definition != null && !string.IsNullOrEmpty(Definition.slot);

        public string Name => Definition?.name ?? string.Empty;
        public string Glyph => Definition?.glyph ?? string.Empty;
        public string Slot => Definition?.slot ?? string.Empty;
        public int Power => Definition?.value ?? 0;
        public int Attack => Definition?.atk ?? 0;
        public int Defense => Definition?.def ?? 0;
        public int Rarity => UiTheme.RarityOf(Definition?.rarity);

        /// <summary>装备图标精灵（大图）；目录未绑定时为 null，调用方回退到 <see cref="Glyph"/>。</summary>
        public Sprite Icon => ItemIconIndex.Get(Id);
        public bool HasIcon => Icon != null;

        /// <summary>装备槽等小尺寸显示用缩略图：优先 <c>Icon_64</c>，缺失时回退大图。</summary>
        public Sprite Thumb => ItemIconIndex.GetThumb(Id);
        public bool HasThumb => Thumb != null;

        public static EquipmentEntry From(ItemEntry entry) => new(entry.Id, entry.Definition);

        public override string ToString() => $"{Name} ({Power})";
    }
}
