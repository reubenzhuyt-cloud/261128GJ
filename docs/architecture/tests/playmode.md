# PlayMode Tests

> last-verified: 工作区 @ 2026-12-04

## 职责范围
对真实 `ExpeditionPreview` 场景做端到端覆盖：启动装配、三页导航、仓库格、弹层、偏好与战斗推进。驱动新版公开 API，不再引用 legacy UI。

## 关键路径
- `261128GJ/Assets/Tests/PlayMode/ExpeditionPreviewTests.cs` — 10 个 `[UnityTest]`（另有 `SetUp`/`TearDown` 中 2 个场景加载协程）
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef` — 引用 `Expedition.Bootstrap`

## 核心符号
- `Expedition.Navigation.PlayModeTests` asmdef (`Expedition.Navigation.PlayModeTests.asmdef`) — 名称沿用旧值、无平台限制，引用 Core/Data/Gameplay/UI/Bootstrap/Unity.ugui。
- `LoadNewUiScene` (`ExpeditionPreviewTests.cs:40`) / `UnloadNewUiScene` (`:79`) — `SceneManager.LoadSceneAsync(Additive)` 附加载入与 `UnityTearDown` 卸载；`SetUp` 把真实存档目录改名为 `.testbak`、`TearDown` 还原，保证首帧全新档且不写坏开发者档。
- 10 个用例：`SceneBootsRulesAndShowsOnlyP1` (`:97`)、`PagerMovesBetweenPagesAndTogglesAlphas` (`:128`)、`BagGridLaysOutRowMajorFromTopLeft` (`:165`)、`WarehouseGridVirtualizesInsteadOfInstantiatingEveryCell` (`:243`)、`ItemDetailSheetOpensWithItemAndCloses` (`:277`)、`SettlementSheetOpensWithBothButtons` (`:303`)、`SettingsPageBindsVersionSwitchesAndClearSaveState` (`:335`)、`GameplayAdvancesAndP1ReflectsState` (`:375`)、`P2ScrollPositionSurvivesRepeatedRefresh` (`:475`)、`SettingsStoreVolumeAndBothPreferences` (`:597`)。
- 被测 API：`GameBootstrapper`（含 `Cmd*`）、`P1View.RefreshFromState/SetVisible/SetStorageTab`、`P2View`/`P3View.SetVisible/Bind`、`PagePager.GoTo/CurrentPage/PageChanged`、`StorageGridView.SetItems/Mode/ItemCount/VisibleRowCount/ColumnCount`、`ItemDetailSheet.Open/Close`、`SettlementSheet.Open/Data/HomeClicked`、`ExpeditionGame.Enter/Advance`。

## 依赖关系
- 上游: bootstrap/scene.md（场景路径）、bootstrap/composition-root.md、ui/*、gameplay/*。
- 下游: 无。

## 数据与配置
- 使用 `Application.persistentDataPath/ExpeditionAnew`；用例间以 `.testbak` 改名方式隔离，避免污染开发者存档。
- 控件由新视图与预制体提供，不再按运行时生成的按钮文本定位。

## 已知约束 / 坑
- 使用 `[UnityTest]` 协程，需要真实帧循环，不能放进 Editor-only 的 EditMode 程序集。
- 场景按精确路径加载；改名或移动会打断全部用例。
- 仓库格用例已从「6 列」改为按行优先布局断言（`BagGridLaysOutRowMajorFromTopLeft`），列数由预制体尺寸推导，不要再断言固定 6 列。
- 战斗表现改走 `BattleStageView` + `CombatEvent` 事件流（见 gameplay/combat-events.md），用例不再引用已删除的 `PlayerHudView` 等旧战斗脚本。
- `IsKnownWiringGap` 方法及其唯一调用点已从 `ExpeditionPreviewTests.cs` 删除（`c3cfc57`，已与源码核对）：`OnLog` 不再放行任何 Error/Exception/Assert 或 `IsWiringProblem` 命中的 Warning；`IsWiringProblem` (`:756`) 保留。此前放行的 7 条引用均已接线并验证非 null：`battleStage` (`ExpeditionPreview.unity:17167`)、`audio` (`:17171`)、`progress` (`:2064`)、`dropPrefab`/`dropLayer` (`:16953`/`:16954`)、`slots` (`:1940`–`:1976`)、`heroBar` (`:1983`–`:1991`)。不要再按「接线缺口」处理。
- `P2ScrollPositionSurvivesRepeatedRefresh` 回归「P2 上下滑动不生效」：`P2View.RefreshFromState` 改为按装备指纹 `GearStamp` 判定，只在装备集合变化时滚回顶部；首帧绑定仍复位到顶部。
- `WarehouseGridVirtualizesInsteadOfInstantiatingEveryCell` 断言 1000 格仓库 `InstanceCount < 500`（虚拟化）。
- `StageText` 节点与序列化键均已移除，场景 YAML 零命中（已与源码核对）；两处 `FindText(..., "StageText")` 断言也已删除，仅在注释中提及（`:118`/`:400`）。不要再按「残留空引用」处理。
- 最新基线 **10/10 通过**（主工作区实机，2026-12-04；EditMode 546/0）；旧「按 legacy UI 编写、正在迁移」与旧镜像工程批处理的记录已作废。
- 验证入口：在主工作区 `261128GJ/` 实机加载真实场景跑用例，由 unitymaster 通过 Unity Editor MCP 执行编译 / 测试 / 截图；主工程 Editor 打开时不跑 batchmode。
- 新增 UI 公开 API 或改 `GameBootstrapper` 序列化字段必须同步本测试与场景，否则端到端覆盖失效。

## Links
- Parent: INDEX.md