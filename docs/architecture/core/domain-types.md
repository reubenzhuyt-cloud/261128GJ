# Domain Types

> last-verified: b6f66dd @ 2026-12-02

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
- `PlayerProfile.Validate(ExpeditionRules)` (`PlayerProfile.cs:51`) — 唯一的模型校验入口，抛 `InvalidDataException`。
- 兼容字段 `daily` (`PlayerProfile.cs:36`)、`starterSwordIssued` (`:37`)、`musicVolume` (`:43`)、`soundEffects` (`:44`)、`vibration` (`:45`)、`lastOutcome` (`:46`) — 全部 `Required.Default`，旧档用字段初始化值加载。
- `run` / `result` (`PlayerProfile.cs:48`、`:49`) — `Required.AllowNull`，二者互斥。
- `ExpeditionDay` (`DailyExpeditionState.cs:8`)、`ExpeditionReport` (`:25`)、`DailyExpeditionState` (`:34`)、`DailyExpeditionState.Validate` (`:47`)。
- `RetreatPreset` (`DailyExpeditionRules.cs:7`)、`ExpectedLoot` (`:14`)、`DailyExpeditionRules` (`:20`)、`DailyExpeditionRules.Validate` (`:31`)。
- 调参 DTO（新增）— `PolicyLimits` (`:21`)、`CombatTuning` (`:27`)、`DropTuning` (`:34`)、`RatingTuning` (`:46`)、`LootTuning` (`:53`)；`DailyExpeditionRules.ApplyDefaults()` (`:77`) 在 Validate 与解析时补齐缺失段，类内默认值等于抽取前字面量。
- `ExpeditionMath` (`ExpeditionMath.cs:5`) — 纯函数：`Whole` (`:7`)、`ScaledHealth` (`:10`)、`ScaledAttack` (`:13`)、`CritMultiplier` (`:20`，`percentScale` 为带默认值入参)、`WholeDamage` (`:27`，`minimum` 为带默认值入参)；数值由规则传入，不硬编码。

## 依赖关系
- 上游: 无（仅 BCL + Newtonsoft.Json 特性）。
- 下游: gameplay/RunSimulation、gameplay/DailyLoop、gameplay/ProfileStore、ui/*、tests/EditMode。

## 数据与配置
- 由 gameplay/ProfileStore 序列化为 UTF-8 `expedition-v1.json`；字段本身无独立配置文件。
- 字段含义与数值口径来自 `docs/Expedition Anew(明日远征)-261128GJ-v2.md`（规范设计稿）。

## 已知约束 / 坑
- `version` 非 1 直接拒绝；新增字段必须 `[JsonProperty(Required = Required.Default)]` 且带字段初始化值，否则旧档加载失败。
- `run` 与 `result` 互斥；`atGate` 意味着 room 4 且敌人血量为 0。
- 日循环字段的合法值依赖 `ExpeditionRules.daily`；单独构造 DTO 时须先经 `DailyExpeditionState.Validate`。
- 本层从 `Assets/Game/Scripts/Expedition/` 迁到 `Assets/Scripts/Core/`，最终状态 0 error / 0 warning；Core 允许 `Newtonsoft.Json` 仅用于序列化特性，`UnityEngine.*` 仍禁止。
- 新增调参 DTO 的默认值必须与抽取前字面量逐个相等，否则会悄悄改变玩法；改动前先对照 `ExpeditionRules.json` 的 `daily` 五分组。

## Links
- Parent: INDEX.md
