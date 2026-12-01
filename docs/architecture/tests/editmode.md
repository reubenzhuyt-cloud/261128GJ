# EditMode Tests

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
对纯 C# 核心与导航数学做无场景快速覆盖。不加载场景；模型直接用临时目录构造。

## 关键路径
- `261128GJ/Assets/Tests/EditMode/ExpeditionFlowTests.cs`
- `261128GJ/Assets/Tests/EditMode/ExpeditionNavigationTests.cs`
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef`

## 核心符号
- `Expedition.Navigation.EditModeTests` asmdef (`Expedition.Navigation.EditModeTests.asmdef:2`) — `includePlatforms: ["Editor"]`，引用 `Expedition.Navigation`、`Expedition.Core`、`Unity.ugui`。
- 存档/恢复用例 (`ExpeditionFlowTests.cs`) — `RestoresTimersHealthAndBagAcrossInterruptedWrite`、`InvalidSavePreservesOriginal`、`RecoveryKeepsDamagedFileAndRestoresValidatedBackup`。
- 战斗确定性 — `TickPartitionAndReloadReproduceCombat`、`FirstAttackWaitsAndNextEnemyStartsWithFreshTimer`、`EntireFloorEndsOnceWithBossReward`。
- 结算规则 — `DoubleExtractionNeverCreditsTwice`、`DefeatDiscardsOnlyExpeditionItems`、`ExtractionRequiresBossGate`。
- 成长与校验 — `GrowthChecksCostsAndPersistsOnlyOnePurchase`、`ConfiguredFacilityUsesLongTermMaterialsAndPersists`、`InvalidRoomConfigurationHasReadableError`。
- 导航数学 (`ExpeditionNavigationTests.cs`) — `SwipeDirectionUsesCanvasDistance`、`PageSelectionStaysWithinBounds`、`PortraitPanelFitsWithinSafeArea`。

## 依赖关系
- 上游: core/*、data/*、gameplay/*、ui/Navigation、ui/Visuals（纯辅助）。
- 下游: 无。

## 数据与配置
- `[SetUp]`/`[TearDown]` 建删临时存档目录；规则 JSON 从 `261128GJ/Assets/Data/Rules/ExpeditionRules.json` 读取。

## 已知约束 / 坑
- 这些测试不碰场景；需要场景的覆盖放 PlayMode。
- `ExtractionRequiresBossGate` 按房间数参数化；改变房间配置要同步 `ExpeditionRules.Parse` 与测试。
- delta #2 与 #4 报告的 32 / 35 项通过均是迁移前结果；目录搬迁与 asmdef 拆分后**必须重跑**，本页未记录新的验证。
- 测试 asmdef 名称仍为 `Expedition.Navigation.*Tests`，拆层后需按目标程序集重命名引用，否则编译失败。

## Links
- Parent: INDEX.md
