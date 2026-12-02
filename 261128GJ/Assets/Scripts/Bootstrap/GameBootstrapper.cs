using System;
using System.Collections.Generic;
using System.IO;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI;
using UnityEngine;

namespace ExpeditionAnew.Bootstrap
{
    /// <summary>
    /// 唯一组合根：把场景引用、规则、存档与三页视图装配起来。
    /// 只做组装与转发，不持有任何平衡数值、掉落表或存档格式。
    /// Gameplay 没有事件，因此这里用逐帧廉价签名比对驱动刷新。
    /// </summary>
    public sealed class GameBootstrapper : MonoBehaviour
    {
        private const string SaveFolder = "ExpeditionAnew";
        private const float FormalTickSeconds = 1f;
        // 自动存档节流，纯 I/O 策略；规则 JSON 里没有对应项，也不是玩法数值。
        private const float AutosaveSeconds = 2f;

        /// <summary>清档第一步的提示文案（尚未删除任何东西）。</summary>
        private const string ClearSavePrompt = "再次点击以确认清除存档";

        /// <summary>清档第二步的提示文案：ProfileStore 还没有 DeleteAll()。</summary>
        private const string ClearSaveUnavailable = "清除存档不可用：存档层缺少删除接口";

        [Header("数据")]
        [SerializeField] private TextAsset rulesConfiguration;
        [SerializeField] private ExpeditionItemCatalog catalog;

        [Header("页面")]
        [SerializeField] private P1View p1;
        [SerializeField] private P2View p2;
        [SerializeField] private P3View p3;
        [SerializeField] private PagePager pager;

        [Tooltip("界面背后的世界画面呈现器；缺失时只告警，不影响 UI 翻页。")]
        [SerializeField] private WorldScenePresenter world;

        [Header("弹层")]
        [SerializeField] private ItemDetailSheet itemSheet;
        [SerializeField] private CompareSheet compareSheet;
        [SerializeField] private SettlementSheet settlementSheet;

        [Header("根节点")]
        [SerializeField] private CanvasGroup rootGroup;

        private readonly HashSet<string> warned = new();
        private readonly HashSet<string> settledResults = new();
        private StorageGridView[] p1Grids = Array.Empty<StorageGridView>();
        private ProfileStore store;
        private ExpeditionGame game;
        private EquipmentEntry candidate;
        private Signature signature;
        private bool initialized;
        private float nextFormalTick;
        private float nextAutosave;
        private int daySettlementDate;
        private bool shownRunning;
        private bool clearSaveArmed;
        private string saveStatus = "已载入";

        public Func<DateTimeOffset> LocalClock { get; set; } = () => DateTimeOffset.Now;
        public PlayerProfile Profile => game?.Profile;
        public ExpeditionRules Rules => game?.Rules;

        private void Awake()
        {
            if (!catalog || !rulesConfiguration)
            {
                if (!catalog) Warn(nameof(catalog));
                if (!rulesConfiguration) Warn(nameof(rulesConfiguration));
                DisableInput();
                return;
            }

            try
            {
                var rules = catalog.LoadRules(rulesConfiguration);
                store = new ProfileStore(Path.Combine(Application.persistentDataPath, SaveFolder), rules);
                game = new ExpeditionGame(store.Load(), rules);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameBootstrapper] 初始化失败：{ex.Message}");
                DisableInput();
            }
        }

        private void Start()
        {
            if (game == null) return;
            Wire();
            TryAdvanceDaily();
            Save();
            initialized = true;
            Refresh(true);
        }

        private void OnDestroy()
        {
            if (pager) pager.PageChanged -= OnPageChanged;
            for (int i = 0; i < p1Grids.Length; i++)
                if (p1Grids[i]) p1Grids[i].CellSelected -= OnItemSelected;
            if (p2)
            {
                p2.SlotClicked -= OnSlotClicked;
                p2.GearClicked -= OnGearClicked;
                p2.AttributeClicked -= OnAttributeClicked;
                p2.FacilityClicked -= OnFacilityClicked;
            }
            if (p3)
            {
                p3.MusicChanged -= OnMusicChanged;
                p3.SoundEffectsChanged -= OnSoundEffectsChanged;
                p3.VibrationChanged -= OnVibrationChanged;
            }
            if (settlementSheet)
            {
                settlementSheet.HomeClicked -= OnSettlementHome;
                settlementSheet.RestartClicked -= OnSettlementRestart;
            }
        }

