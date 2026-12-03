# P1 Expedition

> last-verified: 工作区(未提交) @ 2026-12-03

## 职责范围
负责远征页：顶栏、阶段状态条、关卡进度块、背包/仓库格与撤离入口。只呈现 `P1Snapshot`，不做规则计算、不碰存档文件。战斗画面（怪物槽位/血条/攻击受击动画）由 ui/world.md 的 `BattleStageView` 负责；本模块只持有快照数据流与场景写入器。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P1/P1View.cs` — 远征页根视图与 `P1Snapshot`
- `261128GJ/Assets/Scripts/UI/P1/StageStatusBar.cs` — 顶栏关卡编号/状态行，持有进度块引用
- `261128GJ/Assets/Scripts/UI/P1/StageProgressView.cs` — 关卡进度块，纯写入器（工作区未提交）
- `261128GJ/Assets/Scripts/UI/P1/StageProgressState.cs` — 进度格状态纯函数（工作区未提交）
- `261128GJ/Assets/Scripts/UI/Storage/{StorageGridView,StorageCellView}.cs` — 背包/仓库格（见 ui/storage-grid.md）
- `261128GJ/Assets/Scripts/UI/Common/{UiTween,IUiTween}.cs` — 唯一 XTween 门面
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿

## 核心符号
- `P1View` (`P1View.cs:19`) — `RefreshFromState(P1Snapshot)` (`:173`) 只读快照不回写并调 `stageBar.ApplyProgress` (`:192`)；`SetStorageTab(int)` (`:117`)、`ActiveTab` (`:96`) 切背包/仓库；`BagItems`/`WarehouseItems` 为 `[NonSerialized] List<T>`；暴露 `StageBar` (`:99`)/`BagTabButton` (`:102`)/`WarehouseTabButton` (`:106`) 供 Bootstrap 接线。
- `TopInfoBar` (`P1/TopInfoBar.cs`) — 资源胶囊与本次收益；`clockDate` 及日期格式化已删除。
- `StageStatusBar` (`StageStatusBar.cs:25`) — `StageFormat = "{0}-{1}"` (`:54`) 纯编号；`SetStage(int,int,int,int)` (`:59`) 只写「大关-小关」（chapter/floor 同源取 floor），`SetStatus(string)` (`:73`) 只写状态词（默认「战斗中」），已删除 `RoomFormat`/「· 房间 r/R」拼接；新增只读 `Room`/`RoomCount` (`:48`/`:51`)；`NextFloorButton`/`ExtractButton` (`:42`/`:45`)、`StageLabelTemplate`。
- `StageStatusBar.ApplyProgress(in P1Snapshot)` (`StageStatusBar.cs:95`) — 把快照转给场景子节点 `progress`，空引用 `GameLog.Error` 一次并跳过；`Progress` 只读属性 (`:111`)。
- `StageProgressView` (`StageProgressView.cs:22`) — `CellCount = 5` (`:25`)；纯写入器，引用 `StageBar` 内场景节点 `loopLabel` (`:39`)、`symbolLabels[5]`/`stageLabels[5]`/`dashLabels[4]` (`:42`–`:48`)，只做赋值/`SetActive`/改色/改 `localScale`；`Apply(in P1Snapshot)` (`:116`) 刷新，缺引用 `GameLog.Error` 一次 (`:277`)，不建节点。
- `StageProgressState` (`StageProgressState.cs:47`) — 纯函数 `Resolve(int,int,bool,int)` (`:54`)、`Glyph` (`:64`)、`ColorRgba` (`:76`)；`StageCellState` (`:4`)、`StageGlyphs` (`:12`)、`StagePalette` (`:28`)。
- `SnapshotMapper.BuildP1` (`Bootstrap/SnapshotMapper.cs:16`) — 构造 `P1Snapshot`；`Chapter = run?.depth ?? 1` (`:35`) 与 `Floor` 同源；填 `EnemyHp`/`EnemyMaxHp`/`EnemyIndex`/`EnemyCount`/`RoomName`/`AttackInterval`/`AtGate`/`ExpeditionCount`。
- `P1Tween.Resolve` (`P1/P1Tween.cs`) — 从 serialized `tweenProvider` 或父/子组件解析 `IUiTween` 并缓存；失败仅告警跳过动画。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、data/game-log.md（缺引用错误）、gameplay/RunSimulation、gameplay/DailyLoop、gameplay/CombatEvents、ui/Navigation、ui/Storage、ui/Prefabs、bootstrap/SnapshotMapper。
- 下游: bootstrap/CompositionRoot、ui/world.md（`P1Snapshot` 也被 `BattleStageView.Apply` 消费）、tests/PlayMode。

## 数据与配置
- 展示数据全部来自 `P1Snapshot`（Bootstrap 构造）；`StageProgressView` 文案/配色字段在 Inspector 可调，默认符号 `o`/`O`/`●`/`*`，三态色 Pending 灰 `#6b6154` / Done 黄 `#d8b866` / Active 绿 `#6f9a5b`（`StageProgressView.cs:63`–`:65`）。
- 文案规范：`远征 #03`（`LoopFormat = "远征 #{0:00}"`，两位补零，0 → `#01`，超两位自然增长，`StageProgressView.cs:34`/`:134`）；关卡 `1-2` 纯编号（`LabelFormat = "{0}-{1}"` `:35`，禁用「第」「大关」「房间」「关」字样）；状态词独立一行（`StatusText`）。

## 已知约束 / 坑
- 战斗区旧脚本（`BattleSceneView`/`HeroUnitView`/`MobGroupView`/`MobUnitView`/`PlayerHudView`/`FloatingTextView`/`RoomChipBar`/`RoomChipView`）已删除；不要再引用这些类型或对应预制体。
- 进度块是**场景子节点**：需在 `StageBar` 内预先建好 `loopLabel`/`symbolLabels[0..4]`/`stageLabels[0..4]`/`dashLabels[0..3]` 并接线；缺引用只 LogError 跳过，不可运行时拼 20+ 节点（rules/no-runtime-construction.md）。PlayMode 的 `IsKnownWiringGap` 白名单放行了这些接线缺口，场景接好后应删除白名单。
- `StageProgressView` 的 `symbolBounceAt`/`labelBounceAt` 用 `Time.unscaledTime`，EditMode 下不推进，动画只能靠 PlayMode 目视验收；脉动/回弹/标签脉冲只用 `RectTransform.localScale`，未直接调 XTween。
- 页面上的「继续深入」「撤离」按钮由持久监听器的 `CmdNextFloor`/`CmdExtract` 驱动（见 bootstrap/composition-root.md），`P1View`/`StageStatusBar` 不持有点击事件；重新在视图里订阅会造成双触发。
- 动画只经 `IUiTween`；XTween 只允许在 `Common/UiTween.cs` 直接调用；场景必须保留 `XTween Manager`（见 repo/third-party.md）。
- `BagItems`/`WarehouseItems` 为 `[NonSerialized]` 运行期 DTO，新增列表字段时仍须按此处理，否则 Unity 序列化报错。

## Links
- Parent: INDEX.md
