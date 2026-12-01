using UnityEngine;
using ExpeditionAnew.Core;

namespace ExpeditionAnew.Data
{
    [CreateAssetMenu(menuName = "Expedition/Item")]
    public sealed class ExpeditionItemAsset : ScriptableObject
    {
        [SerializeField, Tooltip("Stable ID used by saves and expedition rules.")]
        private string id;
        [SerializeField] private ExpeditionRules.Item definition = new();

        internal string Id => id;

        internal ExpeditionRules.Item CreateDefinition() => new()
        {
            name = definition.name,
            glyph = definition.glyph,
            rarity = definition.rarity,
            type = definition.type,
            description = definition.description,
            slot = string.IsNullOrWhiteSpace(definition.slot) ? null : definition.slot,
            value = definition.value,
            atk = definition.atk,
            def = definition.def,
            hp = definition.hp,
            speed = definition.speed,
            healing = definition.healing,
            starter = definition.starter
        };
    }
}