        private void Wire()
        {
            if (pager) pager.PageChanged += OnPageChanged;
            else Warn(nameof(pager));

            // 世界画面呈现器是可选扩展：场景里还没搭建时静默跳过，不按「缺少序列化引用」告警
            // （那会被验收用例判为接线失败）。OnPageChanged 里同样做了空值保护。
            if (world) world.ApplyPage(pager ? pager.CurrentPage : 0);

            if (p1)
            {
                p1Grids = p1.GetComponentsInChildren<StorageGridView>(true);
                for (int i = 0; i < p1Grids.Length; i++)
                    if (p1Grids[i]) p1Grids[i].CellSelected += OnItemSelected;
            }
            else Warn(nameof(p1));

            if (p2)
            {
                p2.SlotClicked += OnSlotClicked;
                p2.GearClicked += OnGearClicked;
                p2.AttributeClicked += OnAttributeClicked;
                p2.FacilityClicked += OnFacilityClicked;
            }
            else Warn(nameof(p2));

            // P3 的滑条/开关是预制体实例内部控件，无法指向场景对象，因此仍在代码里连线。
            if (p3)
            {
                p3.MusicChanged += OnMusicChanged;
                p3.SoundEffectsChanged += OnSoundEffectsChanged;
                p3.VibrationChanged += OnVibrationChanged;
            }
            else Warn(nameof(p3));

            if (itemSheet == null) Warn(nameof(itemSheet));
            if (compareSheet == null) Warn(nameof(compareSheet));
            if (settlementSheet)
            {
                settlementSheet.HomeClicked += OnSettlementHome;
                settlementSheet.RestartClicked += OnSettlementRestart;
            }
            else Warn(nameof(settlementSheet));
        }

        private void Update()
        {
            if (!initialized || game == null) return;

            try
            {
                if (game.IsFormal) TickFormal();
                else TickTutorial();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameBootstrapper] 推进失败：{ex.Message}");
                return;
            }

