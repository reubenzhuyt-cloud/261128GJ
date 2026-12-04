using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    public sealed class P2Snapshot
    {
        public int power;
        public int equipScore;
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
        private const string ScoreLabel = "评分";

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

        /// <summary>上次绑定时的装备列表指纹；只有它变了才把页面滚回顶部。</summary>
        private int gearStamp;
        private bool gearStamped;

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
            ApplySectionTitle(0);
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

        /// <summary>
        /// 装备卡片标题 + 当前穿戴评分。评分是独立维度（<see cref="P2Snapshot.equipScore"/>），
        /// 与「战力」（<see cref="P2Snapshot.power"/>，装备 value 之和）不同；布局稿 <c>#p2</c> 把评分放在
        /// 卡片标题行，场景没有独立的评分 Text，因此串接到已有的 <see cref="equipSectionTitle"/>，
        /// 不新增节点（AGENTS.md §9）。
        /// </summary>
        private void ApplySectionTitle(int score)
        {
            if (equipSectionTitle) equipSectionTitle.text = EquipTitle + " · " + ScoreLabel + " " + score;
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

        /// <summary>
        /// 规则拒绝后的表现反馈（材料不足 / 已到设施上限）。**不参与判定**：Gameplay 已经
        /// 拒绝了这次升级，组合根在 <c>Upgrade</c>/<c>Build</c> 返回 false 时调它一次即可，
        /// 卡片会抖一下并闪红框 —— 否则玩家看到的只是「点了没反应」。
        /// 属性 id 与设施 id 互不相交，因此两张网格都查一遍也不会误伤。
        /// </summary>
        public void PlayReject(UpgradeCardData data)
        {
            if (attributeGrid) attributeGrid.PlayReject(data);
            if (facilityGrid) facilityGrid.PlayReject(data);
        }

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
            ApplySectionTitle(snapshot.equipScore);
            ApplyGearCount(snapshot.gear?.Count ?? 0);
            ApplyTextColors();

            if (attributeGrid) attributeGrid.SetCards(snapshot.attributes);
            if (facilityGrid) facilityGrid.SetCards(snapshot.facilities);

            if (attributeGrid) attributeGrid.RefreshAffordability(snapshot.gold, snapshot.materials);
            if (facilityGrid) facilityGrid.RefreshAffordability(snapshot.gold, snapshot.materials);

            ResetScrollToTopOnContentChange(snapshot.gear);
        }

        /// <summary>
        /// 装备列表**真的变了**才把整页滚回顶部。
        ///
        /// 这是「P2 上下滑动没反应」的根因：`RefreshFromState` 由组合根按签名变化逐帧调用，
        /// 而原实现在这里**无条件**写 `verticalNormalizedPosition = 1f`。玩家每拖一段，
        /// 下一帧刷新就把它拉回顶部，表现为页面纹丝不动（ScrollRect 收得到拖拽，位置却被立刻覆写）。
        /// 这里改成按「装备 id + 数量」的指纹判定：只有内容集合变化（换装、拾取、卖出）才复位，
        /// 单纯滚动、属性/设施刷新都不再动滚动位置。
        /// </summary>
        private void ResetScrollToTopOnContentChange(IReadOnlyList<ItemEntry> gear)
        {
            if (!scroll) return;

            int stamp = GearStamp(gear);
            if (gearStamped && stamp == gearStamp) return;

            gearStamp = stamp;
            gearStamped = true;
            scroll.verticalNormalizedPosition = 1f;
        }

        /// <summary>装备列表的顺序敏感指纹，用于区分「内容变了」与「只是又刷新了一次」。</summary>
        private static int GearStamp(IReadOnlyList<ItemEntry> gear)
        {
            if (gear == null || gear.Count == 0) return 0;

            unchecked
            {
                int hash = 17;
                for (int i = 0; i < gear.Count; i++)
                {
                    var entry = gear[i];
                    hash = hash * 31 + (entry.Id?.GetHashCode() ?? 0);
                    hash = hash * 31 + entry.Quantity;
                }
                return hash == 0 ? 1 : hash;
            }
        }
    }
}
