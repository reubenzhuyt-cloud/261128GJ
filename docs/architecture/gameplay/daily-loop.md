# Daily Loop

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
拥有教程后的正式远征日循环：按本地时间 08:00–18:00 推进、同日离线补算、策略预设与整趟结算。不负责场景展示，不直接读写存档。

## 关键路径
- `261128GJ/Assets/Scripts/Gameplay/DailyExpedition.cs` — `ExpeditionGame` 的正式模式 partial
- `261128GJ/Assets/Scripts/Core/DailyExpeditionState.cs`、`DailyExpeditionRules.cs` — DTO
- `261128GJ/Assets/Data/Rules/ExpeditionRules.json`（`daily` 段）— 日循环配置

## 核心符号
- `ExpeditionGame` partial (`DailyExpedition.cs:7`) — `IsFormal` / `CanPrepare` 判定与日视图属性。
- `FinishTutorial(DateTimeOffset)` (`:41`)、`FinishTutorialRun()` (`:53`) — 教程结束进入正式模式；旧档补发新手短剑 `g9`。
- `ChangePreset(int, DateTimeOffset)` (`:60`)、`ChangePolicy(...)` (`:72`)、`SetPotionLoad(int)` (`:87`)、`BuyPotion()` (`:94`)、`Sell(string)` (`:102`) — 当前趟/下一趟策略与补给。
- `AdvanceDaily(DateTimeOffset)` (`:130`) — 在线与补算共用的主入口；`BeginDay(int)` (`:189`)、`StartFormalRun()` (`:245`)、`ReturnHome(long)` (`:253`)、`RecordRun(...)` (`:267`)。
- `LoseGear()` (`:283`)、`ReplaceLostGear(string)` (`:316`)、`FloorDifficulty(int)` (`:351`)、`ExpectedDrop(...)` (`:379`)、`ApplySecondaryDrops(...)` (`:386`)、`PickupValue(...)` (`:428`) — 损失、难度与掉落口径。
- `ClockWentBack(DateTimeOffset)` (`:39`) — 时间回退检测；18:00 归途截止在 `AdvanceDaily` 内处理。

## 依赖关系
- 上游: core/domain-types.md、core/rules-model.md、gameplay/RunSimulation、data/RulesJson。
- 下游: ui/P1Expedition、ui/P2Character（策略/战报控件）、bootstrap/CompositionRoot、tests/EditMode、tests/PlayMode。

## 数据与配置
- 容量、补给上限、层段成长、怪物池、次级掉落与 A/B/C 预设在 `ExpeditionRules.json` 的 `daily` 段。
- 设计口径来自 `docs/Expedition Anew(明日远征)-261128GJ-v2.md` §2.3、§3.1.5、§3.2.4。

## 已知约束 / 坑
- 在线与补算必须共用同一战斗/结算路径，任何分叉会破坏在线-离线一致性。
- `AdvanceDaily` 必须与 `ExpeditionGame.Advance` 配合；单独调用不会推进当前趟战斗。
- delta「正式远征日循环和离线结算」已并入：三容器、有限补给、战报、装备损失、次日整备快照、旧档武器槽迁移、18:00 归途截止。其 35 项 EditMode / 7 项 PlayMode 通过是迁移前验证，迁移后**需重跑**。
- 设计稿把撤离判定唯一固定在关卡之间（X-5 Boss 结算后），`ForceRetreatBeforeBoss` 已删除改用 `HpRetreatThreshold`；代码当前使用预设字段 `healthLine`，与设计稿字段名的对齐**未验证**。
- 本模块从旧路径迁来，尚未首次编译验证。

## Links
- Parent: INDEX.md
