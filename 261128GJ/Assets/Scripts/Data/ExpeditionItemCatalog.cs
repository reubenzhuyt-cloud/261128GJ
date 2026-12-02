using System;
using System.Collections.Generic;
using System.IO;
using ExpeditionAnew.Core;
using UnityEngine;

namespace ExpeditionAnew.Data
{
    [CreateAssetMenu(menuName = "Expedition/Item Catalog")]
    public sealed class ExpeditionItemCatalog : ScriptableObject
    {
        [SerializeField] private ExpeditionItemAsset[] items = Array.Empty<ExpeditionItemAsset>();

        public ExpeditionRules LoadRules(TextAsset configuration)
        {
            if (!configuration) throw new InvalidDataException("缺少远征规则配置");
            var definitions = new Dictionary<string, ExpeditionRules.Item>(StringComparer.Ordinal);
            foreach (var item in items)
            {
                if (!item || string.IsNullOrWhiteSpace(item.Id))
                    throw new InvalidDataException("物品目录含空引用或缺少物品 ID。");
                if (!definitions.TryAdd(item.Id, item.CreateDefinition()))
                    throw new InvalidDataException($"物品 ID 重复：{item.Id}");
            }
            ItemIconIndex.Rebuild(items);
            return ExpeditionRules.Parse(configuration.text, definitions);
        }
    }
}
