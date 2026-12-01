# PlayMode Tests

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
对真实 `ExpeditionPreview` 场景做端到端覆盖：启动装配、三页导航、仓库格、弹层、偏好与战斗推进。驱动新版公开 API，不再引用 legacy UI。

## 关键路径
- `261128GJ/Assets/Tests/PlayMode/ExpeditionPreviewTests.cs` — 8 个 `[UnityTest]`
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef` — 新增 `Expedition.Bootstrap` 引用

## 核心符号
- `Expedition.Navigation.PlayModeTests` asmdef (`Expedition.Navigation.PlayModeTests.asmdef:2`) — 名称沿用旧值、无平台限制，引用 Core/Data/Gameplay/UI/Bootstrap/Unity.ugui。
- `LoadNewUiScene` (`:37`) / `UnloadNewUiScene` (`:76`) — `SceneManager.LoadSceneAsync(Additive)` 附加载入与 `UnityTearDown` 卸载；`SetUp` 把真实存档目录改名为 `.testbak`、`TearDown` 还原，保证首帧全新档且不写坏开发者档。
- 8 个用例：`SceneBootsRulesAndShowsOnlyP1` (`:94`)、`PagerMovesBetweenPagesAndTogglesAlphas` (`:125`)、`BagGridLaysOutSixColumnsWithRarityColor` (`:162`)、`ItemDetailSheetOpensWithItemAndCloses` (`:217`)、`SettlementSheetOpensWithBothButtons` (`:243`)、`SettingsPageBindsVersionSwitchesAndClearSaveState` (`:275`)、`GameplayAdvancesAndP1ReflectsState` (`:315`)、`SettingsStoreVolumeAndBothPreferences` (`:391`)。
- 被测 API：`GameBootstrapper`、`P1View.RefreshFromState/SetVisible`、`P2View`/`P3View.SetVisible/Bind`、`PagePager.GoTo/CurrentPage/PageChanged`、`StorageGridView.SetItems/Mode/ItemCount/VisibleRowCount`、`ItemDetailSheet.Open/Close`、`SettlementSheet.Open/Data/HomeClicked`、`PlayerHudView` HP 文案、`ExpeditionGame.Enter/Advance`。

## 依赖关系
- 上游: bootstrap/Scene（场景路径）、bootstrap/CompositionRoot、ui/*、gameplay/*。
- 下游: 无。

## 数据与配置
- 使用 `Application.persistentDataPath/ExpeditionAnew`；用例间以 `.testbak` 改名方式隔离，避免污染开发者存档。
- 控件由新视图与预制体提供，不再按运行时生成的按钮文本定位。

## 已知约束 / 坑
- 使用 `[UnityTest]` 协程，需要真实帧循环，不能放进 Editor-only 的 EditMode 程序集。
- 场景按精确路径加载；改名或移动会打断全部用例。
- 旧 `OnApplicationFocus has no receiver!` 噪声来自已删除的 legacy 测试 `SendMessage` 调用；`Assets/Scripts` 内 `SendMessage` 为 0，`GameBootstrapper.cs:392` 是正常 Unity 消息。
- 最终实测 **8/8 通过**；旧「按 legacy UI 编写、正在迁移」记录已作废。
- 新增 UI 公开 API 或改 `GameBootstrapper` 序列化字段必须同步本测试与场景，否则端到端覆盖失效。

## Links
- Parent: INDEX.md
