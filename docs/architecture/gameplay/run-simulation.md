# Run Simulation

> last-verified: 工作区 @ 2026-12-04

## 职责范围
拥有单趟远征模拟：进入、事件时间战斗、掉落与房间推进、Boss 门、撤离结算、段间成长；并发出战斗事件流（定义见 gameplay/combat-events.md）。纯规则执行，不读写磁盘。

## 关键路径
- `261128GJ/Assets/Scripts/Gameplay/ExpeditionGame.cs` — `ExpeditionGame` 主类（与 DailyExpedition.cs 为同一 partial class）
- `261128GJ/Assets/Scripts/Core/PlayerProfile.cs` — 被修改的模型（含 `expeditionCount`、`DeriveSeed`）
- `261128GJ/Assets/Tests/EditMode/ExpeditionFlowTests.cs` — 战斗/结算/成长断言

## 核心符号
- `ExpeditionGame` (`ExpeditionGame.cs:9`) — 构造时接收 `PlayerProfile` + `ExpeditionRules`，首次发放初始装备。
- `Enter()` (`:109`)/`StartRun(int)` (`:116`)、`Advance(double)` (`:150`)、`AdvanceCombat(ref double)` (`:155`)、`Descend()` (`:317`)、`Extract()` (`:371`)、`Settle(string)` (`:378`)、`Acknowledge()` (`:392`) — 单趟生命周期；`StartRun` 对 `Profile.expeditionCount++`，`HealBeforeRoom()` (`:299`) 在房间推进时调用。`Advance` 按事件时间推进，帧率不能改变命中顺序。
- `DefeatEnemy(RunState)` (`ExpeditionGame.cs:240`) — 击杀即 `Profile.AddCoins(coins)` (`:254`，正式/教程两分支都不再写 bag)；`EnemyKilled.Detail` 仍保留 `coin×N`（跳字链路消费）。正式局掉落门控（既有 `chance` 公式，`:247`–`:250`）通过后调 `RollDropId(run, Enemy.drop)` (`:260`，定义在 `DailyExpedition.cs:477`) 按房间深度池抽 id；`EnemyKilled` 事件仍在 `run.enemyIndex` 推进 (`:280`) 之前发出 (`:278`)，顺序未变。
- 只读展示属性 (`ExpeditionGame.cs:333`–`:344`)：`EnemyIndex`/`EnemyCount`/`EnemyHp`/`EnemyMaxHp`（转发既有 `EnemyMaxHealth`）/`HeroHp`/`HeroMaxHp`/`RoomIndex`/`RoomCount`/`RoomName`/`AttackInterval`（`1/CombatSpeed`，`<=0` 回退 `1f`）/`AtGate` (`:343`)/`ExpeditionCount` (`:344`)。
- 战斗事件发出：`Emit(...)` (`:40`)、`CopyCombatEventsAfter(long, List<CombatEvent>)` (`:29`)、`MaxCombatEvents = 256` (`:12`)、共享 xorshift `NextRandom(ref uint)` (`:230`)；九类事件见 gameplay/combat-events.md。
- `Equip(string)` (`:349`)/`Unequip(string)` (`:358`)/`CanBuy(Purchase)` (`:399`)/`Upgrade(string)` (`:405`)/`Build(string)` (`:420`) — 段间成长，受 `run`/`result` 非空门禁。
- `Feedback` / `Enemy` — UI 读取的展示字符串（由 UI 层绑定）。
- `PlayerProfile.DeriveSeed(RunState)` (`PlayerProfile.cs:103`) — `run.random == 0` 时确定性重播种，FNV-1a + depth/room/enemyIndex，`|1u` 保证非零；不再用 `Guid.NewGuid()`（破坏跨进程确定性）。

## 依赖关系
- 上游: core/domain-types.md（`PlayerProfile`）、core/rules-model.md（`ExpeditionRules`/`ExpeditionMath`）；gameplay/combat-events.md（事件产出）。
- 下游: gameplay/DailyLoop（同一 partial class 扩展）、gameplay/ProfileStore、ui/p1-expedition.md、ui/world.md、bootstrap/CompositionRoot、tests/editmode.md、tests/PlayMode。

## 数据与配置
- 全部数值来自 `ExpeditionRules`，由 bootstrap 层经 data/item-catalog.md 构造后注入；正式模式玩家输出用比率减伤 `Day.attack * defenseConstant/(Enemy.defense+defenseConstant) * CritMultiplier` 并传 `minDamage` 给 `WholeDamage`。
- 持久化由 gameplay/ProfileStore 负责，由 bootstrap 层驱动；本模块不碰文件。

## 已知约束 / 坑
- **Sum 模型**：怪物承伤 = 存活怪数 × 单只伤害共用一个 1s 时钟。`AdvanceCombat` 的 `untilEnemy <= 0` 分支保留单一标量（存档结构不变），按 `alive = Enemy.count - run.enemyIndex` 结算；`alive <= 0` 跳过伤害但仍重置 `untilEnemy = 1`（`ExpeditionGame.cs:191`–`:213`）。每怪独立攻击但共享时钟，故「同房击杀后重置计时器」由 `DefeatEnemy` 末尾无条件 `Spawn()`（设 `untilEnemy = 1`）覆盖，不要再加重复赋值。
- `AliveCount` 在 `EnemyAttacked` 事件里给出参与结算的存活数，`Damage` 是合计伤害，UI 不可当单只伤害处理。
- **事件顺序硬约束**：致命击先 `HeroAttacked{Killed=true,TargetIndex=死掉的下标}` 再 `DefeatEnemy` 推进游标（`ExpeditionGame.cs:182`–`:186`）；`EnemyKilled` 也在游标推进前发出（`:278` 早于 `:280`）。顺序反了会让 Hit 打在新目标上（历史缺陷）。加权掉落池只替换 `coin` 之后的 `itemId` 来源，不改变任何事件发出顺序。
- 掉落池回退：`RollDropId` (`DailyExpedition.cs:477`) 只在正式局、门控通过后按 `run.room` 查 `daily.drop.pools`；`pools == null` / 空组 / 非法下标都回退 `Enemy.drop`。游标 `ExpeditionDay.dropRandom` 由 `SeedDailyStreams` (`DailyExpedition.cs:232`) 统一播种，在线与补算同结果，教程局不走池。
- `attackSpeed = 3` 时 `1/3` 无法二进制精确表示，`untilPlayer` 有 1 ULP 级残留差；与改动无关，分帧一致性比对用 1e-9 容差。
- `Advance` 拒绝非正/无限 seconds；层深上限 100000。同时命中的歧义按事件时间解决，不按调用帧时序。段间成长操作在 `run`/`result` 存在时被拒绝。
- 本模块从 `Assets/Game/Scripts/Expedition/` 迁到 `Assets/Scripts/Gameplay/`，原硬编码常量已抽到 JSON `daily.combat`；`ExpeditionMath` 保持纯函数，`CritMultiplier`/`WholeDamage` 的 `percentScale`/`minimum` 由调用方传规则值，不要写死。

## Links
- Parent: INDEX.md
