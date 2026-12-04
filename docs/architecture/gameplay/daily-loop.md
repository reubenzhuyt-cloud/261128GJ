# Daily Loop

> last-verified: 工作区 @ 2026-12-04

## 职责范围
拥有教程后的正式远征日循环：按本地时间 08:00–18:00 推进、同日离线补算、策略预设与整趟结算。不负责场景展示，不直接读写存档。

## 关键路径
- `261128GJ/Assets/Scripts/Gameplay/DailyExpedition.cs` — `ExpeditionGame` 的正式模式 partial
- `261128GJ/Assets/Scripts/Core/DailyExpeditionState.cs`、`DailyExpeditionRules.cs` — DTO
- `261128GJ/Assets/Data/Rules/ExpeditionRules.json`（`daily` 段）— 日循环配置

## 核心符号
- `ExpeditionGame` partial (`DailyExpedition.cs:9`) — `IsFormal` / `CanPrepare` 判定与日视图属性。
- `FinishTutorial(DateTimeOffset)` (`:41`) — 教程结束进入正式模式；旧档补发新手短剑 `g9`。
- `FinishTutorialRun()` (`:53`)、`SetPotionLoad(int)` (`:91`)、`BuyPotion()` (`:98`)、`Sell(string)` (`:106`) — 教程收尾与补给/出售。
- `ChangePreset(int, DateTimeOffset)` (`:60`)、`ChangePolicy(...)` (`:72`) — 下一趟策略与边界检查。
- `AdvanceDaily(DateTimeOffset)` (`:134`) — 在线与补算共用的主入口；门后 `:168` 调 `GateDecision`。`BeginDay(int)` (`:193`)、`StartFormalRun()` (`:266`)、`ReturnHome(long)` (`:274`)、`RecordRun(...)` (`:289`)。
- `LoseGear()` (`:308`)、`ReplaceLostGear(string)` (`:341`)、`FloorDifficulty(int)` (`:447`)、`ExpectedDrop(...)` (`:460`)、`ApplySecondaryDrops(...)` (`:490`)、`PickupValue(...)` (`:532`) — 损失、难度与掉落口径。
- `ClockWentBack(DateTimeOffset)` (`:39`) — 时间回退检测；18:00 归途截止在 `AdvanceDaily` 内处理。
- 只读决策预测：`RiskScore(run, preset)` (`:428`) 与 `Evaluate(DateTime) → DecisionForecast` (`:402`，不推进时间游标、不写 decision、不改 preset)；`DecisionMath.ContinueProbability = clamp01(0.5 + (threshold - risk) * probabilityGain)` (`Core/DecisionForecast.cs:40`，gain 来自 `daily.decision.probabilityGain=2.0`)。`Evaluate` 只读语义未随自动推进改动。
- 王国币：`BuyPotion`/`Sell` 读写 `Profile.coinBalance`，`BuyPotion` 用 `TrySpendCoins`，`Sell` 用 `AddCoins` (`DailyExpedition.cs:98`–`:106`)；`ReturnHome`/`RecordRun` 的搬运循环天然只含实物（币不在 bag/warehouse）。
- 加权掉落池：`RollDropId(RunState, string)` (`:477`) 在既有 `chance` 门控通过后按 `run.room` 取 `daily.drop.pools[room]`，用 `DropMath.Weights` / `DropMath.Pick` (`Core/DropMath.cs:49` / `:24`) 和 `Day.dropRandom` 抽 `itemId`；结果进入既有 `bag` / `Feedback` / `EnemyKilled.Detail` 链路。
- 自动推进：`GateDecision(RunState)` (`:381`) 在 `autoAdvance` 关闭时原样调 `RetreatReason` (`:353`)；开启时先判 `HardRetreatReason` (`:365`) 硬门槛，再用 `DecisionMath.ContinueProbability` 与 `Day.decisionRandom` 抽样交 `DecisionMath.ShouldContinue` (`Core/DecisionForecast.cs:48`) 决定下层或撤离。
- 统一播种：`SeedDailyStreams(ExpeditionDay)` (`:232`) 是 drop/decision 两条流的唯一播种点，输入 `date`/`baseAttack`/`bagCapacity`，仅补零值游标；`BeginDay` (`:215`)、`RollDropId` (`:484`)、`GateDecision` (`:391`) 都走它。

## 依赖关系
- 上游: core/domain-types.md、core/rules-model.md、gameplay/RunSimulation、data/RulesJson。
- 下游: ui/P1Expedition、ui/P2Character（策略/战报控件）、bootstrap/CompositionRoot、tests/EditMode、tests/PlayMode。

