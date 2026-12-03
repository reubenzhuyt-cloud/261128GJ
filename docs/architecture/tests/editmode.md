# EditMode Tests

> last-verified: 工作区(未提交) @ 2026-12-03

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
- `261128GJ/Assets/Tests/EditMode/CombatEventStreamTests.cs`、`GameLogTests.cs`、`HpBarMathTests.cs`、`StageProgressViewTests.cs`（工作区未提交）
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef`（名称沿用旧值）

## 核心符号
- `Expedition.Navigation.EditModeTests` asmdef (`Expedition.Navigation.EditModeTests.asmdef:3`) — `includePlatforms: ["Editor"]`，引用 Core/Data/Gameplay/UI/**Expedition.Editor**/Unity.ugui（工作区新增 `Expedition.Editor` 引用）。
- 存档/恢复 (`ExpeditionFlowTests.cs`) — `RestoresTimersHealthAndBagAcrossInterruptedWrite`、`InvalidSavePreservesOriginal`、`RecoveryKeepsDamagedFileAndRestoresValidatedBackup`。
- 战斗确定性/结算/成长 (`ExpeditionFlowTests.cs`) — 事件时间分区、Boss 奖励、双撤离不双记、成长单次购买、设施材料等。
- 正式日循环 — `FormalPolicyAffectsTheCurrentRunAtItsNextDecision`、`CutoffTransfersOnlyStagedRewardsAndCannotCreditTwice`、`CatchUpUsesTheSameResultsAsOnlineTicksAndSkipsPreviousDays`。
- 分页手势 (`ExpeditionNavigationTests.cs`、`ExpeditionPagerGestureTests.cs`、`ExpeditionPagerReentryTests.cs`、`ExpeditionPageTransitionTests.cs`) — 轴裁决、三页钳制、`PageChanged` 单次派发、连续手势重入、页面过渡 alpha、守卫不抛异常、源码级断言 `NoRuntimeScriptTouchesTheLegacyInputClass`。
- 物品目录 (`ItemCatalogIntegrityTests.cs`) — 目录项数、图标绑定、`EveryThumbPngIsUsedByExactlyOneItem`（含一图多绑检测）。
- 升级网格 (`UpgradeGridLayoutTests.cs`) — 行数公式、不重叠、零宽挂起。
- 检视转台 (`IconInspectorTests.cs`) — 16 项：软钳制四点、俯仰独立限值、`followFactor`、`EaseOutBack` 0.5s 归正、拖动中取消归正、缺 pivot 自禁用不抛。
- 战斗事件流 / 日志 / 血条 / 进度块（工作区未提交）— `CombatEventStreamTests`/`GameLogTests`/`HpBarMathTests`/`StageProgressViewTests`；镜像工程实测 EditMode 254/254 通过（基线 197，新增 57）。

## 依赖关系
- 上游: core/*、data/*、gameplay/*、ui/navigation.md、ui/sheets.md、ui/p2-character.md。
- 下游: 无。

## 数据与配置
- `[SetUp]`/`[TearDown]` 建删临时存档目录；规则 JSON 从 `261128GJ/Assets/Data/Rules/ExpeditionRules.json` 读取。

## 已知约束 / 坑
- 这些测试不碰场景；需要场景的覆盖放 PlayMode。
- `ExtractionRequiresBossGate` 按房间数参数化；改变房间配置要同步 `ExpeditionRules.Parse` 与测试。
- 上次已提交版本实测 98/98；工作区镜像工程实测 254/254（新增 57 项），0 compile error。两者差距来自同期并行改动，以镜像实测为当前口径，Unity 原工程未跑。
- 测试 asmdef 名称沿用旧值但引用已更新；不要因为它叫 `Navigation` 就以为仍在测 `PageNavigator`。
- `Expedition.Editor` 引用（`asmdef:3`）由帧动画 Library/Clip 资产填充工具引入，改动该工具时不要顺手删这条引用。

## Links
- Parent: INDEX.md