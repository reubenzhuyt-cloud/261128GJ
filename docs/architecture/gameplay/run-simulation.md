# Run Simulation

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
拥有单趟远征模拟：进入、事件时间战斗、掉落与房间推进、Boss 门、撤离结算、段间成长。纯规则执行，不读写磁盘。

## 关键路径
- `261128GJ/Assets/Scripts/Gameplay/ExpeditionGame.cs` — `ExpeditionGame` 主类（与 DailyExpedition.cs 为同一 partial class）
- `261128GJ/Assets/Scripts/Core/PlayerProfile.cs` — 被修改的模型

## 核心符号
- `ExpeditionGame` (`ExpeditionGame.cs:7`) — 构造时接收 `PlayerProfile` + `ExpeditionRules`，首次发放初始装备。
- `Enter()` (`:32`)、`StartRun(int)` (`:39`)、`Advance(double)` (`:65`)、`AdvanceCombat(ref double)` (`:70`)、`Descend()` (`:186`)、`Extract()` (`:224`)、`Settle(string)` (`:231`)、`Acknowledge()` (`:243`) — 单趟生命周期；`Advance` 按事件时间推进，帧率不能改变命中顺序。
- `DefeatEnemy(RunState)` (`:131`)、`HealBeforeRoom()` (`:172`) — 掉落/房间推进与关卡前自动喝药。
- `Equip(string)` (`:202`)、`Unequip(string)` (`:211`)、`CanBuy(Purchase)` (`:250`)、`Upgrade(string)` (`:256`)、`Build(string)` (`:271`) — 段间成长，受 `run`/`result` 非空门禁。
- `Feedback` / `Enemy` — UI 读取的展示字符串（由 UI 层绑定）。

## 依赖关系
- 上游: core/domain-types.md（`PlayerProfile`）、core/rules-model.md（`ExpeditionRules`）。
- 下游: gameplay/DailyLoop（同一 partial class 扩展），ui/P1Expedition、ui/P2Character、bootstrap/CompositionRoot、tests/EditMode、tests/PlayMode。

## 数据与配置
- 全部数值来自 `ExpeditionRules`，由 bootstrap 层经 data/item-catalog.md 构造后注入。
- 持久化由 gameplay/ProfileStore 负责，由 bootstrap 层驱动；本模块不碰文件。

## 已知约束 / 坑
- `Advance` 拒绝非正/无限 seconds；层深上限 100000。
- 同时命中的歧义按事件时间解决，不按调用帧时序。
- 段间成长操作在 `run` 或 `result` 存在时被拒绝。
- 本模块从 `Assets/Game/Scripts/Expedition/` 迁到 `Assets/Scripts/Gameplay/`，最终状态 0 error / 0 warning；原 `:36`、`:118`、`:135`、`:192` 的硬编码常量已抽到 JSON `daily.combat`（起始补给与伤害刻度），公式统一委托 `ExpeditionMath`。
- `ExpeditionMath` 保持纯函数，`CritMultiplier`/`WholeDamage` 的 `percentScale`/`minimum` 由调用方传规则值，不要在这些函数里写死数值。

## Links
- Parent: INDEX.md
