# Domain Types

> last-verified: 工作区 @ 2026-12-04（含掉落/决策双游标与新增调参 DTO；音频偏好字段同批核对）

## 职责范围
定义可序列化的玩家/单趟/日循环 DTO 及不变量校验，是 Gameplay 与 UI 共用的数据形状。不做规则计算，不读写磁盘。

## 关键路径
- `261128GJ/Assets/Scripts/Core/PlayerProfile.cs` — `RunState`、`RunResult`、`PlayerProfile`
- `261128GJ/Assets/Scripts/Core/DailyExpeditionState.cs` — 正式日状态 DTO
- `261128GJ/Assets/Scripts/Core/DailyExpeditionRules.cs` — 预设与补算规则 DTO

## 核心符号
- `RunState` (`PlayerProfile.cs:10`) — 一趟运行中状态：depth、room/enemyIndex、血量、攻击时钟、`bagOrder`、`moments`；`depth`/`atGate` 为 `Required.Default`。
- `RunResult` (`PlayerProfile.cs:25`) — 已结算趟次：id、kind、items。
- `PlayerProfile` (`PlayerProfile.cs:32`) — version、stats、crit、攻速、`inventory`/`facilities`、`equipped`、可选 `run`/`result`、`daily`。
- `PlayerProfile.Validate(ExpeditionRules)` (`PlayerProfile.cs:53`) — 唯一的模型校验入口，抛 `InvalidDataException`；`run.random == 0` 时调 `DeriveSeed` (`:77`)。
- `PlayerProfile.DeriveSeed(RunState)` (`PlayerProfile.cs:103`) — 确定性重播种：对 `run.id` 逐 char FNV-1a（offset `2166136261`/prime `16777619`），混入 `depth`/`room`/`enemyIndex`，`|1u` 保证非零；不用 `string.GetHashCode()`（每进程随机化）。
- 兼容字段 `daily` (`PlayerProfile.cs:41`)、`starterSwordIssued` (`:42`)、`coinBalance` (`:44`)、`musicVolume` (`:51`，新档默认 0.8)、`soundEffects` (`:54`，默认 true)、`vibration` (`:55`，默认 true)、`expeditionCount` (`:57`)、`lastOutcome` (`:58`) — 全部 `Required.Default`，旧档缺字段读为字段初始化值；旧档 JSON 中的显式值（如 `musicVolume: 0`）原样保留，不被默认值覆盖。`expeditionCount` 为累计发起远征次数，唯一递增点在 `ExpeditionGame.StartRun`。音量偏好回放链路见 ui/p3-settings.md、ui/audio.md。
- `run` / `result` (`PlayerProfile.cs:48`、`:49`) — `Required.AllowNull`，二者互斥。
- `ExpeditionDay` (`DailyExpeditionState.cs:8`)、`ExpeditionReport` (`:72`)、`DailyExpeditionState` (`:81`)、`DailyExpeditionState.Validate` (`:94`)。
- `ExpeditionDay.dropRandom` / `decisionRandom` (`DailyExpeditionState.cs:19` / `:25`) — 两条独立且持久化的按日随机游标；`DeriveDropSeed` (`:41`) 与 `DeriveDecisionSeed` (`:57`) 均为手写 FNV-1a（`date`/`baseAttack`/`bagCapacity`），后者额外混入 `0x9E3779B9`/`0x85EBCA6B` 两段盐。真实播种统一由 Gameplay 的 `SeedDailyStreams` 完成（见 gameplay/daily-loop.md）。
- `RetreatPreset` (`DailyExpeditionRules.cs:7`)、`ExpectedLoot` (`:14`)、`DailyExpeditionRules` (`:94`)、`DailyExpeditionRules.Validate` (`:129`)。
- 调参 DTO — `PolicyLimits` (`:28`)、`CombatTuning` (`:34`)、`DropTuning` (`:41`)、`DropPoolEntry` (`:21`)、`RatingTuning` (`:59`)、`LootTuning` (`:66`)、`DecisionTuning.autoAdvance` (`:81`)、`EquipScoreTuning` (`:89`)；`DailyExpeditionRules.ApplyDefaults()` (`:118`) 在 Validate 与解析时补齐缺失段（含 `decision`:114 / `equipScore`:115），类内默认值等于抽取前字面量。
- `ExpeditionMath` (`ExpeditionMath.cs:5`) — 纯函数：`Whole` (`:7`)、`ScaledHealth` (`:10`)、`ScaledAttack` (`:13`)、`CritMultiplier` (`:20`，`percentScale` 为带默认值入参)、`WholeDamage` (`:27`，`minimum` 为带默认值入参)；数值由规则传入，不硬编码。
- 王国币钱包：`PlayerProfile.coinBalance` (`PlayerProfile.cs:44`，JSON 键 `coinBalance`)、`CurrentVersion = 2` (`:35`)、`AddCoins(int)` (`:120` 钳 `int.MaxValue`)、`TrySpendCoins(int)` (`:127` 拒绝负余额)、`StripCoin` (`:158`)/`StripCoinFromDay` (`:165`)。`Validate` 中 `version == 1` 直接升级到 2，并丢弃 `inventory`/`run.bag`(含 `bagOrder`)/`result.items`/`day.warehouse`+`received` 中的 `coin` 条目（不折算余额）。
- `StorageCapacityDefaults` (`Core/StorageCapacityDefaults.cs:11`–`:12`) — 容量真源 `Bag=50`/`Warehouse=1000`，供 `DailyExpeditionRules` 字段初始化与 `StorageGridMath.Default*` 引用（JSON 可覆盖）。

