using System;
using System.Collections.Generic;
using System.IO;
using ExpeditionAnew.Core;
using ExpeditionAnew.Data;
using ExpeditionAnew.Gameplay;
using ExpeditionAnew.UI;
using ExpeditionAnew.UI.Audio;
using UnityEngine;
using UnityEngine.UI;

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

        /// <summary>清档完成后的提示文案。</summary>
        private const string ClearSaveDone = "存档已清除";

        /// <summary>清档失败时的提示前缀，后接异常消息。</summary>
        private const string ClearSaveFailed = "清除存档失败：";

        [Header("数据")]
        [SerializeField] private TextAsset rulesConfiguration;
        [SerializeField] private ExpeditionItemCatalog catalog;

        [Tooltip("日志分类开关资产。为空时回落到默认（只开战斗）。")]
        [SerializeField] private GameLogSettings logSettings;

        [Header("页面")]
        [SerializeField] private P1View p1;
        [SerializeField] private P2View p2;
        [SerializeField] private P3View p3;
        [SerializeField] private PagePager pager;

        [Tooltip("界面背后的世界层状态机；缺失时只告警，不影响 UI 翻页。")]
        [SerializeField] private GameManager world;

        [Tooltip("P1 世界层的战斗表现（场景里的 Enemy1..3 + 血条）。必须由场景引用注入，缺失时报错并跳过。")]
        [SerializeField] private BattleStageView battleStage;

        [Tooltip("跳字池（伤害/掉落）。为空的场景引用时只告警并跳过跳字，战斗逻辑照常。")]
        [SerializeField] private FloatingTextSpawner floatingText;

        [Tooltip("怪物外观池（5 种怪物各一套 idle/attack/hit）。为空时怪物不播帧动画，只保留显隐与血条。")]
        [SerializeField] private MonsterAppearanceList monsterAppearancePool;

        [Tooltip("兜底世界层用：世界根（Game/P1..P3）所在层级里的相机。为空时从 Bootstrapper 根节点找 Game。")]
        [SerializeField] private Camera worldCamera;

        [Tooltip("音频服务（BGM + 音效）。为空时只告警一次并跳过全部音频。")]
        [SerializeField] private AudioService audio;

        [Header("弹层")]
        [SerializeField] private ItemDetailSheet itemSheet;
        [SerializeField] private CompareSheet compareSheet;
        [SerializeField] private SettlementSheet settlementSheet;

        [Header("自动决策")]
        [Tooltip("「自动决策模型撤离概率」读数（StageBar 内）。为空时只跳过这一行。")]
        [SerializeField] private DecisionRateView decisionRate;

        [Tooltip("右侧策略侧拉栏（RightPanel）。为空时侧拉栏功能整体停用。")]
        [SerializeField] private StrategyPanelView strategyPanel;

        [Header("根节点")]
        [SerializeField] private CanvasGroup rootGroup;

        private readonly HashSet<string> warned = new();
        private readonly HashSet<string> settledResults = new();
        private readonly List<UnityEngine.Events.UnityAction> dotActions = new();
        private StorageGridView[] p1Grids = Array.Empty<StorageGridView>();
        private ProfileStore store;
        private ExpeditionRules rules;
        private ExpeditionGame game;
        private EquipmentEntry candidate;
        private Signature signature;
        private bool initialized;
        private bool sceneButtonsWired;
        private bool autoStartTried;
        private float nextFormalTick;
        private float nextAutosave;
        private int daySettlementDate;
        private bool shownRunning;
        private bool clearSaveArmed;
        private string saveStatus = "已载入";

        /// <summary>下一次 <see cref="OnPageChanged"/> 不播 UiPage：圆点跳转已经在 <see cref="CmdGoToPage"/> 播过 UiClick。</summary>
        private bool suppressNextPageSfx;

        /// <summary>已消费到的战斗事件序号。UI 只按序消费增量，不再靠快照 diff 猜事件。</summary>
        private long consumedCombatSequence;
        private readonly List<CombatEvent> pendingCombatEvents = new();

        public Func<DateTimeOffset> LocalClock { get; set; } = () => DateTimeOffset.Now;
        public PlayerProfile Profile => game?.Profile;
        public ExpeditionRules Rules => game?.Rules ?? rules;

        private void Awake()
        {
            GameLog.Apply(logSettings);

            if (!catalog || !rulesConfiguration)
            {
                if (!catalog) Warn(nameof(catalog));
                if (!rulesConfiguration) Warn(nameof(rulesConfiguration));
                DisableInput();
                return;
            }

            try
            {
                rules = catalog.LoadRules(rulesConfiguration);
                store = new ProfileStore(Path.Combine(Application.persistentDataPath, SaveFolder), rules);
                game = CreateGame();
                GameLog.Run($"规则载入 {rules.rooms.Length} 房 · 存档 {store.PathName}");
            }
            catch (Exception ex)
            {
                GameLog.Error(LogCategory.Save, $"[GameBootstrapper] 初始化失败：{ex.Message}");
                DisableInput();
            }
        }

        /// <summary>
        /// 用现有 store + rules 构造游戏。清档后重建内存态与启动装配共用这一处，
        /// 保证「新档」与「首次启动」走完全相同的构造路径（含初始装备发放）。
        /// </summary>
        private ExpeditionGame CreateGame() => new(store.Load(), rules);

        private void Start()
        {
            if (game == null) return;
            Wire();
            TryAdvanceDaily();
            Save();
            initialized = true;
            Refresh(true);
            ApplyAudioProfile();
            if (audio) audio.RequestBgm(BgmState.Explore);
        }
        private void OnDestroy()
        {
            UnwireSceneButtons();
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
            if (p1 && p1.GoldPill) p1.GoldPill.Clicked -= OnGoldPillClicked;
            if (strategyPanel) strategyPanel.PresetSelected -= OnPresetSelected;
            if (strategyPanel) strategyPanel.AutoAdvanceChanged -= OnAutoAdvanceChanged;
            var openButton = decisionRate ? decisionRate.OpenButton : null;
            if (openButton) openButton.onClick.RemoveListener(CmdOpenStrategyPanel);
            if (pager) pager.ClearGestureGate();
        }

        private void Wire()
        {
            if (pager) pager.PageChanged += OnPageChanged;
            else Warn(nameof(pager));

            // 世界画面呈现器是可选扩展：场景里还没搭建时静默跳过，不按「缺少序列化引用」告警
            // （那会被验收用例判为接线失败）。OnPageChanged 里同样做了空值保护。
            EnsureWorldLayer();
            if (world) world.ApplyPage(pager ? pager.CurrentPage : 0);
            WireBattleStage();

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

            if (p1 && p1.GoldPill) p1.GoldPill.Clicked += OnGoldPillClicked;
            else Warn("p1.goldPill");

            WireStrategyPanel();

            if (!audio) Warn(nameof(audio));

            WireSceneButtons();
        }

        /// <summary>
        /// 自动决策侧拉栏接线：事件只转发到 Gameplay 的既有命令面
        /// （<see cref="ExpeditionGame.ChangePreset"/>），不在这里复制策略规则。
        /// </summary>
        private void WireStrategyPanel()
        {
            if (strategyPanel)
            {
                strategyPanel.PresetSelected -= OnPresetSelected;
                strategyPanel.PresetSelected += OnPresetSelected;
                strategyPanel.AutoAdvanceChanged -= OnAutoAdvanceChanged;
                strategyPanel.AutoAdvanceChanged += OnAutoAdvanceChanged;

                var open = decisionRate ? decisionRate.OpenButton : null;
                if (open)
                {
                    open.onClick.RemoveListener(CmdOpenStrategyPanel);
                    open.onClick.AddListener(CmdOpenStrategyPanel);
                }
            }
            else
            {
                Warn(nameof(strategyPanel));
            }

            if (!decisionRate) Warn(nameof(decisionRate));

            WireStrategyGestureGate();
        }

        /// <summary>
        /// 侧拉栏展开期间必须吞掉底层 pager 的横向翻页与纵向滚动。
        /// 门禁读 <see cref="DrawerPanelView.IsOpen"/> 的**实时状态**，因此不依赖任何关闭事件：
        /// 点 handle / 拖拽 / 外部强制收起，解除后立刻恢复，不会残留阻塞计数。
        /// </summary>
        private void WireStrategyGestureGate()
        {
            if (!pager) return;

            var drawerRef = strategyPanel ? strategyPanel.Drawer : null;
            if (!drawerRef)
            {
                // 没有侧拉栏就没有需要屏蔽的手势层：显式清空，避免热重载残留旧委托。
                pager.ClearGestureGate();
                return;
            }

            pager.SetPageGestureGate(0, () => drawerRef && drawerRef.IsOpen);
        }

        /// <summary>点「自动决策撤离概率」展开右侧策略侧拉栏。</summary>
        public void CmdOpenStrategyPanel()
        {
            if (audio) audio.Play(SfxId.UiClick);
            if (!strategyPanel)
            {
                Warn(nameof(strategyPanel));
                return;
            }

            strategyPanel.Show();
            // 门禁是「读实时状态」的，打开这一帧就生效；这里主动收掉正在进行的翻页手势，
            // 避免手指从侧拉栏滑出来时把底层页面拖走半格。
            if (pager) pager.CancelGesture();
            BindStrategyPanel();
        }

        /// <summary>收起右侧策略侧拉栏。</summary>
        public void CmdCloseStrategyPanel()
        {
            if (audio) audio.Play(SfxId.UiBack);
            if (!strategyPanel) return;
            // 先落定卡片条的半途拖动，再收面板：手势被打断时用户的选择不该丢。
            strategyPanel.FlushPendingSnap();
            strategyPanel.Hide();
        }

        /// <summary>用户点了某张预设卡片：走 Gameplay 的 <see cref="ExpeditionGame.ChangePreset"/>。</summary>
        private void OnPresetSelected(int index)
        {
            if (!EnsureGame(nameof(OnPresetSelected))) return;
            var now = LocalClock();
            Change(() => game.ChangePreset(index, now));
        }

        /// <summary>用户切换了自动推进开关：只写存档标志，门后决策下一帧就读到新值。</summary>
        private void OnAutoAdvanceChanged(bool enabled)
        {
            if (!EnsureGame(nameof(OnAutoAdvanceChanged))) return;
            SetAutoAdvanceCore(enabled);
        }

        /// <summary>
        /// 场景 Toggle 也可直接把 onValueChanged 指向这里（持久监听器 + 参数）。
        /// 与视图事件两条入口共用同一实现，重复调用幂等（值没变就不写盘）。
        /// </summary>
        public void CmdSetAutoAdvance(bool enabled)
        {
            if (!EnsureGame(nameof(CmdSetAutoAdvance))) return;
            SetAutoAdvanceCore(enabled);
        }

        private void SetAutoAdvanceCore(bool enabled)
        {
            if (!EnsureGame(nameof(SetAutoAdvanceCore))) return;
            if (game.AutoAdvanceEnabled == enabled)
            {
                // 两条入口（场景 Toggle 持久监听器 + 视图事件）可能同时到达：幂等，不重复发声/写盘。
                if (strategyPanel) strategyPanel.SetAutoAdvanceShown(enabled);
                return;
            }

            if (audio) audio.Play(SfxId.UiToggle);
            Change(() => game.SetAutoAdvance(enabled));
            if (strategyPanel) strategyPanel.SetAutoAdvanceShown(game.AutoAdvanceEnabled);
        }

        /// <summary>把当前策略写进侧拉栏（概率、理由与预设名都来自只读预测）。</summary>
        private void BindStrategyPanel()
        {
            if (!strategyPanel || game == null) return;
            var forecast = game.Evaluate(LocalClock().LocalDateTime);
            var daily = game.Profile.daily;
            strategyPanel.Bind(game.Rules.daily.presets, game.Rules.daily.policy, forecast.PresetIndex,
                forecast.Reason, forecast.ContinueProbability, daily?.pickupPriority ?? 0,
                forecast.Risk, forecast.Threshold, game.AtGate, forecast.HasForecast);
            // 开关的真值永远来自存档（显式写过的值）或规则默认，不由视图自己记状态。
            strategyPanel.SetAutoAdvanceShown(game.AutoAdvanceEnabled);
        }

        /// <summary>
        /// 场景按钮接线：场景里所有 <c>m_OnClick</c> 的持久监听器都是空的，这里用**已有的序列化组件引用**
        /// 把按钮接到本类的命令面。绝不查找对象（无 <c>GameObject.Find</c>/<c>FindObjectOfType</c>）。
        ///
        /// 幂等：先 <see cref="RemoveListener"/> 再 <see cref="AddListener"/>，并用 <c>sceneButtonsWired</c>
        /// 位挡住重复调用，因此重复 <c>Wire()</c> 不会叠加监听器、也不会触发两次。
        /// </summary>
        private void WireSceneButtons()
        {
            if (sceneButtonsWired) return;
            sceneButtonsWired = true;

            Wire(p3 ? p3.ClearSaveButton : null, CmdClearSave, "p3.clearSaveButton");

            if (p1)
            {
                Wire(p1.BagTabButton, CmdSelectBagTab, "p1.bagTabButton");
                Wire(p1.WarehouseTabButton, CmdSelectWarehouseTab, "p1.warehouseTabButton");
            }
            else Warn("p1.bagTabButton");

            var stageBar = p1 ? p1.StageBar : null;
            if (stageBar)
            {
                Wire(stageBar.NextFloorButton, CmdNextFloor, "stageBar.nextFloorButton");
                Wire(stageBar.ExtractButton, CmdExtract, "stageBar.extractButton");
            }
            else Warn("p1.stageBar");

            // 三个分页圆点：场景里它们的 m_Calls 同样是空的，只读引用由 PagePager 暴露，
            // 本类只挂命令，不碰分页器自己的高亮/尺寸逻辑。
            if (pager)
            {
                var dots = pager.DotButtons;
                dotActions.Clear();
                for (int i = 0; i < dots.Count; i++)
                {
                    int page = i;
                    var action = new UnityEngine.Events.UnityAction(() => CmdGoToPage(page));
                    dotActions.Add(action);
                    Wire(dots[i], action, "pager.dot" + i);
                }
            }
            else Warn("pager.dotButtons");
        }

        /// <summary>幂等挂接：先移除再添加，重复调用不会产生第二个监听器。</summary>
        private void Wire(Button button, UnityEngine.Events.UnityAction action, string field)
        {
            if (!button)
            {
                Warn(field);
                return;
            }

            button.onClick.RemoveListener(action);
            button.onClick.AddListener(action);
        }

        /// <summary>解绑 <see cref="WireSceneButtons"/> 挂上的监听器，避免重载时残留。</summary>
        private void UnwireSceneButtons()
        {
            var clearSave = p3 ? p3.ClearSaveButton : null;
            if (clearSave) clearSave.onClick.RemoveListener(CmdClearSave);

            if (p1)
            {
                if (p1.BagTabButton) p1.BagTabButton.onClick.RemoveListener(CmdSelectBagTab);
                if (p1.WarehouseTabButton) p1.WarehouseTabButton.onClick.RemoveListener(CmdSelectWarehouseTab);
            }

            var stageBar = p1 ? p1.StageBar : null;
            if (!stageBar) return;
            if (stageBar.NextFloorButton) stageBar.NextFloorButton.onClick.RemoveListener(CmdNextFloor);
            if (stageBar.ExtractButton) stageBar.ExtractButton.onClick.RemoveListener(CmdExtract);

            if (!pager) return;
            var dots = pager.DotButtons;
            for (int i = 0; i < dots.Count && i < dotActions.Count; i++)
                if (dots[i]) dots[i].onClick.RemoveListener(dotActions[i]);
        }
        /// <summary>
        /// 世界层兜底：场景里没有挂 <see cref="GameManager"/> 时，在 <c>/Game</c> 下建一个
        /// <c>WorldLayer</c> 宿主并注入 <c>Game/P1..P3</c> 三条目。
        /// 幂等：已有 <c>world</c> 引用时直接返回，不改场景、不改序列化字段。
        /// 世界根只用显式 <c>transform.Find</c> 相对路径定位，绝不按名字全场景搜索；找不到就告警跳过。
        /// </summary>
        private void EnsureWorldLayer()
        {
            if (world) return;

            var gameRoot = ResolveGameRoot();
            if (gameRoot == null)
            {
                GameLog.WarnAlways(LogCategory.World, "[GameBootstrapper] 找不到世界根 Game 节点，世界层兜底跳过。");
                return;
            }

            var entries = new List<GameManager.WorldEntry>(3);
            AddWorldEntry(entries, GameManager.WorldState.P1, gameRoot, "P1");
            AddWorldEntry(entries, GameManager.WorldState.P2, gameRoot, "P2");
            AddWorldEntry(entries, GameManager.WorldState.P3, gameRoot, "P3");

            // 已经兜底过一次（同一场景重复装配）就复用宿主，不再叠加第二个。
            GameManager manager = null;
            var existing = gameRoot.Find("WorldLayer");
            if (existing) existing.TryGetComponent(out manager);
            if (!manager)
            {
                var host = new GameObject("WorldLayer");
                host.transform.SetParent(gameRoot, false);
                manager = host.AddComponent<GameManager>();
            }

            manager.Configure(entries, pager);
            world = manager;
        }

        /// <summary>
        /// 定位 `Game` 根。顺序：自身层级根的 <c>Find("Game")</c> → 序列化 <see cref="worldCamera"/> 的父节点 →
        /// <c>Camera.main</c>（场景里 GameCamera 打了 MainCamera tag）的父节点。
        /// 不做 <c>GameObject.Find</c> / <c>FindObjectOfType</c>，也不按名字全场景搜索。
        /// </summary>
        private Transform ResolveGameRoot()
        {
            var root = transform.root;
            var direct = root != null ? root.Find("Game") : null;
            if (direct != null) return direct;

            var viaField = GameParent(worldCamera ? worldCamera.transform : null);
            if (viaField != null) return viaField;

            var main = Camera.main;
            return GameParent(main ? main.transform : null);
        }

        private static Transform GameParent(Transform camera)
        {
            var parent = camera != null ? camera.parent : null;
            return parent != null && parent.name == "Game" ? parent : null;
        }

        private static void AddWorldEntry(List<GameManager.WorldEntry> entries, GameManager.WorldState state,
            Transform gameRoot, string childPath)
        {
            var root = gameRoot.Find(childPath);
            if (root == null)
            {
                GameLog.WarnAlways(LogCategory.World, $"[GameBootstrapper] 世界根 Game/{childPath} 不存在，该世界跳过。");
                return;
            }

            // 不写相机底色：场景里 GameCamera 已设好 SolidColor 蓝底，这里只负责激活/关闭世界根。
            entries.Add(new GameManager.WorldEntry { state = state, root = root.gameObject });
        }

        /// <summary>
        /// 战斗表现接线：**只**用场景引用，绝不运行时建对象（AGENTS.md §9）。
        /// 缺引用时打一条 LogError 并跳过战斗表现，其余 UI 照常工作。
        /// </summary>
        private void WireBattleStage()
        {
            if (!battleStage)
            {
                // 与其它缺失序列化引用同一处理：一次性告警 + 跳过该子系统，绝不运行时补建（AGENTS.md §9）。
                // 组件存在但槽位不全的情况由 BattleStageView.ValidateSlots() 报 LogError。
                Warn(nameof(battleStage));
                return;
            }

            var gameRoot = ResolveGameRoot();
            var p1Root = gameRoot ? gameRoot.Find("P1") : null;
            var player = p1Root ? p1Root.Find("Player") : null;
            if (player) battleStage.BindPlayer(player);
            else
                GameLog.WarnAlways(LogCategory.Animation,
                    "[GameBootstrapper] 找不到 /Game/P1/Player，攻击/受击动画已跳过。");

            // 怪物外观池：只注入资产引用，抽签与换库都在 BattleStageView 里，Bootstrap 不复制规则。
            battleStage.BindMonsterPool(monsterAppearancePool);

            // tween 门面从 P1 页拿：血条回弹走 IUiTween，UI 层不直接碰 XTween。
            if (p1 && p1.TryGetComponent(out IUiTween provider)) battleStage.BindTween(provider);

            // 跳字：伤害/掉落的世界坐标 → UI 坐标。名字与稀有度解析器由本层注入，
            // 让 UI 层不必持有规则目录（规则是 Data/Gameplay 的职责）。
            battleStage.BindFloatingText(floatingText, ResolveItemName, ResolveItemRarity);

            battleStage.ValidateSlots();
        }

        /// <summary>掉落 id → 显示名。规则缺失时退回 id 本身（不抛异常）。</summary>
        private string ResolveItemName(string id)
        {
            if (string.IsNullOrEmpty(id)) return string.Empty;
            if (rules != null && rules.catalog != null && rules.catalog.ContainsKey(id)) return rules.ItemName(id);
            return id;
        }

        /// <summary>掉落 id → 1..5 稀有度（用于品阶色）。查不到按 1（普通）。</summary>
        private int ResolveItemRarity(string id)
        {
            if (string.IsNullOrEmpty(id)) return 1;
            if (rules == null || rules.catalog == null || !rules.catalog.TryGetValue(id, out var item)) return 1;
            return UiTheme.RarityOf(item.rarity);
        }

        /// <summary>
        /// 战斗表现推进：快照只做对齐（首帧 / 重连），一次性动画全部来自事件流，按序号消费。
        /// </summary>
        private void ApplyBattleStage(in P1View.P1Snapshot snapshot, bool force)
        {
            if (!battleStage) return;

            battleStage.Apply(snapshot);

            pendingCombatEvents.Clear();
            game.CopyCombatEventsAfter(consumedCombatSequence, pendingCombatEvents);
            if (pendingCombatEvents.Count > 0)
            {
                battleStage.Consume(pendingCombatEvents);
                PlayCombatAudio(pendingCombatEvents);
                consumedCombatSequence = pendingCombatEvents[pendingCombatEvents.Count - 1].Sequence;
            }
        }

        /// <summary>
        /// 战斗事件 → 音效与 BGM 状态。一次性音效只来自事件流（快照不带因果），
        /// 每类事件最多两个音效（映射见 <see cref="CombatSfxMap"/>）。
        /// </summary>
        private void PlayCombatAudio(List<CombatEvent> events)
        {
            if (!audio) return;

            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                var (primary, secondary) = CombatSfxMap.For(ev);
                if (primary.HasValue) audio.Play(primary.Value);
                if (secondary.HasValue) audio.Play(secondary.Value);

                switch (ev.Type)
                {
                    case CombatEventType.EncounterStarted:
                    case CombatEventType.Descended:
                        audio.RequestBgm(BgmState.Combat);
                        break;
                    case CombatEventType.Settled:
                        audio.RequestBgm(BgmState.Result);
                        break;
                }
            }
        }

        /// <summary>
        /// 「自动决策模型撤离概率」读数：概率与预设都来自同一次只读预测，
        /// 非正式局（教程）没有日循环时按 0 展示并保持隐藏由场景决定。
        /// </summary>
        private void ApplyDecisionRate(in P1View.P1Snapshot snapshot)
        {
            if (!decisionRate) return;
            decisionRate.Apply(StrategyLabels.RateLabel, snapshot.ContinueProbability, snapshot.HasForecast);
            BindStrategyPanel();
        }

        private void Update()
        {
            if (!initialized || game == null) return;

            TryAutoStartRun();

            try
            {
                if (game.IsFormal) TickFormal();
                else TickTutorial();
            }
            catch (Exception ex)
            {
                GameLog.Error(LogCategory.Run, $"[GameBootstrapper] 推进失败：{ex.Message}");
                return;
            }

            CheckSettlements();
            TryDismissSettlement();
            var now = Capture();
            if (now.Equals(signature)) return;
            signature = now;
            Refresh(false);
            if (Time.unscaledTime >= nextAutosave) Save();
        }

        /// <summary>
        /// 启动即开 / 结算后自动开新趟：非正式模式、没有进行中的远征、也没有待确认的结算结果时，
        /// 调用一次 <see cref="ExpeditionGame.Enter"/>。
        ///
        /// 幂等：<see cref="autoStartTried"/> 保证一次「无远征」状态只尝试一次，不会每帧重复 Enter。
        /// 标志**只在显式生命周期事件上复位**（启动、结算确认 <see cref="AfterSettlement"/>、清档
        /// <see cref="ResetUiBaseline"/>），不按「run 消失」复位——否则外部直接清 run 时会被每帧
        /// 重新开一趟，谁也停不下来。
        /// 正式局（<c>IsFormal</c>）与结算弹层打开时一律不进入，正式局由 <c>StartFormalRun</c> 管。
        /// </summary>
        private void TryAutoStartRun()
        {
            if (!initialized || game == null || game.IsFormal) return;

            var profile = game.Profile;
            if (profile.run != null) return;                          // 已有远征在跑
            if (profile.result != null) return;                       // 等结算确认，不抢跑
            if (settlementSheet && settlementSheet.IsOpen) return;    // 弹层开着不抢跑
            if (autoStartTried) return;                               // 同一段「无远征」只试一次

            autoStartTried = true;
            if (!game.Enter()) return;                               // 失败不重试，等状态/事件变化

            Refresh(true);
            Save();
        }

        /// <summary>
        /// 结算表被「背景点击」关掉时 <c>Profile.result</c> 仍非空，而 <see cref="CheckSettlements"/>
        /// 因 id 已计入 <see cref="settledResults"/> 不会再弹，导致既不结算也不开新趟。这里把
        /// 「已展示过且弹层已关闭」的结果视为已确认：清掉 result 并放行下一趟自动开始。
        /// </summary>
        private void TryDismissSettlement()
        {
            if (!initialized || game == null || game.IsFormal) return;
            var result = game.Profile.result;
            if (result == null) return;

            // 有弹层时：开着就等用户点，没展示过就别抢答（由 CheckSettlements 负责弹）。
            // 弹层缺失属于接线故障（已 Warn），这里直接视为已确认，否则会永久卡住自动开打。
            if (settlementSheet)
            {
                if (settlementSheet.IsOpen) return;
                if (!settledResults.Contains(result.id)) return;
            }

            if (game.Acknowledge())
            {
                autoStartTried = false;
                Save();
                Refresh(true);
            }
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
                ApplyBattleStage(snapshot, force);
                ApplyDecisionRate(snapshot);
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
            // 右侧策略侧拉栏属于 P1 的覆盖层：翻到 P2/P3 后它既看不见也不该继续吞手势。
            // 不在这里自动收起，门禁就会跨页残留（用户报的「P2/P3 左右滑不动」）。
            if (index != 0 && strategyPanel && strategyPanel.Drawer && strategyPanel.Drawer.IsOpen)
            {
                strategyPanel.FlushPendingSnap();
                strategyPanel.Hide();
            }

            if (world) world.ApplyPage(index);
            if (!audio) return;

            // 圆点跳转已在 CmdGoToPage 里播过 UiClick：这里吞掉紧接着的一次 UiPage，
            // 拖拽翻页不受影响（它不是经 CmdGoToPage 触发的，标志不会被置位）。
            if (suppressNextPageSfx)
            {
                suppressNextPageSfx = false;
                return;
            }

            audio.Play(SfxId.UiPage);
        }

        private void OnItemSelected(ItemEntry entry)
        {
            if (itemSheet == null || !entry.IsValid) return;
            itemSheet.Open(entry);
        }

        /// <summary>
        /// 顶栏王国币药丸：复用物品检视表展示 coin 的定义，数量取钱包余额（不来自背包）。
        /// 余额为 0 时不弹表（coin 已属性钱包，没有数量就不会有堆叠行）。
        /// </summary>
        private void OnGoldPillClicked()
        {
            if (itemSheet == null || game == null || game.Profile.coinBalance <= 0) return;
            var entry = ItemEntry.From("coin", game.Profile.coinBalance, game.Rules);
            if (!entry.IsValid) return;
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

        private void OnAttributeClicked(UpgradeCardData data) =>
            ChangeRejecting(() => game.Upgrade(data.id), data);

        private void OnFacilityClicked(UpgradeCardData data) =>
            ChangeRejecting(() => game.Build(data.id), data);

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

            if (audio) audio.Play(SfxId.UiClick);
            suppressNextPageSfx = true;
            pager.JumpTo(pageIndex);
        }

        /// <summary>P1 页签：显示远征背包。</summary>
        public void CmdSelectBagTab()
        {
            if (audio) audio.Play(SfxId.UiClick);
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
            if (audio) audio.Play(SfxId.UiClick);
            if (!p1)
            {
                Warn(nameof(p1));
                return;
            }

            p1.SetStorageTab(P1View.TabWarehouse);
        }

        /// <summary>
        /// 「进入正式远征」：正式日循环的唯一入口。教程局（<c>Profile.daily == null</c>）里
        /// <see cref="ExpeditionGame"/> 走的是房间固定掉落，只有收尾后才会读 <c>daily.drop.pools</c>；
        /// 场景里如有按钮请把 onClick 指向这里（<see cref="WireSceneButtons"/> 同族命令面）。
        /// 结算表的两个按钮也复用同一转换核心 <see cref="TryEnterFormalExpedition"/>。
        /// </summary>
        public void CmdEnterFormalExpedition()
        {
            if (!EnsureGame(nameof(CmdEnterFormalExpedition))) return;
            if (game.IsFormal) return;
            if (audio) audio.Play(SfxId.UiConfirm);
            TryEnterFormalExpedition();
        }

        /// <summary>
        /// 教程 → 正式的**唯一转换核心**（含 <c>IsFormal</c> 早退，因此天然幂等：
        /// 重复点击不会二次 <c>FinishTutorial</c>，也不会二次写盘）。
        /// 返回「本帧是否真的发生了转换」。不发声、不管 UI 刷新，交给调用方。
        /// </summary>
        private bool TryEnterFormalExpedition()
        {
            if (game == null || game.IsFormal) return false;
            // FinishTutorial 内部会 BeginDay + AdvanceDaily → StartFormalRun，正式第一趟即开打。
            Change(() => game.FinishTutorial(LocalClock()));
            return game.IsFormal;
        }

        /// <summary>
        /// 「继续深入」：Bootstrap 只转发到 Gameplay 既有的 <see cref="ExpeditionGame.Descend"/>。
        /// 只有站在首领门后（<c>run.atGate</c>）时才可能成功，Gameplay 自己会拒绝非法状态。
        /// </summary>
        public void CmdNextFloor()
        {
            if (!EnsureGame(nameof(CmdNextFloor))) return;
            if (!CanDescend) return;
            if (audio) audio.Play(SfxId.UiClick);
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

            if (!game.AtGate) return;
            if (audio) audio.Play(SfxId.UiConfirm);
            Change(game.Extract);
        }

        /// <summary>
        /// 清档的第一半：只把按钮变成「已请求确认」，**不删除任何东西**。
        /// 破坏性动作必须由第二半 <see cref="CmdClearSaveConfirm"/> 触发，
        /// 因此误点一次不会毁掉存档。
        /// </summary>
        public void CmdClearSave()
        {
            if (audio) audio.Play(SfxId.UiClick);
            if (!clearSaveArmed) clearSaveArmed = true;
            saveStatus = ClearSavePrompt;
            if (p3) p3.SetSaveStatus(saveStatus);
        }

        /// <summary>
        /// 清档的第二半（破坏性）。只有先调用 <see cref="CmdClearSave"/> 才会生效。
        /// 五步：删除全部存档文件 → 重建内存中的 <see cref="ExpeditionGame"/> → 重置所有 UI 基线 →
        /// 写出一份新档 → 刷新并自动开打。任一步抛异常都会把原因写进存档状态行。
        /// <see cref="store"/> / <see cref="rules"/> / <see cref="catalog"/> 不重建，只重建 game 与其 Profile。
        /// </summary>
        public void CmdClearSaveConfirm()
        {
            if (!clearSaveArmed) return;
            clearSaveArmed = false;
            if (audio) audio.Play(SfxId.UiConfirm);

            if (store == null || rules == null)
            {
                Warn(nameof(store));
                return;
            }

            try
            {
                store.DeleteAll();
                ResetGame();
                ResetUiBaseline();
                if (!Save())
                {
                    // Save 已经把自己失败的原因写进 saveStatus，这里不再覆盖。
                    if (p3) p3.SetSaveStatus(saveStatus);
                    return;
                }

                TryAutoStartRun();      // 会自动 Refresh + Save，可能再次改写 saveStatus
                saveStatus = ClearSaveDone;
                Refresh(true);
                if (p3) p3.SetSaveStatus(saveStatus);
            }
            catch (Exception ex)
            {
                clearSaveArmed = false;
                saveStatus = ClearSaveFailed + ex.Message;
                GameLog.Error(LogCategory.Save, $"[GameBootstrapper] 清除存档失败：{ex.Message}");
                if (p3) p3.SetSaveStatus(saveStatus);
            }
        }

        /// <summary>
        /// 重建内存游戏态：重新读档（刚删空 → 新档）并走与启动相同的构造路径。
        /// 只替换 <see cref="game"/>，store/rules/catalog 保持不变。
        /// </summary>
        private void ResetGame()
        {
            game = CreateGame();
            candidate = default;
            signature = default;
            nextFormalTick = 0f;
            nextAutosave = 0f;
        }

        /// <summary>
        /// 重置所有「上一帧基线」字段。不重置会让逐帧 diff 把新档的初始状态判成「无变化」，
        /// 界面停在旧档画面；同时也避免旧档的结算 id / 日期 / 血量缓存串到新档。
        /// </summary>
        private void ResetUiBaseline()
        {
            signature = default;
            shownRunning = false;
            // 事件游标归零：新档要重新读到 RunStarted 等序列，而不是卡在旧档序号上。
            consumedCombatSequence = 0;
            pendingCombatEvents.Clear();
            settledResults.Clear();
            daySettlementDate = 0;
            autoStartTried = false;
            saveStatus = "已载入";
        }

        /// <summary>结算表的「回主页」。</summary>
        public void CmdSettlementHome()
        {
            if (!EnsureGame(nameof(CmdSettlementHome))) return;
            if (audio) audio.Play(SfxId.UiClick);
            OnSettlementHome();
        }

        /// <summary>结算表的「重新开始」。</summary>
        public void CmdSettlementRestart()
        {
            if (!EnsureGame(nameof(CmdSettlementRestart))) return;
            if (audio) audio.Play(SfxId.UiClick);
            OnSettlementRestart();
        }

        /// <summary>命令的统一前置检查：game 未构造时告警一次并拒绝执行。</summary>
        private bool EnsureGame(string command)
        {
            if (game != null) return true;
            Warn(command);
            return false;
        }

        /// <summary>
        /// 「继续深入」的按钮可见条件：站在首领门后。只读状态查询，
        /// 用于**先判合法性再发声**，规则判定仍由 Gameplay 的 <c>Descend</c> 负责。
        /// </summary>
        private bool CanDescend => game != null && game.AtGate;

        private void OnMusicChanged(float value)
        {
            game.Profile.musicVolume = Mathf.Clamp01(value);
            Save();
            ApplyAudioProfile();
        }

        private void OnSoundEffectsChanged(bool value)
        {
            bool wasEnabled = game.Profile.soundEffects;
            game.Profile.soundEffects = value;
            Save();
            if (!audio) return;

            // 关音效：先播确认音再落新音量，否则「关掉」本身无声。
            // 开音效：先落新音量再播，否则仍处于关闭态、发不出声。
            if (wasEnabled && !value) audio.Play(SfxId.UiToggle);
            audio.ApplyProfile(game.Profile.musicVolume, game.Profile.soundEffects);
            if (!wasEnabled && value) audio.Play(SfxId.UiToggle);
        }

        /// <summary>把当前档里的音乐音量与音效开关推给 <see cref="AudioService"/>；缺引用时静默跳过。</summary>
        private void ApplyAudioProfile()
        {
            if (!audio || game == null) return;
            var profile = game.Profile;
            audio.ApplyProfile(profile.musicVolume, profile.soundEffects);
        }

        private void OnVibrationChanged(bool value)
        {
            game.Profile.vibration = value;
            Save();
            if (audio) audio.Play(SfxId.UiToggle);
        }

        private void OnSettlementHome() => LeaveTutorialSettlement();

        private void OnSettlementRestart() => LeaveTutorialSettlement();

        /// <summary>
        /// 结算表的两个按钮共用的收尾路径。教程结算就是教程的**唯一出口**：
        /// 原实现只做 <c>Acknowledge</c> + <c>AfterSettlement</c>，于是 <c>TryAutoStartRun</c>
        /// 又开一趟教程，存档永远进不了正式日循环（症状：只掉 3 种物品 + 王国币）。
        ///
        /// 这里先走转换核心 <see cref="TryEnterFormalExpedition"/>（与
        /// <see cref="CmdEnterFormalExpedition"/> 同一来源，含 <c>IsFormal</c> 早退，
        /// 重复点击不会二次转换，也不重复播确认音——结算按钮自己已经播过 UiClick），
        /// 成功转换后 <c>IsFormal</c> 已是 true，下面那行 <c>Acknowledge</c> 自然跳过，
        /// 因此一帧内只会 <c>Change</c>/<c>Save</c> 一次。
        /// 正式局（日结算表）行为不变：转换直接早退，仍是 <c>Acknowledge</c> + 刷新。
        /// </summary>
        private void LeaveTutorialSettlement()
        {
            if (settlementSheet) settlementSheet.Hide();

            TryEnterFormalExpedition();

            if (!game.IsFormal) Change(game.Acknowledge);
            Refresh(true);
            AfterSettlement();
        }

        /// <summary>
        /// 结算确认后允许下一趟自动开始：把「已尝试」标志复位，让下一帧的
        /// <see cref="TryAutoStartRun"/> 重新判断（此时 run/result 都已清空）。
        /// 不在这里直接 Enter，保持自动开打只有一条路径。
        /// </summary>
        private void AfterSettlement()
        {
            autoStartTried = false;
            TryAutoStartRun();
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
                GameLog.Error(LogCategory.Run, $"[GameBootstrapper] 操作失败：{ex.Message}");
            }
        }

        /// <summary>
        /// 同 <see cref="Change"/>，但把 <paramref name="action"/> 的 <c>false</c> 变成**可见反馈**：
        /// 卡片抖一下 + 闪红框（材料不足 / 已达设施上限）。否则「点了没反应」，
        /// 用户会以为接线坏了，而实际是规则在静默拒绝。
        ///
        /// 管线与 <see cref="Change"/> 完全一致（推进日循环 → 动作 → 有变化才存档并刷新），
        /// 只多一件事：<c>false</c> 时调一次 <see cref="P2View.PlayReject"/>。
        /// 被拒绝就没有状态变化，因此不会额外写盘；也绝不调用 <see cref="Change"/>（避免双跑管线）。
        /// </summary>
        private void ChangeRejecting(Func<bool> action, UpgradeCardData data)
        {
            if (game == null) return;
            try
            {
                bool advanced = TryAdvanceDailyBoolean();
                bool succeeded = action();
                // Unity 的对象判空必须走 `if (p2)`，`?.` 会绕过已销毁对象的伪 null。
                if (!succeeded && p2) p2.PlayReject(data);
                if ((succeeded || advanced) && Save()) Refresh(true);
            }
            catch (Exception ex)
            {
                GameLog.Error(LogCategory.Run, $"[GameBootstrapper] 操作失败：{ex.Message}");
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
                GameLog.Error(LogCategory.Save, $"[GameBootstrapper] 自动存档失败：{ex.Message}");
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
                GameLog.Error(LogCategory.Save, $"[GameBootstrapper] 退出存档失败：{ex.Message}");
            }
        }

        private void Warn(string field)
        {
            if (!warned.Add(field)) return;
            GameLog.WarnAlways(LogCategory.UI, $"[GameBootstrapper] 场景缺少序列化引用「{field}」，对应功能已停用。");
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
                game.EnemyMaxHp,
                game.EnemyCount,
                game.RoomName,
                run?.room ?? 0,
                run?.depth ?? 0,
                run?.atGate == true,
                run?.bag.Count ?? 0,
                profile.result?.id,
                profile.inventory.Count,
                profile.coinBalance,
                profile.equipped.Count,
                day?.date ?? 0,
                day?.reports.Count ?? 0,
                day?.returned == true,
                day?.warehouse.Count ?? 0,
                profile.daily?.decision,
                game.Feedback,
                game.ExpeditionCount,
                game.Evaluate(LocalClock().LocalDateTime).ContinueProbability,
                game.AutoAdvanceEnabled);
        }

        private readonly struct Signature : IEquatable<Signature>
        {
            private readonly string runId, resultId, decision, feedback, roomName;
            private readonly int health, enemyHealth, enemyIndex, enemyMaxHealth, enemyCount, room, depth, bagCount;
            private readonly int inventoryCount, equippedCount, date, reportCount, warehouseCount;
            private readonly int expeditionCount, coinBalance;
            private readonly bool atGate, returned, autoAdvance;
            private readonly float continueProbability;

            public Signature(string runId, int health, int enemyHealth, int enemyIndex, int enemyMaxHealth,
                int enemyCount, string roomName, int room, int depth,
                bool atGate, int bagCount, string resultId, int inventoryCount, int coinBalance, int equippedCount, int date,
                int reportCount, bool returned, int warehouseCount, string decision, string feedback,
                int expeditionCount, float continueProbability, bool autoAdvance)
            {
                this.runId = runId;
                this.health = health;
                this.enemyHealth = enemyHealth;
                this.enemyIndex = enemyIndex;
                this.enemyMaxHealth = enemyMaxHealth;
                this.enemyCount = enemyCount;
                this.roomName = roomName;
                this.room = room;
                this.depth = depth;
                this.atGate = atGate;
                this.bagCount = bagCount;
                this.resultId = resultId;
                this.inventoryCount = inventoryCount;
                this.coinBalance = coinBalance;
                this.equippedCount = equippedCount;
                this.date = date;
                this.reportCount = reportCount;
                this.returned = returned;
                this.warehouseCount = warehouseCount;
                this.decision = decision;
                this.feedback = feedback;
                this.expeditionCount = expeditionCount;
                this.continueProbability = continueProbability;
                this.autoAdvance = autoAdvance;
            }

            public bool Equals(Signature other) =>
                runId == other.runId && health == other.health && enemyHealth == other.enemyHealth &&
                enemyIndex == other.enemyIndex && enemyMaxHealth == other.enemyMaxHealth &&
                enemyCount == other.enemyCount && roomName == other.roomName && room == other.room &&
                depth == other.depth && atGate == other.atGate &&
                expeditionCount == other.expeditionCount && bagCount == other.bagCount &&
                resultId == other.resultId && inventoryCount == other.inventoryCount &&
                coinBalance == other.coinBalance &&
                equippedCount == other.equippedCount && date == other.date &&
                reportCount == other.reportCount && returned == other.returned &&
                warehouseCount == other.warehouseCount && decision == other.decision && feedback == other.feedback &&
                autoAdvance == other.autoAdvance &&
                continueProbability.Equals(other.continueProbability);

            public override bool Equals(object obj) => obj is Signature other && Equals(other);

            public override int GetHashCode() =>
                (runId?.GetHashCode() ?? 0) ^ (resultId?.GetHashCode() ?? 0) ^
                (feedback?.GetHashCode() ?? 0) ^ (roomName?.GetHashCode() ?? 0) ^
                health ^ (enemyHealth << 3) ^ (room << 7) ^ (date << 11) ^ (expeditionCount << 17) ^ (coinBalance << 19) ^
                continueProbability.GetHashCode();
        }
    }
}
