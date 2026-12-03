# PlayMode Tests

> last-verified: f85dd6c(工作区) @ 2026-12-04

## 职责范围
对真实 `ExpeditionPreview` 场景做端到端覆盖：启动装配、三页导航、仓库格、弹层、偏好与战斗推进。驱动新版公开 API，不再引用 legacy UI。

## 关键路径
- `261128GJ/Assets/Tests/PlayMode/ExpeditionPreviewTests.cs` — 8 个 `[UnityTest]`（另有 `SetUp`/`TearDown` 中 2 个场景加载协程）
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef` — 引用 `Expedition.Bootstrap`

## 核心符号
- `Expedition.Navigation.PlayModeTests` asmdef (`Expedition.Navigation.PlayModeTests.asmdef`) — 名称沿用旧值、无平台限制，引用 Core/Data/Gameplay/UI/Bootstrap/Unity.ugui。
- `LoadNewUiScene` (`ExpeditionPreviewTests.cs:40`) / `UnloadNewUiScene` (`:79`) — `SceneManager.LoadSceneAsync(Additive)` 附加载入与 `UnityTearDown` 卸载；`SetUp` 把真实存档目录改名为 `.testbak`、`TearDown` 还原，保证首帧全新档且不写坏开发者档。
- 8 个用例：`SceneBootsRulesAndShowsOnlyP1` (`:97`)、`PagerMovesBetweenPagesAndTogglesAlphas` (`:128`)、`BagGridLaysOutRowMajorFromTopLeft` (`:165`)、`ItemDetailSheetOpensWithItemAndCloses` (`:236`)、`SettlementSheetOpensWithBothButtons` (`:262`)、`SettingsPageBindsVersionSwitchesAndClearSaveState` (`:294`)、`GameplayAdvancesAndP1ReflectsState` (`:334`)、`SettingsStoreVolumeAndBothPreferences` (`:415`)。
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
- `IsKnownWiringGap` 白名单放行 `battleStage`/`progress`/`slots`/`heroBar`、`strategyPanel`/`decisionRate`、`[FloatingTextSpawner] dropPrefab`/`dropLayer` 等场景接线缺口（工作区未提交）；音频 `audio` 已接线，其放行条目应删除。接线缺口完成后逐条删除白名单，否则真实回归会被掩盖。
- `P2ScrollPositionSurvivesRepeatedRefresh` 回归「P2 上下滑动不生效」：`P2View.RefreshFromState` 改为按装备指纹 `GearStamp` 判定，只在装备集合变化时滚回顶部；首帧绑定仍复位到顶部。
- `WarehouseGridVirtualizesInsteadOfInstantiatingEveryCell` 断言 1000 格仓库 `InstanceCount < 500`（虚拟化）。
- `StageText` 节点已由用户有意删除，两处 `FindText(..., "StageText")` 断言已移除；场景仍残留 `stageText: {fileID: 0}` 空键（Unity 静默忽略）。
- 最新镜像实测 **10/10 通过**；旧「按 legacy UI 编写、正在迁移」记录已作废。
- 新增 UI 公开 API 或改 `GameBootstrapper` 序列化字段必须同步本测试与场景，否则端到端覆盖失效。

## Links
- Parent: INDEX.md