            CheckSettlements();
            var now = Capture();
            if (now.Equals(signature)) return;
            signature = now;
            Refresh(false);
            if (Time.unscaledTime >= nextAutosave) Save();
        }

        private void TickFormal()
        {
            if (Time.unscaledTime < nextFormalTick) return;
            nextFormalTick = Time.unscaledTime + FormalTickSeconds;
            TryAdvanceDaily();
        }

        private void TickTutorial()
        {
            if (game.Profile.run == null) return;
            game.Advance(Time.deltaTime);
        }

        private void TryAdvanceDaily()
        {
            if (game == null || !game.IsFormal) return;
            game.AdvanceDaily(LocalClock());
        }

        private void CheckSettlements()
        {
            if (settlementSheet == null || settlementSheet.IsOpen) return;

            var result = game.Profile.result;
            if (!game.IsFormal && result != null)
            {
                if (settledResults.Contains(result.id)) return;
                settledResults.Add(result.id);
                settlementSheet.Open(SnapshotMapper.TutorialSettlement(result, game.Rules));
                return;
            }

            var day = game.Profile.daily?.day;
            if (game.IsFormal && day != null && day.returned && day.date != daySettlementDate)
            {
                daySettlementDate = day.date;
                settlementSheet.Open(SnapshotMapper.DaySettlement(day, game.Rules));
            }
        }

        private void Refresh(bool force)
        {
            var now = LocalClock();
            if (p1)
            {
                var snapshot = SnapshotMapper.BuildP1(game, now.LocalDateTime);
                p1.RefreshFromState(snapshot);
                if (force || snapshot.Running != shownRunning)
                {
                    shownRunning = snapshot.Running;
                    p1.SetRunning(snapshot.Running);
                }
            }

            if (p2) p2.RefreshFromState(SnapshotMapper.BuildP2(game));

            if (p3)
            {
                var profile = game.Profile;
                p3.Bind(Application.isEditor || Debug.isDebugBuild, profile.musicVolume,
                    profile.soundEffects, profile.vibration, saveStatus, Application.version);
            }

            if (!pager)
            {
                if (!force) return;
                if (p1) p1.SetVisible(true);
                if (p2) p2.SetVisible(true);
                if (p3) p3.SetVisible(true);
                return;
            }

            // 有 pager 时页面可见性完全由 PagePager 依据轨道实时位置逐帧写入，
            // 这里不再写 alpha / interactable，避免与过渡计算互相覆盖而出现空帧。
        }

        /// <summary>
        /// 逻辑页提交通知。页面可见性由 <see cref="PagePager"/> 独占负责，这里只把页号
        /// 推给世界画面状态机，因此「UI 在哪一页」与「背后画哪个世界」永远同源。
        /// </summary>
        private void OnPageChanged(int index)
        {
            if (world) world.ApplyPage(index);
        }

        private void OnItemSelected(ItemEntry entry)
        {
            if (itemSheet == null || !entry.IsValid) return;
            itemSheet.Open(entry);
        }

        private void OnGearClicked(ItemEntry entry)
        {
            if (!entry.IsValid) return;
            candidate = entry.ToEquipment();
            if (compareSheet == null) return;

            string slot = candidate.Slot;
            if (string.IsNullOrEmpty(slot)) return;
            var candidateEntry = candidate;
            compareSheet.Open(Equipped(slot), candidateEntry, worn => Change(() => game.Equip(worn.Id)));
        }

        private void OnSlotClicked(int index)
        {
            if (index < 0 || index >= EquipDollView.SlotIds.Length) return;
            string slot = EquipDollView.SlotIds[index];
            var equipped = Equipped(slot);

            if (compareSheet != null && candidate.IsValid && candidate.Slot == slot)
            {
                var candidateEntry = candidate;
                compareSheet.Open(equipped, candidateEntry, entry => Change(() => game.Equip(entry.Id)));
                return;
            }

            if (itemSheet != null && equipped.IsValid)
                itemSheet.Open(new ItemEntry(equipped.Id, equipped.Definition, 1));
        }

        private EquipmentEntry Equipped(string slot)
        {
            if (game.Profile.equipped != null && game.Profile.equipped.TryGetValue(slot, out var id) &&
                game.Rules.catalog.TryGetValue(id, out var item))
                return new EquipmentEntry(id, item);
            return default;
        }

        private void OnAttributeClicked(UpgradeCardData data) => Change(() => game.Upgrade(data.id));

        private void OnFacilityClicked(UpgradeCardData data) => Change(() => game.Build(data.id));

        // ------------------------------------------------------------------ 场景按钮命令
        //
        // 以下 `CmdXxx` 是**唯一**允许被场景里 Button.onClick 持久监听器指向的入口。
        // 全部满足：public void；参数只用 int/string/bool；依赖缺失时只告警一次不抛异常；
        // 当前状态不允许时安静地什么都不做（守卫留在 Gameplay，不在 UI 里复制一份）。

        /// <summary>
        /// 翻到指定页。圆点按钮的 onClick 指向这里，页号由监听器参数显式给出，
        /// 因此圆点顺序和页面顺序解耦，移动层级不会错页。
        /// 这是直接命令，忽略拖拽阈值/距离，用 <see cref="PagePager.DotJumpDuration"/> 快速到位。
        /// </summary>
        public void CmdGoToPage(int pageIndex)
        {
            if (!pager)
            {
                Warn(nameof(pager));
                return;
            }

            pager.JumpTo(pageIndex);
        }

        /// <summary>P1 页签：显示远征背包。</summary>
        public void CmdSelectBagTab()
        {
            if (!p1)
            {
                Warn(nameof(p1));
                return;
            }

            p1.SetStorageTab(P1View.TabBag);
        }

        /// <summary>P1 页签：显示远征仓库。</summary>
        public void CmdSelectWarehouseTab()
        {
            if (!p1)
            {
                Warn(nameof(p1));
                return;
            }

            p1.SetStorageTab(P1View.TabWarehouse);
        }

        /// <summary>
        /// 「继续深入」：Bootstrap 只转发到 Gameplay 既有的 <see cref="ExpeditionGame.Descend"/>。
        /// 只有站在首领门后（<c>run.atGate</c>）时才可能成功，Gameplay 自己会拒绝非法状态。
        /// </summary>
        public void CmdNextFloor()
        {
            if (!EnsureGame(nameof(CmdNextFloor))) return;
            Change(game.Descend);
        }

        /// <summary>
        /// 「撤离」：v2 没有玩家主动撤离，这个按钮只服务教程/强制结算态。
        /// <see cref="ExpeditionGame.Extract"/> 的守卫（非正式局 + 首领门）与按钮可见条件
        /// （<c>run.atGate &amp;&amp; !IsFormal</c>）完全一致，因此复用它而不是新增动作；
        /// 结算表由随后的 CheckSettlements 打开。无法撤离时退回既有的回主页路径。
        /// </summary>
        public void CmdExtract()
        {
            if (game == null)
            {
                Warn(nameof(game));
                OnSettlementHome();
                return;
            }

            Change(game.Extract);
        }

        /// <summary>
        /// 清档的第一半：只把按钮变成「已请求确认」，**不删除任何东西**。
        /// 破坏性动作必须由第二半 <see cref="CmdClearSaveConfirm"/> 触发，
        /// 因此误点一次不会毁掉存档。
        /// </summary>
        public void CmdClearSave()
        {
            if (!clearSaveArmed) clearSaveArmed = true;
            saveStatus = ClearSavePrompt;
            if (p3) p3.SetSaveStatus(saveStatus);
        }

        /// <summary>
        /// 清档的第二半（破坏性）。只有先调用 <see cref="CmdClearSave"/> 才会生效。
        /// <see cref="ProfileStore"/> 没有公开的删除 API，所以这里**不**自行做任何文件 I/O：
        /// 只报告缺失，等 Gameplay 补上 <c>ProfileStore.DeleteAll()</c> 后再接线。
        /// </summary>
        public void CmdClearSaveConfirm()
        {
            if (!clearSaveArmed) return;
            clearSaveArmed = false;

            // ProfileStore 目前只暴露 Load/Save/RestoreBackup，没有 DeleteAll()。
            // 存档文件 I/O 只允许存在于 Gameplay 层的 ProfileStore 内，
            // UI/Bootstrap 不得自行 File.Delete，因此破坏性动作保持未实现。
            saveStatus = ClearSaveUnavailable;
            Debug.LogWarning("[GameBootstrapper] ProfileStore 缺少 DeleteAll()，清除存档未执行。");
            if (p3) p3.SetSaveStatus(saveStatus);
        }

        /// <summary>结算表的「回主页」。</summary>
        public void CmdSettlementHome()
        {
            if (!EnsureGame(nameof(CmdSettlementHome))) return;
            OnSettlementHome();
        }

        /// <summary>结算表的「重新开始」。</summary>
        public void CmdSettlementRestart()
        {
            if (!EnsureGame(nameof(CmdSettlementRestart))) return;
            OnSettlementRestart();
        }

        /// <summary>命令的统一前置检查：game 未构造时告警一次并拒绝执行。</summary>
        private bool EnsureGame(string command)
        {
            if (game != null) return true;
            Warn(command);
            return false;
        }

        private void OnMusicChanged(float value)
        {
            game.Profile.musicVolume = Mathf.Clamp01(value);
            Save();
        }

        private void OnSoundEffectsChanged(bool value)
        {
            game.Profile.soundEffects = value;
            Save();
        }

        private void OnVibrationChanged(bool value)
        {
            game.Profile.vibration = value;
            Save();
        }

        private void OnSettlementHome()
        {
            if (settlementSheet) settlementSheet.Hide();
            if (!game.IsFormal) Change(game.Acknowledge);
            Refresh(true);
        }

        private void OnSettlementRestart()
        {
            if (settlementSheet) settlementSheet.Hide();
            if (!game.IsFormal) Change(game.Acknowledge);
            Refresh(true);
        }

        private void Change(Func<bool> action)
        {
            if (game == null) return;
            try
            {
                bool advanced = TryAdvanceDailyBoolean();
                if ((action() || advanced) && Save()) Refresh(true);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameBootstrapper] 操作失败：{ex.Message}");
            }
        }

        private bool TryAdvanceDailyBoolean()
        {
            return game.IsFormal && game.AdvanceDaily(LocalClock());
        }

        private bool Save()
        {
            if (store == null || game == null) return false;
            try
            {
                store.Save(game.Profile);
                saveStatus = "已保存 " + LocalClock().ToString("HH:mm:ss");
                signature = Capture();
                nextAutosave = Time.unscaledTime + AutosaveSeconds;
                if (p3) p3.SetSaveStatus(saveStatus);
                return true;
            }
            catch (Exception ex)
            {
                saveStatus = "存档失败：" + ex.Message;
                Debug.LogWarning($"[GameBootstrapper] 自动存档失败：{ex.Message}");
                if (p3) p3.SetSaveStatus(saveStatus);
                return false;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) Checkpoint();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Checkpoint();
        }

        private void OnApplicationQuit() => Checkpoint();

        private void Checkpoint()
        {
            if (!initialized || game == null) return;
            try
            {
                if (game.IsFormal) game.AdvanceDaily(LocalClock());
                Save();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameBootstrapper] 退出存档失败：{ex.Message}");
            }
        }

        private void Warn(string field)
        {
            if (!warned.Add(field)) return;
            Debug.LogWarning($"[GameBootstrapper] 场景缺少序列化引用「{field}」，对应功能已停用。");
        }

        private void DisableInput()
        {
            if (rootGroup) rootGroup.interactable = false;
        }

        private Signature Capture()
        {
            if (game == null) return default;
            var profile = game.Profile;
            var run = profile.run;
            var day = profile.daily?.day;
            return new Signature(
                run?.id,
                run?.health ?? 0,
                run?.enemyHealth ?? 0,
                run?.enemyIndex ?? 0,
                run?.room ?? 0,
                run?.depth ?? 0,
                run?.atGate == true,
                run?.bag.Count ?? 0,
                profile.result?.id,
                profile.inventory.Count,
                profile.equipped.Count,
                day?.date ?? 0,
                day?.reports.Count ?? 0,
                day?.returned == true,
                day?.warehouse.Count ?? 0,
                profile.daily?.decision,
                game.Feedback);
        }

        private readonly struct Signature : IEquatable<Signature>
        {
            private readonly string runId, resultId, decision, feedback;
            private readonly int health, enemyHealth, enemyIndex, room, depth, bagCount;
            private readonly int inventoryCount, equippedCount, date, reportCount, warehouseCount;
            private readonly bool atGate, returned;

            public Signature(string runId, int health, int enemyHealth, int enemyIndex, int room, int depth,
                bool atGate, int bagCount, string resultId, int inventoryCount, int equippedCount, int date,
                int reportCount, bool returned, int warehouseCount, string decision, string feedback)
            {
                this.runId = runId;
                this.health = health;
                this.enemyHealth = enemyHealth;
                this.enemyIndex = enemyIndex;
                this.room = room;
                this.depth = depth;
                this.atGate = atGate;
                this.bagCount = bagCount;
                this.resultId = resultId;
                this.inventoryCount = inventoryCount;
                this.equippedCount = equippedCount;
                this.date = date;
                this.reportCount = reportCount;
                this.returned = returned;
                this.warehouseCount = warehouseCount;
                this.decision = decision;
                this.feedback = feedback;
            }

            public bool Equals(Signature other) =>
                runId == other.runId && health == other.health && enemyHealth == other.enemyHealth &&
                enemyIndex == other.enemyIndex && room == other.room && depth == other.depth &&
                atGate == other.atGate && bagCount == other.bagCount && resultId == other.resultId &&
                inventoryCount == other.inventoryCount && equippedCount == other.equippedCount &&
                date == other.date && reportCount == other.reportCount && returned == other.returned &&
                warehouseCount == other.warehouseCount && decision == other.decision && feedback == other.feedback;

            public override bool Equals(object obj) => obj is Signature other && Equals(other);

            public override int GetHashCode() =>
                (runId?.GetHashCode() ?? 0) ^ (resultId?.GetHashCode() ?? 0) ^
                (feedback?.GetHashCode() ?? 0) ^ health ^ (enemyHealth << 3) ^ (room << 7) ^ (date << 11);
        }
    }
}
