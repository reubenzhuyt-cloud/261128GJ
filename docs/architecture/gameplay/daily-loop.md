# Daily Loop

> last-verified: f5b892f @ 2026-12-02

## 职责范围
拥有教程后的正式远征日循环：按本地时间 08:00–18:00 推进、同日离线补算、策略预设与整趟结算。不负责场景展示，不直接读写存档。

## 关键路径
- `261128GJ/Assets/Scripts/Gameplay/DailyExpedition.cs` — `ExpeditionGame` 的正式模式 partial
- `261128GJ/Assets/Scripts/Core/DailyExpeditionState.cs`、`DailyExpeditionRules.cs` — DTO
- `261128GJ/Assets/Data/Rules/ExpeditionRules.json`（`daily` 段）— 日循环配置

## 核心符号
- `ExpeditionGame` partial (`DailyExpedition.cs:10`) — `IsFormal` / `CanPrepare` 判定与日视图属性。
- `FinishTutorial(DateTimeOffset)` (`:42`) — 教程结束进入正式模式；旧档补发新手短剑 `g9`。
- `FinishTutorialRun()` (`:54`)、`SetPotionLoad(int)` (`:92`)、`BuyPotion()` (`:99`)、`Sell(string)` (`:107`) — 教程收尾与补给/出售。
- `ChangePreset(int, DateTimeOffset)` (`:61`)、`ChangePolicy(...)` (`:75`) — 下一趟策略与边界检查。
- `AdvanceDaily(DateTimeOffset)` (`:131`) — 在线与补算共用的主入口；`BeginDay(int)` (`:190`)、`StartFormalRun()` (`:246`)、`ReturnHome(long)` (`:254`)、`RecordRun(...)` (`:268`)。
- `LoseGear()` (`:284`)、`ReplaceLostGear(string)` (`:317`)、`FloorDifficulty(int)` (`:352`)、`ExpectedDrop(...)` (`:365`)、`ApplySecondaryDrops(...)` (`:372`)、`PickupValue(...)` (`:414`) — 损失、难度与掉落口径。
- `ClockWentBack(DateTimeOffset)` (`:40`) — 时间回退检测；18:00 归途截止在 `AdvanceDaily` 内处理。

## 依赖关系
- 上游: core/domain-types.md、core/rules-model.md、gameplay/RunSimulation、data/RulesJson。
- 下游: ui/P1Expedition、ui/P2Character（策略/战报控件）、bootstrap/CompositionRoot、tests/EditMode、tests/PlayMode。

## 数据与配置
- 容量、补给上限、层段成长、怪物池、次级掉落与 A/B/C 预设在 `ExpeditionRules.json` 的 `daily` 段。
- 设计口径来自 `docs/Expedition Anew(明日远征)-261128GJ-v2.md` §2.3、§3.1.5、§3.2.4。

## 已知约束 / 坑
- 在线与补算必须共用同一战斗/结算路径，任何分叉会破坏在线-离线一致性。
- `AdvanceDaily` 必须与 `ExpeditionGame.Advance` 配合；单独调用不会推进当前趟战斗。
- delta「正式远征日循环和离线结算」已并入：三容器、有限补给、战报、装备损失、次日整备快照、旧档武器槽迁移、18:00 归途截止。当前 35/35 EditMode 通过；PlayMode 正按新 UI 迁移，尚未通过。
- 设计稿把撤离判定唯一固定在关卡之间（X-5 Boss 结算后），`ForceRetreatBeforeBoss` 已删除改用 `HpRetreatThreshold`；代码当前使用预设字段 `healthLine`，与设计稿字段名的对齐**未验证**。
- 已知债务：平衡常量仍硬编码在本文件（`:75`、`:76`、`:192`、`:203`、`:243`、`:336`–`:341`、`:359`–`:362`、`:386`、`:419`），应移入 `ExpeditionRules.json`（见 repo/layout.md「已知债务」）。
- 模块已迁到 `Assets/Scripts/Gameplay/`，审计确认编译 0 error；上述锚点已按当前源码校正。

## Links
- Parent: INDEX.md
