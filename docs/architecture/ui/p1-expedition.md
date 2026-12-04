# P1 Expedition

> last-verified: c3cfc57 @ 2026-12-04

## 职责范围
负责远征页：顶栏、阶段状态条、关卡进度块、背包/仓库格与撤离入口。只呈现 `P1Snapshot`，不做规则计算、不碰存档文件。战斗画面（怪物槽位/血条/攻击受击动画）由 ui/world.md 的 `BattleStageView` 负责；本模块只持有快照数据流与场景写入器。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P1/P1View.cs` — 远征页根视图与 `P1Snapshot`
- `261128GJ/Assets/Scripts/UI/P1/StageStatusBar.cs` — 顶栏关卡编号/状态行，持有进度块引用
- `261128GJ/Assets/Scripts/UI/P1/StageProgressView.cs` — 关卡进度块，纯写入器
- `261128GJ/Assets/Scripts/UI/P1/StageProgressState.cs` — 进度格状态纯函数
- `261128GJ/Assets/Scripts/UI/P1/StageTransitionMath.cs` — 过渡状态机与缩放纯函数
- `261128GJ/Assets/Scripts/UI/P1/DecisionRateView.cs`、`DrawerPanelView.cs`、`DrawerMath.cs`、`StrategyPanelView.cs` — 自动决策概率显示与右侧策略侧拉栏
- `261128GJ/Assets/Scripts/UI/Storage/{StorageGridView,StorageCellView}.cs` — 背包/仓库格（见 ui/storage-grid.md）
- `261128GJ/Assets/Scripts/UI/Common/{UiTween,IUiTween}.cs` — 唯一 XTween 门面
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿

## 核心符号
- `P1View` (`P1View.cs:19`) — `RefreshFromState(P1Snapshot)` (`:173`) 只读快照不回写并调 `stageBar.ApplyProgress` (`:192`)；`SetStorageTab(int)` (`:117`)、`ActiveTab` (`:96`) 切背包/仓库；`BagItems`/`WarehouseItems` 为 `[NonSerialized] List<T>`；暴露 `StageBar` (`:99`)/`BagTabButton` (`:102`)/`WarehouseTabButton` (`:106`) 供 Bootstrap 接线。
- `TopInfoBar` (`P1/TopInfoBar.cs`) — 资源胶囊与本次收益；`clockDate` 及日期格式化已删除。
- `StageStatusBar` (`StageStatusBar.cs:25`) — `StageFormat = "{0}-{1}"` (`:54`) 纯编号；`SetStage(int,int,int,int)` (`:59`) 只写「大关-小关」（chapter/floor 同源取 floor），`SetStatus(string)` (`:73`) 只写状态词（默认「战斗中」），已删除 `RoomFormat`/「· 房间 r/R」拼接；新增只读 `Room`/`RoomCount` (`:48`/`:51`)；`NextFloorButton`/`ExtractButton` (`:42`/`:45`)、`StageLabelTemplate`。
- `StageStatusBar.ApplyProgress(in P1Snapshot)` (`StageStatusBar.cs:95`) — 把快照转给场景子节点 `progress`，空引用 `GameLog.Error` 一次并跳过；`Progress` 只读属性 (`:111`)。
- `StageProgressView` (`StageProgressView.cs:26`) — `CellCount = 5` (`:29`)；纯写入器，引用场景节点 `loopLabel` (`:39`)、`symbolLabels[5]`/`stageLabels[5]`/`dashLabels[4]` (`:42`–`:48`)，只做赋值/`SetActive`/改色/改 `localScale`；`Apply(in P1Snapshot)` 刷新，缺引用 `GameLog.Error` 一次，不建节点。缩放基准 `inactiveScale`/`activeScale`/`dashScale` (`:68`/`:71`/`:74`) 为序列化字段；`ScaleForState` (`:416`) 纯函数，当前格 0.75、其余 0.5、短线恒 0.5；`SetVisible` (`:169`)、`BounceCell` (`:333`)、`ResolveTransitionScale` (`:395`)、`RefreshCount` (`:126`) 只读诊断计数。`Apply` **幂等**：先算 `StageProgressLook`，与 `AppliedLook` 等价时整段 no-op。
- `StageProgressState` (`StageProgressState.cs`) — 纯函数 `Resolve`/`Glyph`/`ColorRgba`；`StageCellState` (`:49`)、`StageGlyphs` (`:57`)、`StagePalette`。`StageProgressLook` (`StageProgressState.cs:10`) 是幂等签名，仅含 `expeditionCount`/`depth`/`room`/`atGate`，`EquivalentTo` (`:33`)/`Equals`/`GetHashCode`；血量等渲染无关字段刻意不在其中。
- `StageTransitionMath` (`StageTransitionMath.cs:27`) — 纯函数 `ShouldTransition`/`ScaleAt`/`EaseOutQuad`/`ShrinkScale`/`OvershootScale`/`PeakFor`；`StageProgressVisualState{Idle,Entering,Settled,Transitioning}` (`:8`)；默认缩放常量 `DefaultActiveScale=0.75` (`:33`)、`DefaultInactiveScale=0.5`、`DefaultDashScale=0.5`；过渡 `0.18s`、回弹 `0.22s`、`OvershootPeakAt=0.6`。
- `StageStatusBar` (`StageStatusBar.cs:25`) — `SetDecision(bool showDecision, bool, bool)` (`:68`) 只做显隐（reasonText 链路已下线）；`ApplyProgress` (`:76`) 转给 `progress`；`SetStage(int,int,int,int)` (`:55`) 只记录房号；只读 `Room`/`RoomCount` (`:45`/`:48`)、`NextFloorButton`/`ExtractButton` (`:39`/`:42`)。`statusText`/`stageText`/`SetStatus`/`StageFormat`/「· 房间 r/R」拼接均已删除。
- 策略侧拉栏：`DecisionRateView.Format = "{0}%"` (`DecisionRateView.cs:18`) 与 `FormatProbability` (`:70`)，`Apply` 缺引用 `GameLog.Warn` 跳过；`DrawerPanelView.Open/Close/Toggle/IsOpen`（`anchoredPosition` 位移 + `IUiTween.MoveTo`，点 handle / 左划开 / 右划收）；`DrawerMath.ClosedX/DecideTarget`；`StrategyPanelView.ProbabilityFormat = "{0}%"` (`StrategyPanelView.cs:32`)、`Bind` (`:147`)、`Write(ref cache,...)` 脏检查 (`:157`)，`presetHintText`/`presetPrevButton`/`presetNextButton` (`:61`/`:64`/`:67`) 由 `ScrollRect.onValueChanged` 驱动 `N/M` 与首尾置灰（`WirePager` `:263`、`StepPage` `:306`、`StripCanScroll` `:286`），可翻判定复用 `PagePagerMath.ShouldScrollTakeHorizontal` (`:348`)。HEAD 场景已绑定 `decisionRate`/`strategyPanel`/`drawer` (`ExpeditionPreview.unity:17111`/`:17112`/`:7878`) 与 `presetHint*` (`:7897`–`:7899`)，`PagerBar` 节点在 `:4267`。
- `SnapshotMapper.BuildP1` (`Bootstrap/SnapshotMapper.cs`) — 构造 `P1Snapshot`；填 `Chapter = run?.depth ?? 1`、战斗/门/远征计数字段与 `ContinueProbability`/`PresetIndex` (`:61`–`:62`，来自 `game.Evaluate`)；不再填 `Status`。
- `P1Tween.Resolve` (`P1/P1Tween.cs`) — 从 serialized `tweenProvider` 或父/子组件解析 `IUiTween` 并缓存；失败仅告警跳过动画。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、data/game-log.md（缺引用错误）、gameplay/RunSimulation、gameplay/DailyLoop、gameplay/CombatEvents、ui/Navigation、ui/Storage、ui/Prefabs、bootstrap/SnapshotMapper。
- 下游: bootstrap/CompositionRoot、ui/world.md（`P1Snapshot` 也被 `BattleStageView.Apply` 消费）、tests/PlayMode。

## 数据与配置
- 展示数据全部来自 `P1Snapshot`（Bootstrap 构造）；`StageProgressView` 文案/配色字段在 Inspector 可调，默认符号 `o`/`O`/`●`/`*`，三态色 Pending 灰 `#6b6154` / Done 黄 `#d8b866` / Active 绿 `#6f9a5b`（`StageProgressView.cs:63`–`:65`）。
- 文案规范：`远征 #03`（`LoopFormat = "远征 #{0:00}"`，两位补零，0 → `#01`，超两位自然增长）；关卡 `1-2` 纯编号（`LabelFormat = "{0}-{1}"`，禁用「第」「大关」「房间」「关」字样）；状态词链路已下线（表现改走 ui/floating-text.md 的跳字）。
- 三态令牌在 `Common/UiTheme.cs`：`StageActive #3fd05a` / `StageDone #d8b866` / `StagePending #6b6154`（`:53`–`:57`），`Active` 恒绿、`Done` 才用金。

