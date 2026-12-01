using ExpeditionAnew.Core;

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

        public static EquipmentEntry From(ItemEntry entry) => new(entry.Id, entry.Definition);

        public override string ToString() => $"{Name} ({Power})";
    }
}
