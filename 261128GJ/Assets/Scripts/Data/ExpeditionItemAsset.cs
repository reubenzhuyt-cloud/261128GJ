using UnityEngine;
using ExpeditionAnew.Core;

namespace ExpeditionAnew.Data
{
    [CreateAssetMenu(menuName = "Expedition/Item")]
    public sealed class ExpeditionItemAsset : ScriptableObject
    {
        [SerializeField, Tooltip("Stable ID used by saves and expedition rules.")]
        private string id;
        [SerializeField, Tooltip("大图：用于物品详情的立绘区（Icon/*.png, 256x256）。")]
        private Sprite icon;
        [SerializeField, Tooltip("缩略图：用于背包/仓库格子、装备槽等小尺寸显示（Icon_64/*.png, 64x64）。")]
        private Sprite iconThumb;
        [SerializeField] private ExpeditionRules.Item definition = new();

        internal string Id => id;

        /// <summary>大图精灵，供物品详情/对比等「打开物品」视图使用；缺失时回退到 <c>glyph</c> 占位。</summary>
        public Sprite Icon => icon;

        /// <summary>缩略图精灵，供背包/仓库/装备槽等小尺寸显示使用；缺失时回退到 <see cref="Icon"/>，再回退到 <c>glyph</c>。</summary>
        public Sprite IconThumb => iconThumb;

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