## 已知约束 / 坑
- 战斗区旧脚本（`BattleSceneView`/`HeroUnitView`/`MobGroupView`/`MobUnitView`/`PlayerHudView`/`FloatingTextView`/`RoomChipBar`/`RoomChipView`）已删除；不要再引用这些类型或对应预制体。
- 进度块是**场景子节点**：需在 `StageBar` 内预先建好 `loopLabel`/`symbolLabels[0..4]`/`stageLabels[0..4]`/`dashLabels[0..3]` 并接线；缺引用只 LogError 跳过，不可运行时拼 20+ 节点（rules/no-runtime-construction.md）。`StageStatusBar.progress` 已接线 (`ExpeditionPreview.unity:2064`，已与源码核对)，PlayMode 的 `IsKnownWiringGap` 白名单已随删除，不要再按「接线缺口」处理。
- `StageProgressView` 的 `symbolBounceAt`/`labelBounceAt` 用 `Time.unscaledTime`，EditMode 下不推进，动画只能靠 PlayMode 目视验收；脉动/回弹/标签脉冲只用 `RectTransform.localScale`，未直接调 XTween。
- 页面上的「继续深入」「撤离」按钮由持久监听器的 `CmdNextFloor`/`CmdExtract` 驱动（见 bootstrap/composition-root.md），`P1View`/`StageStatusBar` 不持有点击事件；重新在视图里订阅会造成双触发。
- 动画只经 `IUiTween`；XTween 只允许在 `Common/UiTween.cs` 直接调用；场景必须保留 `XTween Manager`（见 repo/third-party.md）。
- `BagItems`/`WarehouseItems` 为 `[NonSerialized]` 运行期 DTO，新增列表字段时仍须按此处理，否则 Unity 序列化报错。
- `StageProgressLook` 是幂等守卫的**唯一视觉签名**：新增影响关卡块可见/动画的字段必须同步加进去，否则该字段变化会被 no-op 吞掉。过渡只在 `Update` 推进，组件必须 enabled；整层 `SetActive(false)` 由 `SetVisible(false)` 归位 Idle，恢复后第一次 `Apply` 瞬时完成。
- `overshootSeconds` 必须 ≥ `transitionSeconds`，否则「先回位再继续放大」；代码不保护，调参自行约束。
- `StageText` 节点与序列化键均已移除，场景 YAML 对 `StageText`/`stageText` 零命中（已与源码核对）；PlayMode 两处断言也已移除，不要再按「残留空引用」处理。
- `DecisionRateView`/`StrategyPanelView`/`DrawerPanelView` 的场景引用已接线；`battleStage`/`audio`/`progress`/`slots`/`heroBar`/`dropPrefab`/`dropLayer` 也全部非 null（见 tests/playmode.md）。`IsKnownWiringGap` 方法与调用点已从 `ExpeditionPreviewTests.cs` 删除（已与源码核对），不要再引用这个白名单。
- `Progress` 的 `sizeDelta` 为 `(139.58398,34.412)` (`ExpeditionPreview.unity:16758`)，由 113.27×27.93 放大 1.25 倍，子格/文本同步；代码侧 `inactiveScale/activeScale/dashScale` 未随之改变。

## Links
- Parent: INDEX.md
