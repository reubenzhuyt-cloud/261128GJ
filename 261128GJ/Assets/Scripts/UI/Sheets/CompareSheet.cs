using System;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// 穿戴对比表，对应样式表 .cmp-sheet / .cmp-card。
    /// 主按钮语义按战力差翻转（见 openCompare）：
    ///   delta &gt;= 0 → 金色「装备」；delta &lt; 0 → 米色次级「放弃」。
    /// </summary>
    public sealed class CompareSheet : SheetBase
    {
        [Header("当前装备")]
        [SerializeField] private Image currentArt;
        [SerializeField] private Text currentGlyph;
        [SerializeField] private Text currentName;
        [SerializeField] private Text currentPower;
        [SerializeField] private Text currentRarity;

        [Header("候选装备")]
        [SerializeField] private Image candidateArt;
        [SerializeField] private Text candidateGlyph;
        [SerializeField] private Text candidateName;
        [SerializeField] private Text candidatePower;
        [SerializeField] private Text candidateRarity;

        [Header("战力差")]
        [SerializeField] private Text deltaText;
        [SerializeField] private Text powerBeforeText;
        [SerializeField] private Text powerAfterText;

        [Header("按钮")]
        [SerializeField] private Button primaryButton;
        [SerializeField] private Text primaryLabel;
        [SerializeField] private Image primaryBackground;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Text cancelLabel;

        private EquipmentEntry equippedEntry;
        private EquipmentEntry candidateEntry;
        private Action<EquipmentEntry> wearCallback;

        public EquipmentEntry Candidate => candidateEntry;

        protected override void Awake()
        {
            base.Awake();
            if (primaryButton) primaryButton.onClick.AddListener(Confirm);
            if (cancelButton) cancelButton.onClick.AddListener(Cancel);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (primaryButton) primaryButton.onClick.RemoveListener(Confirm);
            if (cancelButton) cancelButton.onClick.RemoveListener(Cancel);
        }

        public void Open(EquipmentEntry? current, EquipmentEntry candidate, Action<EquipmentEntry> onWear)
        {
            equippedEntry = current ?? default;
            candidateEntry = candidate;
            wearCallback = onWear;

            int equippedPower = equippedEntry.IsValid ? equippedEntry.Power : 0;
            int candidatePowerValue = candidateEntry.IsValid ? candidateEntry.Power : 0;
            int delta = candidatePowerValue - equippedPower;

            ApplySide(equippedEntry, currentArt, currentGlyph, currentName, currentPower, currentRarity, true);
            ApplySide(candidateEntry, candidateArt, candidateGlyph, candidateName, candidatePower, candidateRarity, false);

            // 只拿得到本槽位两件装备，无法算全局战力总和，因此这里给出本槽位前后战力。
            if (powerBeforeText) powerBeforeText.text = equippedPower.ToString();
            if (powerAfterText) powerAfterText.text = candidatePowerValue.ToString();

            if (deltaText)
            {
                deltaText.text = delta == 0 ? string.Empty : delta > 0 ? "+" + delta : delta.ToString();
                deltaText.color = delta > 0 ? UiTheme.Positive : delta < 0 ? UiTheme.Negative : UiTheme.LabelDim;
            }

            bool worse = delta < 0;

            if (primaryLabel)
            {
                primaryLabel.text = worse ? "放弃" : equippedEntry.IsValid ? "替换穿戴" : "装备";
                primaryLabel.color = worse ? UiTheme.Ink : UiTheme.GoldButtonText;
            }
            if (primaryBackground) primaryBackground.color = worse ? UiTheme.Cream : UiTheme.GoldButton;

            if (cancelLabel) cancelLabel.text = worse ? "取消" : "放弃";

            Show();
        }

        private void Confirm()
        {
            bool sameItem = equippedEntry.IsValid && candidateEntry.IsValid && candidateEntry.Id == equippedEntry.Id;
            if (candidateEntry.IsValid && !sameItem) wearCallback?.Invoke(candidateEntry);
            Hide();
        }

        private void Cancel() => Hide();

        private static void ApplySide(EquipmentEntry gear, Image art, Text glyph, Text name, Text power, Text rarity, bool dimWhenEmpty)
        {
            int tier = gear.Rarity;
            var badge = UiTheme.RarityBadge(tier);

            if (art)
            {
                var sprite = gear.IsValid ? gear.Icon : null;
                art.sprite = sprite;
                if (sprite != null)
                {
                    art.color = Color.white;
                }
                else
                {
                    var tile = UiTheme.RarityTile(tier);
                    tile.a = 1f;
                    art.color = tile;
                }
                art.enabled = gear.IsValid;
            }

            if (glyph)
            {
                glyph.text = gear.IsValid && !gear.HasIcon ? gear.Glyph : string.Empty;
                glyph.color = badge;
            }

            if (name)
            {
                name.text = gear.IsValid ? gear.Name : "空";
                name.color = gear.IsValid || !dimWhenEmpty ? UiTheme.BodyOnDark : UiTheme.LabelDim;
            }

            if (power) power.text = gear.IsValid ? gear.Power.ToString() : "—";

            if (rarity)
            {
                rarity.text = gear.IsValid ? UiTheme.RarityName(tier) : string.Empty;
                rarity.color = badge;
            }
        }
    }
}