## 依赖关系
- 上游: 无（仅 BCL + Newtonsoft.Json 特性）。
- 下游: gameplay/RunSimulation、gameplay/DailyLoop、gameplay/ProfileStore、ui/*、tests/EditMode。

## 数据与配置
- 由 gameplay/ProfileStore 序列化为 UTF-8 `expedition-v1.json`；字段本身无独立配置文件。
- 字段含义与数值口径来自 `docs/Expedition Anew(明日远征)-261128GJ-v2.md`（规范设计稿）。

## 已知约束 / 坑
- `version` 现必须为 2；v1 档在 `Validate` 中升级到 2 并**丢弃 coin 条目（余额归零，不折算）**，用户已确认接受。类级 `[JsonObject(ItemRequired = Required.Always)]` 下，新增可选字段必须 `[JsonProperty(Required = Required.Default)]`：缺键时取字段初始化值且不会因缺键抛错（`Required.Always` 会要求键必须出现），但 JSON 里的显式值优先于初始化值。`expeditionCount` 无初始化值，旧档读为 0；`coinBalance < 0` 判为无效档。
- 重播种必须跨进程确定：同一 `run.id`/depth/room/enemyIndex 两次 `Validate` 得到同一 `random`；改 `DeriveSeed` 会让所有旧档战斗随机序列改变。
- `run` 与 `result` 互斥；`atGate` 意味着 room 4 且敌人血量为 0。
- 日循环字段的合法值依赖 `ExpeditionRules.daily`；单独构造 DTO 时须先经 `DailyExpeditionState.Validate`。
- 本层从 `Assets/Game/Scripts/Expedition/` 迁到 `Assets/Scripts/Core/`，最终状态 0 error / 0 warning；Core 允许 `Newtonsoft.Json` 仅用于序列化特性，`UnityEngine.*` 仍禁止。
- 新增调参 DTO 的默认值必须与抽取前字面量逐个相等，否则会悄悄改变玩法；改动前先对照 `ExpeditionRules.json` 的 `daily` 分组。
- **播种口径是两处派生函数 + 一处统一调用**：`DeriveDropSeed` / `DeriveDecisionSeed` 都只认 `date`/`baseAttack`/`bagCapacity`，`SeedDailyStreams` (`DailyExpedition.cs:232`) 统一播种且只补零值；旧档惰性回退也走它。若某处改成 `rules.bagCapacity` 或漏掉设施加成，背包设施升级后旧档与新档的首趟序列会分叉——已与源码核对。
- `ExpeditionDay` 没有类级 `[JsonObject(ItemRequired = Required.Always)]`，新增的 `dropRandom`/`decisionRandom` 缺键读为 0，随后由惰性回退播种；不要给它们加 `Required.Always`，否则旧档读不出来。

## Links
- Parent: INDEX.md
