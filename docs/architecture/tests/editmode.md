# EditMode Tests

> last-verified: be64573 @ 2026-12-01

## 职责范围
Fast, headless coverage of the pure C# core and the navigation math. No scene is loaded; the tests construct `PlayerProfile` / `ExpeditionGame` / `ProfileStore` directly against a temp directory.

## 关键路径
- `261128GJ/Assets/Tests/EditMode/ExpeditionFlowTests.cs` — 193 lines, 13 tests
- `261128GJ/Assets/Tests/EditMode/ExpeditionNavigationTests.cs` — 53 lines, 3 tests
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef` — `includePlatforms: ["Editor"]`, references `Expedition.Navigation`, `Expedition.Core`, `Unity.ugui`

## 核心符号
- Saved 存档 / 恢复: `RestoresTimersHealthAndBagAcrossInterruptedWrite`, `InvalidSavePreservesOriginal`, `RecoveryKeepsDamagedFileAndRestoresValidatedBackup` — exercise `ProfileStore` atomic write, `.corrupt` quarantine and `.bak` restore.
- 战斗确定性: `TickPartitionAndReloadReproduceCombat`, `FirstAttackWaitsAndNextEnemyStartsWithFreshTimer`, `EntireFloorEndsOnceWithBossReward` — the xorshift event clock must be frame-rate independent.
- 结算规则: `DoubleExtractionNeverCreditsTwice`, `DefeatDiscardsOnlyExpeditionItems`, `ExtractionRequiresBossGate` (parameterized over rooms).
- 成长: `GrowthChecksCostsAndPersistsOnlyOnePurchase`, `ConfiguredFacilityUsesLongTermMaterialsAndPersists`.
- 校验: `InvalidRoomConfigurationHasReadableError` — a bad JSON must surface a readable Chinese message.
- Navigation (`ExpeditionNavigationTests.cs`): `SwipeDirectionUsesCanvasDistance`, `PageSelectionStaysWithinBounds`, `PortraitPanelFitsWithinSafeArea` — pure math, no scene.

## 依赖关系
- 上游: expedition/* and ui/Paging, ui/Visuals (pure helpers only).
- 下游: none.

## 数据与配置
- `[SetUp]`/`[TearDown]` create and delete a temp save directory; `ExpeditionRules` is parsed from the real `Assets/Game/Data/ExpeditionRules.json`.

## 已知约束 / 坑
- These tests never touch the scene — if a change needs the scene, cover it in PlayMode instead.
- `ExtractionRequiresBossGate` is parameterized; adding a room count requires updating it alongside `ExpeditionRules.Parse`.

## Links
- Parent: INDEX.md
