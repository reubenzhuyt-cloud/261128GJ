using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ExpeditionAnew.UI
{
    /// <summary>
    /// P1 页面根：把页头、关卡状态行与背包/仓库网格组合起来。
    /// 纯表现层——只读快照，不计算规则、不写存档、不发网络请求。
    ///
    /// 战斗区已从场景移除（由场景精灵另作表现），因此本类不再持有任何战斗视图引用，
    /// 也不再有「战斗视图为空时假装渲染」的空转分支。
    ///
    /// 页签按钮与 StageStatusBar 的两个决策按钮一律由场景里的 onClick 持久监听器驱动
    /// （目标为 <c>GameBootstrapper.CmdSelectBagTab</c> 等），本类只负责展示与刷新，
    /// 绝不再向这些按钮注册 C# 订阅，避免同一个点击被触发两次。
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

            public int EnemyHp;
            public int EnemyMaxHp;
            public int EnemyIndex;
            public int EnemyCount;
            public string RoomName;
            public float AttackInterval;

            /// <summary>站在首领门后（本层 5 个房间已清）；世界层据此隐藏怪物槽位。</summary>
            public bool AtGate;

            /// <summary>累计远征次数（1 基，用于「远征编号: loop N」）。</summary>
            public int ExpeditionCount;

            /// <summary>运行期传入的背包/仓库条目；不参与 Unity 序列化。</summary>
            [NonSerialized] public List<ItemEntry> BagItems;
            [NonSerialized] public List<ItemEntry> WarehouseItems;

            public string DecisionReason;
            public bool ShowNextFloor;
            public bool ShowExtract;
            public bool Running;

            /// <summary>当前继续深入概率（0..1）；概率变化必须触发刷新，见 Bootstrap 的 Signature。</summary>
            public float ContinueProbability;

            /// <summary>
            /// 概率是否有效：假时 <see cref="ContinueProbability"/> 的 0 只是缺省值，
            /// 表现层必须显示占位而不是「0%」。
            /// </summary>
            public bool HasForecast;

            /// <summary>当前使用的撤离预设下标（0 基）。</summary>
            public int PresetIndex;
        }

        [SerializeField] private TopInfoBar header;
        [SerializeField] private StageStatusBar stageBar;
        [SerializeField] private StorageGridView bagGrid;
        [SerializeField] private StorageGridView warehouseGrid;
        [SerializeField] private Text bagTabLabel;
        [SerializeField] private Text warehouseTabLabel;
        [SerializeField] private Text bagTabActiveLabel;
        [SerializeField] private Text warehouseTabActiveLabel;
        [SerializeField] private GameObject bagTabActiveSkin;
        [SerializeField] private GameObject warehouseTabActiveSkin;
        [SerializeField] private Text lootSummary;
        [SerializeField] private CanvasGroup pageGroup;
        [SerializeField] private MonoBehaviour tweenProvider;

        private IUiTween tween;
        private bool tweenResolved;
        private int activeTab = TabBag;
        private bool visible = true;
        private P1Snapshot lastSnapshot;
        private bool hasSnapshot;

        private IUiTween Tween =>
            P1Tween.Resolve(tweenProvider, this, nameof(P1View), ref tween, ref tweenResolved);

        /// <summary>当前页签（<see cref="TabBag"/> / <see cref="TabWarehouse"/>）。</summary>
        public int ActiveTab => activeTab;

        /// <summary>场景里的阶段状态条；Bootstrap 用它把两个决策按钮接到命令面。</summary>
        public StageStatusBar StageBar => stageBar;

        /// <summary>顶栏王国币药丸（场景对象）。Bootstrap 用它挂点击 → 物品检视。</summary>
        public ResourcePillView GoldPill => header ? header.GoldPill : null;

        /// <summary>「远征背包」页签按钮（场景对象），由 Bootstrap 接到 <c>CmdSelectBagTab</c>。</summary>
        public Button BagTabButton =>
            bagTabLabel ? bagTabLabel.GetComponentInParent<Button>(true) : null;

        /// <summary>「远征仓库」页签按钮（场景对象），由 Bootstrap 接到 <c>CmdSelectWarehouseTab</c>。</summary>
        public Button WarehouseTabButton =>
            warehouseTabLabel ? warehouseTabLabel.GetComponentInParent<Button>(true) : null;

        private void OnEnable()
        {
            ApplyTabLabels();
            if (pageGroup) pageGroup.alpha = visible ? 1f : 0f;
            SetTabs(activeTab);
        }

        /// <summary>外部也可直接切页签；越界值落到背包。</summary>
        public void SetStorageTab(int tab)
        {
            SetTabs(tab);
            RefreshLootSummary();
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
            // 保证空列表也铺满可见的空位。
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
                // 理由文本节点已从场景移除，这里只驱动决策行与两个按钮的显隐。
                bool showDecision = !string.IsNullOrWhiteSpace(snapshot.DecisionReason) ||
                                    snapshot.ShowNextFloor || snapshot.ShowExtract;
                stageBar.SetDecision(showDecision, snapshot.ShowNextFloor, snapshot.ShowExtract);
                stageBar.ApplyProgress(snapshot);
            }

            if (bagGrid) bagGrid.SetItems(snapshot.BagItems ?? EmptyItems, StorageGridMode.Bag);
            if (warehouseGrid) warehouseGrid.SetItems(snapshot.WarehouseItems ?? EmptyItems, StorageGridMode.Ware);
            lastSnapshot = snapshot;
            hasSnapshot = true;
            if (lootSummary)
            {
                lootSummary.enabled = true;
                lootSummary.text = Summary(snapshot);
            }

            SetTabs(activeTab);
        }

        /// <summary>页签切换后重算摘要；还没有快照时保持原有文案。</summary>
        private void RefreshLootSummary()
        {
            if (!lootSummary || !hasSnapshot) return;
            lootSummary.enabled = true;
            lootSummary.text = Summary(lastSnapshot);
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
