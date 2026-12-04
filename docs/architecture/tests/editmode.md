# EditMode Tests

> last-verified: 工作区 @ 2026-12-04

## 职责范围
对纯 C# 核心、日循环策略、物品目录完整性、分页手势与检视转台做无场景快速覆盖。不加载场景；模型直接用临时目录构造。

## 关键路径
- `261128GJ/Assets/Tests/EditMode/ExpeditionFlowTests.cs`
- `261128GJ/Assets/Tests/EditMode/ExpeditionNavigationTests.cs`
- `261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs`
- `261128GJ/Assets/Tests/EditMode/ExpeditionPagerReentryTests.cs`
- `261128GJ/Assets/Tests/EditMode/ExpeditionPageTransitionTests.cs`
- `261128GJ/Assets/Tests/EditMode/ItemCatalogIntegrityTests.cs`
- `261128GJ/Assets/Tests/EditMode/UpgradeGridLayoutTests.cs`
- `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`
- `261128GJ/Assets/Tests/EditMode/CombatEventStreamTests.cs`、`GameLogTests.cs`、`HpBarMathTests.cs`、`StageProgressViewTests.cs`、`BattleStageViewTests.cs`、`PagePagerMathTests.cs`、`StorageGridMathTests.cs`、`FloatingTextMathTests.cs`、`FloatingTextCurveTests.cs`、`DropDownMathTests.cs`、`StageTransitionMathTests.cs`、`DecisionForecastTests.cs`、`DrawerMathTests.cs`、`CoinWalletTests.cs`、`AudioMathTests.cs`、`AudioLibraryTests.cs`、`BgmDirectorTests.cs`、`CombatSfxMapTests.cs`、`MonsterPoolMathTests.cs`、`PotionEventTests.cs`
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef`（名称沿用旧值，已含 `Expedition.Bootstrap` 引用）

## 核心符号
- `Expedition.Navigation.EditModeTests` asmdef (`Expedition.Navigation.EditModeTests.asmdef:3`) — `includePlatforms: ["Editor"]`，引用 Core/Data/Gameplay/UI/**Expedition.Editor**/Unity.ugui（`Expedition.Editor` 引用已在 HEAD）。
- 存档/恢复 (`ExpeditionFlowTests.cs`) — `RestoresTimersHealthAndBagAcrossInterruptedWrite`、`InvalidSavePreservesOriginal`、`RecoveryKeepsDamagedFileAndRestoresValidatedBackup`。
- 战斗确定性/结算/成长 (`ExpeditionFlowTests.cs`) — 事件时间分区、Boss 奖励、双撤离不双记、成长单次购买、设施材料等。
- 正式日循环 — `FormalPolicyAffectsTheCurrentRunAtItsNextDecision`、`CutoffTransfersOnlyStagedRewardsAndCannotCreditTwice`、`CatchUpUsesTheSameResultsAsOnlineTicksAndSkipsPreviousDays`。
- 分页手势 (`ExpeditionNavigationTests.cs`、`ExpeditionPagerGestureTests.cs`、`ExpeditionPagerReentryTests.cs`、`ExpeditionPageTransitionTests.cs`) — 轴裁决、三页钳制、`PageChanged` 单次派发、连续手势重入、页面过渡 alpha、守卫不抛异常、源码级断言 `NoRuntimeScriptTouchesTheLegacyInputClass`。
- 物品目录 (`ItemCatalogIntegrityTests.cs`) — 目录项数、图标绑定、`EveryThumbPngIsUsedByExactlyOneItem`（含一图多绑检测）。
- 升级网格 (`UpgradeGridLayoutTests.cs`) — 行数公式、不重叠、零宽挂起。
- 检视转台 (`IconInspectorTests.cs`) — 16 项：软钳制四点、俯仰独立限值、`followFactor`、`EaseOutBack` 0.5s 归正、拖动中取消归正、缺 pivot 自禁用不抛。
- 战斗事件流 / 日志 / 血条 / 进度块 — `CombatEventStreamTests`/`GameLogTests`/`HpBarMathTests`/`StageProgressViewTests`，含 `RepeatedApplyWithSameLookIsNoOp`、`RepeatedApplyDuringTransitionDoesNotRestartIt`、`VisualFieldChangeStillRefreshes` 幂等回归。
- 纯函数/系统测试 — `PagePagerMathTests`、`StorageGridMathTests`、`FloatingTextMathTests`/`FloatingTextCurveTests`/`DropDownMathTests`、`StageTransitionMathTests`、`DecisionForecastTests`/`DrawerMathTests`、`CoinWalletTests`、`AudioMathTests`/`BgmDirectorTests`/`CombatSfxMapTests`/`AudioLibraryTests`。
- 怪物池与喝药节拍（HEAD 新增）— `MonsterPoolMathTests` 断言 `MonsterPoolMath.Pick` 同种子可复现 / 下标不重复 / 非法参数返回空；`PotionEventTests` 断言 `PotionUsed` 由 `HealBeforeRoom` 每瓶一发且 `HeroHp` 为喝药后值（见 gameplay/combat-events.md）。
- `ExpeditionFlowTests` 的 `FormalPolicyAffectsTheCurrentRunAtItsNextDecision`/`CutoffTransfersOnlyStagedRewardsAndCannotCreditTwice` 已改写为实物物品（mushroom）语义并追加「warehouse/inventory 不含 coin」断言。

## 依赖关系
- 上游: core/*、data/*、gameplay/*、ui/navigation.md、ui/sheets.md、ui/p2-character.md。
- 下游: 无。

## 数据与配置
- `[SetUp]`/`[TearDown]` 建删临时存档目录；规则 JSON 从 `261128GJ/Assets/Data/Rules/ExpeditionRules.json` 读取。

## 已知约束 / 坑
- 这些测试不碰场景；需要场景的覆盖放 PlayMode。
- `ExtractionRequiresBossGate` 按房间数参数化；改变房间配置要同步 `ExpeditionRules.Parse` 与测试。
- 当前基线（主工作区实机，2026-12-04）实测 **546/546**、0 compile error / 0 warning；新增 `DropDownViewTests`（池化图标清空）与 `PotionEventTests` 已纳入。更早的基线记录（含旧镜像工程计数）已作废。
- 验证入口：编译 / EditMode / PlayMode / 截图全部在主工作区 `261128GJ/` 实机跑，由 unitymaster 通过 Unity Editor MCP 在打开的工程上执行；主工程 Editor 打开时不跑 batchmode。
- `BgmDirector.cs` 的 `using Random = System.Random;` 是编译修复；删掉会触发 CS0104 阻塞全工程（含本程序集）。
- 测试 asmdef 名称沿用旧值但引用已更新；不要因为它叫 `Navigation` 就以为仍在测 `PageNavigator`。
- `Expedition.Editor` 引用（`asmdef:3`）由帧动画 Library/Clip 资产填充工具引入，改动该工具时不要顺手删这条引用。

## Links
- Parent: INDEX.md