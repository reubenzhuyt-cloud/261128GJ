using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public sealed class P2Snapshot
    {
        public int power;
        public int gold;
        public IReadOnlyList<EquipmentSlotData> slots = Array.Empty<EquipmentSlotData>();
        public IReadOnlyList<UpgradeCardData> attributes = Array.Empty<UpgradeCardData>();
        public IReadOnlyList<UpgradeCardData> facilities = Array.Empty<UpgradeCardData>();
        public IReadOnlyList<ItemEntry> gear = Array.Empty<ItemEntry>();
        public IReadOnlyDictionary<string, int> materials = new Dictionary<string, int>();
    }

    public sealed class P2View : MonoBehaviour
    {
        private const string EquipTitle = "装备装配";
        private const string AttributeTitle = "个人属性";
        private const string FacilityTitle = "藏身处建设";
        private const string GearSummary = "远征仓库 · 仅显示装备 · 按战力排序";

        [SerializeField] private EquipDollView doll;
        [SerializeField] private EquipSlotView[] slots = Array.Empty<EquipSlotView>();
        [SerializeField] private StorageGridView gearGrid;
        [SerializeField] private Text gearCountLabel;
        [SerializeField] private Text gearSummaryLabel;
        [SerializeField] private Text equipSectionTitle;
        [SerializeField] private Text attributeSectionTitle;
        [SerializeField] private Text facilitySectionTitle;
        [SerializeField] private UpgradeGridView attributeGrid;
        [SerializeField] private UpgradeGridView facilityGrid;
        [SerializeField] private CanvasGroup pageGroup;
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private MonoBehaviour tweenProvider;

        private bool wired;
        private IUiTween tween;
        private bool tweenResolved;

        public event Action<int> SlotClicked;
        public event Action<ItemEntry> GearClicked;
        public event Action<UpgradeCardData> AttributeClicked;
        public event Action<UpgradeCardData> FacilityClicked;

        private IUiTween Tween =>
            UiTweenAccess.Resolve(tweenProvider, this, ref tween, ref tweenResolved);

        private void Awake()
        {
            Wire();
            ApplyStaticLabels();
        }

        private void OnEnable()
        {
            tweenResolved = false;
            tween = null;
            Wire();
            ApplyStaticLabels();
        }

        private void ApplyTextColors()
        {
            if (gearSummaryLabel) gearSummaryLabel.color = UiTheme.TextMutedOnLight;
            if (gearCountLabel) gearCountLabel.color = UiTheme.TextMutedOnLight;
            if (equipSectionTitle) equipSectionTitle.color = UiTheme.TextOnLight;
            if (attributeSectionTitle) attributeSectionTitle.color = UiTheme.TextOnLight;
            if (facilitySectionTitle) facilitySectionTitle.color = UiTheme.TextOnLight;
        }

        private bool LabelsCollide => gearCountLabel && gearCountLabel == gearSummaryLabel;

        private void ApplyStaticLabels()
        {
            if (equipSectionTitle) equipSectionTitle.text = EquipTitle;
            if (attributeSectionTitle) attributeSectionTitle.text = AttributeTitle;
            if (facilitySectionTitle) facilitySectionTitle.text = FacilityTitle;
            ApplyTextColors();
            if (LabelsCollide)
            {
                gearCountLabel.text = GearSummary + " · 0 件";
                return;
            }
            if (gearSummaryLabel) gearSummaryLabel.text = GearSummary;
            if (gearCountLabel) gearCountLabel.text = "0 件";
        }

        private void ApplyGearCount(int count)
        {
            if (LabelsCollide)
            {
                gearCountLabel.text = GearSummary + " · " + count + " 件";
                return;
            }
            if (gearSummaryLabel) gearSummaryLabel.text = GearSummary;
            if (gearCountLabel) gearCountLabel.text = count + " 件";
        }

        private void OnDestroy()
        {
            if (doll) doll.SlotClicked -= ForwardSlot;
            if (gearGrid) gearGrid.CellSelected -= ForwardGear;
            if (attributeGrid) attributeGrid.CardClicked -= ForwardAttribute;
            if (facilityGrid) facilityGrid.CardClicked -= ForwardFacility;
        }

        private void Wire()
        {
            if (wired) return;
            wired = true;
            if (doll) doll.SlotClicked += ForwardSlot;
            if (gearGrid) gearGrid.CellSelected += ForwardGear;
            if (attributeGrid) attributeGrid.CardClicked += ForwardAttribute;
            if (facilityGrid) facilityGrid.CardClicked += ForwardFacility;
        }

        private void ForwardSlot(int index) => SlotClicked?.Invoke(index);
        private void ForwardGear(ItemEntry entry) => GearClicked?.Invoke(entry);
        private void ForwardAttribute(UpgradeCardData data) => AttributeClicked?.Invoke(data);
        private void ForwardFacility(UpgradeCardData data) => FacilityClicked?.Invoke(data);

        public void SetVisible(bool visible)
        {
            if (pageGroup)
            {
                pageGroup.alpha = visible ? 1f : 0f;
                pageGroup.interactable = visible;
                pageGroup.blocksRaycasts = visible;
            }
            var active = Tween;
            if (active == null || !pageGroup) return;
            if (visible) active.FadeIn(pageGroup);
            else active.FadeOut(pageGroup);
        }

        public void RefreshFromState(P2Snapshot snapshot)
        {
            if (snapshot == null) return;

            if (doll)
            {
                doll.BindSlots(snapshot.slots);
                doll.SetPower(snapshot.power);
            }

            if (slots != null)
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    if (!slots[i]) continue;
                    var entry = snapshot.slots != null && i < snapshot.slots.Count
                        ? snapshot.slots[i]
                        : EquipmentSlotData.Empty(i,
                            EquipDollView.SlotIds[Mathf.Min(i, EquipDollView.SlotIds.Length - 1)], string.Empty);
                    slots[i].Bind(entry.index, entry.slotName, entry.icon, entry.filled);
                }
            }

            if (gearGrid) gearGrid.SetItems(snapshot.gear, StorageGridMode.Ware);
            ApplyGearCount(snapshot.gear?.Count ?? 0);
            ApplyTextColors();

            if (attributeGrid) attributeGrid.SetCards(snapshot.attributes);
            if (facilityGrid) facilityGrid.SetCards(snapshot.facilities);

            if (attributeGrid) attributeGrid.RefreshAffordability(snapshot.gold, snapshot.materials);
            if (facilityGrid) facilityGrid.RefreshAffordability(snapshot.gold, snapshot.materials);

            if (scroll) scroll.verticalNormalizedPosition = 1f;
        }
    }
}
