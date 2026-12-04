# Combat Events

> last-verified: c3cfc57 @ 2026-12-04

## 职责范围
拥有单趟模拟向外发出的战斗事件流：`CombatEvent`/`CombatEventType` 定义、单调递增序号与增量读取。UI 只消费这些事件驱动一次性表现，不再靠快照 diff 猜发生了什么。不负责规则计算本身（见 gameplay/run-simulation.md），不负责表现（见 ui/world.md）。

## 关键路径
- `261128GJ/Assets/Scripts/Gameplay/CombatEvent.cs` — 事件类型枚举与只读事件结构
- `261128GJ/Assets/Scripts/Gameplay/ExpeditionGame.cs` — `Emit`、`CopyCombatEventsAfter` 与九类事件的发出点
- `261128GJ/Assets/Tests/EditMode/CombatEventStreamTests.cs`、`PotionEventTests.cs` — 事件流与喝药节拍断言

## 核心符号
- `CombatEventType` (`CombatEvent.cs:8`) — 十类：`RunStarted`(`:11`)、`EncounterStarted`(`:14`)、`HeroAttacked`(`:17`)、`EnemyAttacked`(`:20`)、`EnemyKilled`(`:23`)、`RoomCleared`(`:26`)、`Descended`(`:29`)、`AtGate`(`:32`)、`Settled`(`:35`)、`PotionUsed = 9` (`:41`，房间间自动回血每消耗一瓶发一次，`Damage`=回血量，`HeroHp`=喝药后值；不存在手动使用药水入口)。
- `CombatEvent` (`CombatEvent.cs:48`) — 不可变 `readonly struct`，字段 `Sequence` (`:50`)/`HeroHp` (`:66`) 等；构造私有 (`:77`)，`internal static Create` (`:100`) 仅供 Gameplay 使用。
- `MaxCombatEvents = 256` (`ExpeditionGame.cs:12`) — 环形队列上限，超出丢弃最旧一条（`:54`）。
- `ExpeditionGame.CopyCombatEventsAfter(long, List<CombatEvent>)` (`ExpeditionGame.cs:29`) — 按游标增量读取；`HasCombatEventsAfter` (`:37`) 判空。
- `ExpeditionGame.Emit(...)` (`ExpeditionGame.cs:40`) — 唯一产出入口；`HealBeforeRoom` 在血量变化后发 `PotionUsed` (`:313`)，`DescendAtGate` 先 `Descended` (`:326`) 再 `HealBeforeRoom()` (`:327`)。`BuyPotion`/`SetPotionLoad` (`DailyExpedition.cs:98`/`:91`) 只购买/设置携带量；`CombatSfxMap` 给 `PotionUsed` 显式映射 `(null,null)` (`CombatSfxMap.cs:31`)。

## 依赖关系
- 上游: core/domain-types.md（`PlayerProfile`/`RunState`）、core/rules-model.md；data/game-log.md（发事件时同步打 Combat 日志）。
- 下游: ui/world.md（`BattleStageView.Consume`）、bootstrap/composition-root.md（`consumedCombatSequence` 游标）、tests/editmode.md。

## 数据与配置
- 事件序号仅在单次 `ExpeditionGame` 生命周期内单调递增；清档重建会归零（Bootstrap 同步清 `consumedCombatSequence`）。
- 事件载血量/房号/层号绝对值，UI 无需再回读模型。

## 已知约束 / 坑
- **顺序保证**：`HeroAttacked{Killed=true, TargetIndex=死掉的下标}` 在 `DefeatEnemy` 之前发出（`ExpeditionGame.cs:182`–`:184`）；`EnemyKilled` 在 `run.enemyIndex` 推进之前发出（`:275` 早于 `:277`）。因此 `TargetIndex` 恒为死掉那只，`HeroAttacked.TargetIndex` 直接等于槽位号。把发出顺序挪到游标推进之后会让 Hit 打在新目标上——这正是 Bootstrap 旧快照 diff 实现（`GameBootstrapper.cs` 历史版本，曾位于 `:407` 附近）的缺陷。
- `PotionUsed` **复用 `CombatEvent.Damage` (`CombatEvent.cs:56`) 字段存回血量**，不是伤害；`HeroHp` 是喝药后值（`CombatEvent.cs:39`）。新增消费分支时不要按字段名推断语义，`CombatSfxMap` 给它显式 `(null,null)`。
- `EnemyAttacked` 的 `AliveCount` 被 UI 当作「从 `TargetIndex` 起连续存活」推断（`BattleStageView.PlayLiveSlotsAttack` `BattleStageView.cs:983`–`:995`，语义见 `:989`）；改成非连续击杀（跳号死亡）必须补 `AliveMask` 或等价字段，否则攻击动画播到错误槽位。
- 每房最多 3 只怪、槽位 i 对应房间内下标 i，UI 才能 1:1 映射；改房间怪物数上限必须同步 `BattleStageView.MaxSlots`。
- `EnemyAttacked` 的 `Damage` 是房间内所有存活怪在同一 1s 时钟节拍的**合计**（Sum 模型，见 gameplay/run-simulation.md），`AliveCount` 给出参与结算的存活数；不要把它当成单只伤害。
- 快照是最终态、不携带因果，只用于首帧/重连对齐；一次性动画只能来自事件流。混用两条通道会重复或漏播表现。
- 队列上限 256 且消费方按序号游标读取；游标落后超过 256 条会漏事件，表现为动画缺失但不会报错。

## Links
- Parent: INDEX.md
