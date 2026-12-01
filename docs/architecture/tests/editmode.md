# EditMode Tests

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
对纯 C# 核心、日循环策略与新分页手势做无场景快速覆盖。不加载场景；模型直接用临时目录构造。

## 关键路径
- `261128GJ/Assets/Tests/EditMode/ExpeditionFlowTests.cs`
- `261128GJ/Assets/Tests/EditMode/ExpeditionNavigationTests.cs`
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef`（名称沿用旧值，引用已更新）

## 核心符号
- `Expedition.Navigation.EditModeTests` asmdef (`Expedition.Navigation.EditModeTests.asmdef:2`) — `includePlatforms: ["Editor"]`，引用 Core/Data/Gameplay/UI/Unity.ugui。
- 存档/恢复 (`ExpeditionFlowTests.cs`) — `RestoresTimersHealthAndBagAcrossInterruptedWrite` (`:32`)、`InvalidSavePreservesOriginal` (`:48`)、`RecoveryKeepsDamagedFileAndRestoresValidatedBackup` (`:75`)。
- 战斗确定性 — `FirstAttackWaitsAndNextEnemyStartsWithFreshTimer` (`:56`)、`TickPartitionAndReloadReproduceCombat` (`:158`)、`EntireFloorEndsOnceWithBossReward` (`:178`)。
- 结算/成长 — `DoubleExtractionNeverCreditsTwice` (`:88`)、`DefeatDiscardsOnlyExpeditionItems` (`:106`)、`ExtractionRequiresBossGate` (`:120`)、`GrowthChecksCostsAndPersistsOnlyOnePurchase` (`:127`)、`ConfiguredFacilityUsesLongTermMaterialsAndPersists` (`:146`)、`InvalidRoomConfigurationHasReadableError` (`:172`)。
- 正式日循环（新增覆盖）— `FormalPolicyAffectsTheCurrentRunAtItsNextDecision` (`:198`)、`CutoffTransfersOnlyStagedRewardsAndCannotCreditTwice` (`:218`)、`CatchUpUsesTheSameResultsAsOnlineTicksAndSkipsPreviousDays` (`:241`)。
- 分页手势 (`ExpeditionNavigationTests.cs`) — `IsHorizontalGestureArbitratesAxisAtThresholds` (`:24`，12px / 1.4 含压线与压线失败)、`GoToClampsToThreePages` (`:45`，0..2 钳制)、`ConsecutiveGoToRequestsReportEachChangeOnce` (`:68`，`PageChanged` 只在真换页时派发)；全部 `AddComponent` 直跑，不依赖场景。
- 旧符号 `SwipeDirectionUsesCanvasDistance` / `PageSelectionStaysWithinBounds` / `PortraitPanelFitsWithinSafeArea` 已随 legacy UI 删除。

## 依赖关系
- 上游: core/*、data/*、gameplay/*、ui/Navigation（PagePager）。
- 下游: 无。

## 数据与配置
- `[SetUp]`/`[TearDown]` 建删临时存档目录；规则 JSON 从 `261128GJ/Assets/Data/Rules/ExpeditionRules.json` 读取。

## 已知约束 / 坑
- 这些测试不碰场景；需要场景的覆盖放 PlayMode。
- `ExtractionRequiresBossGate` 按房间数参数化；改变房间配置要同步 `ExpeditionRules.Parse` 与测试。
- 最终实测 **41/41 通过**，0 compile error / 0 warning；旧 35/35 结果已被取代。
- 测试 asmdef 名称沿用旧值但引用已更新；不要因为它叫 `Navigation` 就以为仍在测 `PageNavigator`。

## Links
- Parent: INDEX.md
