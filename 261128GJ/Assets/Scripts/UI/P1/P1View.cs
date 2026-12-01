using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// P1 页面根：把页头、关卡状态行、战斗场景与背包/仓库网格组合起来。
    /// 纯表现层——只读快照，不计算规则、不写存档、不发网络请求。
    /// </summary>
    public sealed class P1View : MonoBehaviour
    {
        public const int TabBag = 0;
        public const int TabWarehouse = 1;

        private static readonly List<ItemEntry> EmptyItems = new();

        /// <summary>页签文案（规格要求带「远征」前缀）。UI 字符串只允许出现在 UI 层。</summary>
        public const string BagTabText = "远征背包";
        public const string WarehouseTabText = "远征仓库";

        /// <summary>P1 的单帧展示快照。所有字段都由调用方从 Gameplay 读出后填入。</summary>
        [Serializable]
        public struct P1Snapshot
        {
            public DateTime Clock;
            public int Gold;
            public int Crystal;
            public int Earnings;

            public int Chapter;
            public int Floor;
            public int Room;
            public int Rooms;

            public int HeroHp;
            public int HeroMaxHp;

            /// <summary>运行期传入的敌人编队；不参与 Unity 序列化。</summary>
            [NonSerialized] public List<MobSpec> Mobs;
            public int TargetMob;

            /// <summary>运行期传入的背包/仓库条目；不参与 Unity 序列化。</summary>
            [NonSerialized] public List<ItemEntry> BagItems;
            [NonSerialized] public List<ItemEntry> WarehouseItems;

            public string Status;
            public string DecisionReason;
            public bool ShowNextFloor;
            public bool ShowExtract;
            public bool Running;
        }

        [SerializeField] private TopInfoBar header;
        [SerializeField] private StageStatusBar stageBar;
        [SerializeField] private BattleSceneView battle;
        [SerializeField] private StorageGridView bagGrid;
        [SerializeField] private StorageGridView warehouseGrid;
        [SerializeField] private Button bagTabButton;
        [SerializeField] private Button warehouseTabButton;
        [SerializeField] private Text bagTabLabel;
        [SerializeField] private Text warehouseTabLabel;
        [SerializeField] private Text bagTabActiveLabel;
        [SerializeField] private Text warehouseTabActiveLabel;
        [SerializeField] private GameObject bagTabActiveSkin;
        [SerializeField] private GameObject warehouseTabActiveSkin;
        [SerializeField] private Text lootSummary;
        [SerializeField] private RectTransform inventoryPanel;
        [SerializeField] private CanvasGroup pageGroup;
        [SerializeField] private MonoBehaviour tweenProvider;

        private IUiTween tween;
        private bool tweenResolved;
        private int activeTab = TabBag;
        private bool visible = true;

        private IUiTween Tween =>
            P1Tween.Resolve(tweenProvider, this, nameof(P1View), ref tween, ref tweenResolved);

        private void OnEnable()
        {
            ApplyTabLabels();
            if (pageGroup) pageGroup.alpha = visible ? 1f : 0f;
            SetTabs(activeTab);
        }

        /// <summary>
        /// 每个页签有两种外观：常态 Label 与激活态 ActiveLabel（激活皮肤下的那份）。
        /// 四份文案必须同时写入，否则未激活的那份会留着预制体里的短文案。
        /// </summary>
        private void ApplyTabLabels()
        {
            if (bagTabLabel) { bagTabLabel.enabled = true; bagTabLabel.text = BagTabText; }
            if (bagTabActiveLabel) { bagTabActiveLabel.enabled = true; bagTabActiveLabel.text = BagTabText; }
            if (warehouseTabLabel) { warehouseTabLabel.enabled = true; warehouseTabLabel.text = WarehouseTabText; }
            if (warehouseTabActiveLabel) { warehouseTabActiveLabel.enabled = true; warehouseTabActiveLabel.text = WarehouseTabText; }
        }

        public void SetVisible(bool show)
        {
            visible = show;
            if (pageGroup)
            {
                pageGroup.blocksRaycasts = show;
                pageGroup.interactable = show;
                if (show) Tween?.FadeIn(pageGroup, .2f);
                else Tween?.FadeOut(pageGroup, .16f);
            }
            else if (gameObject.activeSelf != show)
            {
                gameObject.SetActive(show);
            }
        }

        public void SetRunning(bool running)
        {
            if (header) header.SetRunMode(running);
            if (battle) battle.Show(running);
        }

        public void SetTabs(int tab)
        {
            activeTab = tab == TabWarehouse ? TabWarehouse : TabBag;
            bool bag = activeTab == TabBag;

            if (bagTabActiveSkin) bagTabActiveSkin.SetActive(bag);
            if (warehouseTabActiveSkin) warehouseTabActiveSkin.SetActive(!bag);

            if (bagGrid) bagGrid.gameObject.SetActive(bag);
            if (warehouseGrid) warehouseGrid.gameObject.SetActive(!bag);

            // 网格刚被激活时 rect 可能还没布局（宽度为 0），补一次排版，
            // 保证空列表也铺满 42 格可见的空位。
            if (bag) bagGrid?.Refresh();
            else warehouseGrid?.Refresh();
        }

        public void RefreshFromState(P1Snapshot snapshot)
        {
            if (header)
            {
                header.SetClock(snapshot.Clock);
                header.SetResources(snapshot.Gold, snapshot.Crystal);
                header.SetEarnings(snapshot.Earnings, snapshot.Running);
            }

            // 唯一的房号换算点：P1Snapshot.Room 来自 SnapshotMapper 的 `run.room`，是 0 基索引；
            // 全页只有这一处 +1，之后所有消费方都用 1 基房号，避免任何地方二次自增。
            int roomNumber = snapshot.Room + 1;
            int roomCount = Mathf.Max(1, snapshot.Rooms);

            if (stageBar)
            {
                stageBar.SetStage(snapshot.Chapter, snapshot.Floor, roomNumber, roomCount);
                stageBar.SetStatus(snapshot.Status);
                stageBar.SetDecision(snapshot.DecisionReason, snapshot.ShowNextFloor, snapshot.ShowExtract);
            }

            if (battle)
            {
                battle.SetFloorTheme(snapshot.Chapter, snapshot.Floor);
                battle.ShowMobs(snapshot.Mobs, snapshot.TargetMob);
                // 与 SetStatus 用同一个 roomNumber，文字与 chip 不可能再分歧。
                battle.BuildRooms(roomCount, roomNumber, roomNumber - 1);
                battle.SetHeroHp(snapshot.HeroHp, snapshot.HeroMaxHp);
                battle.ShowPlayerHud(snapshot.Running, snapshot.HeroHp, snapshot.HeroMaxHp);
            }

            if (bagGrid) bagGrid.SetItems(snapshot.BagItems ?? EmptyItems, StorageGridMode.Bag);
            if (warehouseGrid) warehouseGrid.SetItems(snapshot.WarehouseItems ?? EmptyItems, StorageGridMode.Ware);
            if (lootSummary)
            {
                lootSummary.enabled = true;
                lootSummary.text = Summary(snapshot);
            }

            SetTabs(activeTab);
        }

        private string Summary(P1Snapshot snapshot)
        {
            var list = activeTab == TabBag ? snapshot.BagItems : snapshot.WarehouseItems;
            int kinds = list?.Count ?? 0;
            int total = 0;
            if (list != null)
                for (int i = 0; i < list.Count; i++) total += list[i].Quantity;
            return total > kinds && kinds > 0 ? $"{kinds} 类 · {total} 件" : $"{kinds} 件";
        }
    }
}
