# Rules Model

> last-verified: 工作区 @ 2026-12-04

## 职责范围
把规则 JSON 文本解析为 DTO 并做结构校验；物品目录由外部传入。不读文件、不访问 UnityEngine、不决定玩法数值。

## 关键路径
- `261128GJ/Assets/Scripts/Core/ExpeditionRules.cs` — DTO 与 `Parse`
- `261128GJ/Assets/Scripts/Core/DropMath.cs`、`EquipScoreMath.cs`、`DecisionForecast.cs` — 新增的纯函数（抽取/评分/决策抽样）
- `261128GJ/Assets/Data/Rules/ExpeditionRules.json` — 数据本体（章节图见 data/rules-json.md）

## 核心符号
- `ExpeditionRules` (`ExpeditionRules.cs:23`) — `catalog`（注入）、`rooms`、`upgrades`、`facilities`、`daily`。
- `ExpeditionRules.Parse(string, Dictionary<string,Item>)` (`ExpeditionRules.cs:39`) — 反序列化并校验：5 房间 `{2,2,3,3,1}`、必要 `coin`/`potion`、掉落 id 必须在 catalog、升级材料对固定为 attack/mushroom、defense/crystal、health/eternity、无重复目标、必须存在 `daily`。
- `ExpeditionRules.Item` (`ExpeditionRules.cs:26`) — name/glyph/rarity/type/description/slot + value/atk/def/healing/hp/speed/starter；由 SO 目录构造（见 data/item-catalog.md）。
- `Encounter` (`ExpeditionRules.cs:9`) 与 `Purchase` (`ExpeditionRules.cs:16`) — `ItemRequired.Always` 的房间/购买 DTO。
- `ValidatePurchase` (`ExpeditionRules.cs:79`) — cost/amount > 0、材料在 catalog、target 非空。
- `ItemName(string)` (`ExpeditionRules.cs:85`) — 展示名查找，失败回退原 id。
- `DailyExpeditionRules.Validate` (`DailyExpeditionRules.cs:129`) — 正式远征规则校验（由 `Parse` 调用），先 `ApplyDefaults()` (`:118`)，再校验 `InvalidTuning()` (`:171`) 与 `ValidateDropPools` (`:152`)。
- 新增调参 DTO：`DropPoolEntry {itemId, weight}` (`DailyExpeditionRules.cs:21`)、`DropTuning.pools` (`:49`，`DropPoolEntry[][]`)、`DecisionTuning.autoAdvance` (`:81`，缺省 `false`)、`EquipScoreTuning` 六权重 (`:89`)；`DailyExpeditionRules` 字段 `decision` (`:114`)/`equipScore` (`:115`) 由 `ApplyDefaults` 补默认实例。
- `InvalidTuning` 拒绝负权重/NaN/Infinity (`DailyExpeditionRules.cs:171`、`:188`)，`ValidateDropPools` (`:152`) 要求池组数 == `rooms.Length`、条目非空、`weight > 0`、`itemId` 在 catalog 中，违规抛 `InvalidDataException`。
- 新增纯函数：`DropMath.Pick`/`Weights` (`DropMath.cs:24`/`:49`，整数加权抽取)、`EquipScoreMath.Score`/`Total` (`EquipScoreMath.cs:19`/`:36`，`double` 求和 + `AwayFromZero` 取整、逐件累加)、`DecisionMath.ShouldContinue`/`ContinueProbability` (`DecisionForecast.cs:48`/`:40`，钳制 `[0,1]`、越界/NaN 不抛错)。

## 依赖关系
- 上游: Newtonsoft.Json、由 data/item-catalog.md 注入的 `Dictionary<string,Item>`；文本由 bootstrap 层加载。
- 下游: core/DomainTypes（校验联动）、gameplay/*、ui/*、data/rules-json.md、tests/EditMode。

## 数据与配置
- 数据位于 `261128GJ/Assets/Data/Rules/ExpeditionRules.json`；`Parse` 只接收字符串，不负责加载。
- 校验失败抛 `InvalidDataException`，错误信息为中文并直接呈现在 UI 结果面板。

## 已知约束 / 坑
- 房间数量数组 `{2,2,3,3,1}` 和升级材料对硬编码在 `Parse`（`:42`、`:70`）——改变结构必须改代码，不是纯配置。
- `catalog` 为 `[JsonIgnore]`，只能由 `Parse` 参数注入；直接 `DeserializeObject` 不会得到可用规则。
- `daily` 为必填（`:74`）；旧版无 `daily` 的 JSON 会被拒绝。
- 数值改动只改 JSON，不要在本层硬编码；本层从旧路径迁来，已编译通过（审计 0 error）。`Newtonsoft.Json`（`ExpeditionRules.cs:4`）属 AGENTS.md 允许的 Core 例外。
- `drop.pools` 整段缺失视为关闭掉落池（回退房间固定 `Enemy.drop`），但一旦给出就必须恰好 `rooms.Length` 组且权重为正、id 可解析；`itemId` 写错会在 `Parse` 阶段抛 `InvalidDataException`，不会在运行期静默回退。
- `autoAdvance` 缺省 `false`；`equipScore` 六权重只存在于 JSON/DTO 默认值，改动只影响 P2 评分，不改战力与排序。两条按日随机流的播种输入统一在 Gameplay 的 `SeedDailyStreams`（date/baseAttack/bagCapacity），Core 只提供派生函数 `ExpeditionDay.DeriveDropSeed`/`DeriveDecisionSeed`。

## Links
- Parent: INDEX.md
