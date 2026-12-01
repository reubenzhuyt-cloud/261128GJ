using ExpeditionAnew.Core;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// UI 层物品条目：物品定义 + 数量。
    /// ExpeditionItemAsset 的 Id / CreateDefinition 是 Expedition.Data 的 internal 成员，
    /// UI 程序集读不到，因此这里绑定 ExpeditionRules.Item（由 ExpeditionItemCatalog 产出的规则目录）。
    /// </summary>
    public readonly struct ItemEntry
    {
        public readonly string Id;
        public readonly ExpeditionRules.Item Definition;
        public readonly int Quantity;

        public ItemEntry(string id, ExpeditionRules.Item definition, int quantity)
        {
            Id = id;
            Definition = definition;
            Quantity = quantity;
        }

        public bool IsValid => !string.IsNullOrEmpty(Id) && Definition != null && Quantity > 0;

        public string Name => Definition?.name ?? string.Empty;
        public string Glyph => Definition?.glyph ?? string.Empty;
        public string Type => Definition?.type ?? string.Empty;
        public string Description => Definition?.description ?? string.Empty;
        public string Slot => Definition?.slot;
        public int Rarity => UiTheme.RarityOf(Definition?.rarity);
        public int UnitValue => Definition?.value ?? 0;
        public int TotalValue => UnitValue * Quantity;
        public bool IsEquipment => !string.IsNullOrEmpty(Definition?.slot);

        /// <summary>从规则目录解析一条物品；id 不存在时返回无效条目。</summary>
        public static ItemEntry From(string id, int quantity, ExpeditionRules rules)
        {
            if (rules?.catalog == null || !rules.catalog.TryGetValue(id, out var definition))
                return default;
            return new ItemEntry(id, definition, quantity);
        }

        public EquipmentEntry ToEquipment() => new(Id, Definition);

        public override string ToString() => $"{Name} x{Quantity}";
    }
}