## 数据与配置
- 容量、补给上限、层段成长、怪物池、次级掉落与 A/B/C 预设在 `ExpeditionRules.json` 的 `daily` 段；`policy`/`combat`/`drop`/`rating`/`loot`/`decision`/`equipScore` 七分组（行号见 data/rules-json.md）。
- 抽取后的读取点：`ChangePolicy` 策略上下界读 `policy`；`UpdateCombatStats` 攻速上限读 `combat.attackSpeedCap`；`DescendAtGate` 深度上限读 `combat.depthLimit`；`DefeatEnemy` 掉落率读 `drop`；`RetreatReason` 与 `FloorDifficulty` 的除数/权重读 `rating`；`RememberMoment` 上限读 `loot.maxMoments`；`PickupValue` 偏好倍率读 `loot.preferenceMultiplier`；`Enter` 起始补给读 `combat.startSupply`。
- 新增分组：`drop.pools` (`ExpeditionRules.json:31`–`:41`) 为按房间深度的 5 组加权池；`decision.autoAdvance` (`:45`) 默认关闭，与 `probabilityGain` 同段；`equipScore` (`:46`) 为 P2 评分的六权重，供 `SnapshotMapper` 读取。
- 设计口径来自 `docs/Expedition Anew(明日远征)-261128GJ-v2.md` §2.3、§3.1.5、§3.2.4。

## 已知约束 / 坑
- `ChangePolicy(int,int,int,int,int,DateTimeOffset)` (`DailyExpedition.cs:72`) 目前**没有 UI 调用者**：P1 策略侧栏只读展示 `Evaluate` 的预测值，5 参数策略仍走存档/预设路径；新增界面按钮时不要假定 `ChangePolicy` 已被接线，改策略前先确认调用链。
- 在线与补算必须共用同一战斗/结算路径，任何分叉会破坏在线-离线一致性。掉落与决策都只能用 `ExpeditionDay` 的持久化游标，禁止 `run.random`（Guid 播种）、`UnityEngine.Random` 或无种子 `System.Random`。
- **两条随机流唯一播种口径**：`SeedDailyStreams` (`DailyExpedition.cs:232`) 用 `date` / `day.baseAttack` / `day.bagCapacity` 派生 `dropRandom` 与 `decisionRandom`（各自不同盐），且只补零值；`BeginDay` 先算好含设施加成的 `bagCapacity` 再播种。旧档惰性回退（`RollDropId`:484 / `GateDecision`:391）也走同一函数，否则背包设施升级后旧档与新档会抽出不同序列——已与源码核对。
- 掉落池回退优先级：`pools == null` → 该房间 `pool == null || empty` → `DropMath.Pick` 返回非法下标 → 房间固定 `Enemy.drop`；教程局（`!IsFormal`）完全不走池。只由 `RollDropId` 在门控通过后消耗一次 `dropRandom`，未掉落不推进游标。
- `autoAdvance` 默认 `false`：正式局门后仍是固定风险门槛判定；只有打开开关才启用概率抽样，硬门槛（血量线/目标层）在两条路径都优先。当前无 UI 开关，需接线时不要改 `GateDecision` 里的默认行为。
- `AdvanceDaily` 必须与 `ExpeditionGame.Advance` 配合；单独调用不会推进当前趟战斗。
- delta「正式远征日循环和离线结算」已并入：三容器、有限补给、战报、装备损失、次日整备快照、旧档武器槽迁移、18:00 归途截止。最终实测 EditMode 41/41、PlayMode 8/8。
- 设计稿把撤离判定唯一固定在关卡之间（X-5 Boss 结算后），`ForceRetreatBeforeBoss` 已删除改用 `HpRetreatThreshold`；代码当前使用预设字段 `healthLine`，与设计稿字段名的对齐**仍未验证**。
- 继续概率公式中「门槛越高 = 越愿意继续」（激进预设概率高于保守），与直觉相反；改公式前先确认产品口径。`RiskScore` 权重随预设变化，`Evaluate` 只保证与 `RetreatReason` 同源。
- 平衡常量硬编码债务**已解决**：原 `:75`–`:76`、`:192`、`:203`、`:243`、`:336`–`:341`、`:359`–`:362`、`:386`、`:419` 的字面量已机械抽取到 JSON `daily` 分组，行为不变。
- 模块已迁到 `Assets/Scripts/Gameplay/`，最终状态 0 error / 0 warning；锚点已按当前源码校正。
- delta「正式远征日循环和离线结算」已并入：三容器、有限补给、战报、装备损失、次日整备快照、旧档武器槽迁移、18:00 归途截止。最终实测 EditMode 41/41（含新增 `FormalPolicyAffectsTheCurrentRunAtItsNextDecision`、`CutoffTransfersOnlyStagedRewardsAndCannotCreditTwice`、`CatchUpUsesTheSameResultsAsOnlineTicksAndSkipsPreviousDays`）、PlayMode 8/8。
- 设计稿把撤离判定唯一固定在关卡之间（X-5 Boss 结算后），`ForceRetreatBeforeBoss` 已删除改用 `HpRetreatThreshold`；代码当前使用预设字段 `healthLine`，与设计稿字段名的对齐**仍未验证**。
- 继续概率公式中「门槛越高 = 越愿意继续」（激进预设概率高于保守），与直觉相反；改公式前先确认产品口径。`RiskScore` 权重随预设变化，`Evaluate` 只保证与 `RetreatReason` 同源。
- 平衡常量硬编码债务**已解决**：原 `:75`–`:76`、`:192`、`:203`、`:243`、`:336`–`:341`、`:359`–`:362`、`:386`、`:419` 的字面量已机械抽取到 JSON `daily` 五分组，行为不变。
- 模块已迁到 `Assets/Scripts/Gameplay/`，最终状态 0 error / 0 warning；上述锚点已按当前源码校正。

## Links
- Parent: INDEX.md
