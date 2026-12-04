# Rules JSON

> last-verified: 工作区 @ 2026-12-04

## 职责范围
记录唯一数值来源的章节结构，标明每类数值该改在哪里。不负责解析代码（见 core/rules-model.md），不负责物品资产注册（见 data/item-catalog.md）。

## 关键路径
- `261128GJ/Assets/Data/Rules/ExpeditionRules.json` — 数据本体
- `261128GJ/Assets/Scripts/Core/ExpeditionRules.cs` — 解析与校验
- `docs/Expedition Anew(明日远征)-261128GJ-v2.md` — _rules_ 的规范设计来源

## 核心符号
- 顶层键：`description`、`rooms`、`upgrades`、`facilities`、`daily`。
- `rooms` (`ExpeditionRules.json:3`) — 5 个房间，怪物数 `2,2,3,3,1`；末间为 80 HP Boss 掉落 `eternity`。
- `upgrades` (`:10`) — 3 组固定配对：attack/mushroom、defense/crystal、health/eternity。
- `facilities` (`:15`) — `bag`、`warehouse`、`training`（正式设施口径见 v2 设计稿）。
- `daily` (`:20`) — 正式远征：三容器容量、有限补给、战力常量、层段成长、怪物池、次级掉落、A/B/C 预设与损失比例；`bagCapacity`/`warehouseCapacity` (`:21`) 现为 50/1000，真源在 `Core/StorageCapacityDefaults.cs`（JSON 可覆盖）。调参分组：`policy` (`:24`，策略上下界)、`combat` (`:27`，攻速上限/深度上限/伤害刻度/起始补给)、`drop` (`:29`，掉落概率 + `pools`)、`rating` (`:42`，撤离评估权重与除数)、`loot` (`:44`，`maxMoments`/`preferenceMultiplier`)、`decision` (`:45`，`probabilityGain = 2.0` + `autoAdvance = false`)、`equipScore` (`:46`，`value/atk/def/hp/speed/healing` = 1/10/8/0.5/20/5)。DTO 侧对应 `PolicyLimits`/`CombatTuning`/`DropTuning`/`DropPoolEntry`/`RatingTuning`/`LootTuning`/`DecisionTuning`/`EquipScoreTuning`，`DailyExpeditionRules.ApplyDefaults` 补齐缺失段。
- `daily.drop.pools` (`:31`–`:41`) — 按房间深度的 5 组加权池，下标 = `run.room`；每项 `{itemId, weight}`，权重与 id 全在 JSON（如首组 mushroom/wood/grass = 50/30/20），无 C# 第二份。
- 纯函数读取点：`DropMath.Pick`/`Weights` 消费 `pools`，`EquipScoreMath.Score`/`Total` 消费 `equipScore`，`DecisionMath.ShouldContinue`/`ContinueProbability` 消费 `decision`；随机流由 Gameplay 的 `SeedDailyStreams` 统一播种。
- 物品定义已迁移到 ScriptableObject（见 data/item-catalog.md）；JSON 中的 `catalog`/`items` 段不再承担物品注册。

## 依赖关系
- 上游: 无（人工编写的数据），规范来自 v2 设计稿。
- 下游: core/rules-model.md（Parse）、gameplay/*（全部数值查找）、ui/*（名称、价格、可负担性）。

## 数据与配置
- 编码 UTF-8 无 BOM，CJK 字面字符。
- 房间、掉落、升级、设施与日循环数值都在此文件；不要写进 C#。

## 已知约束 / 坑
- 房间数量数组 `{2,2,3,3,1}` 与升级材料对在 `Parse` 中硬编码，改变文件结构须同步改代码。
- 所有掉落 id 必须在 SO 物品目录中存在，否则 `Parse` 抛错。
- delta「设计稿 v2 补齐闭环」已并入：撤离判定唯一在关卡之间（X-5 Boss 结算后），`ForceRetreatBeforeBoss` 已删除改用 `HpRetreatThreshold`（v2 §3.1.5.0、§3.2.4）；当前 `daily.presets` 用 `healthLine`，设计稿字段名与 JSON 的对齐**仍未验证**。
- 平衡常量硬编码债务**已解决**：`DailyExpedition.cs` / `ExpeditionGame.cs` / `ExpeditionMath.cs` 的字面量已机械抽取到 `daily` 分组，DTO 默认值与抽取前一致，`ExpeditionMath` 仍为纯函数（值由参数传入），行为不变。
- `drop.pools` 整段缺失 = 关闭池并回退房间固定 `Enemy.drop`；但给出时必须恰好 5 组、条目 `weight > 0` 且 `itemId` 能在 SO 目录解析，否则 `Parse` 抛 `InvalidDataException`（不是运行期回退）。`autoAdvance` 默认 `false`，缺键保持关闭；`equipScore` 权重改动只影响 P2 评分、不改战力/排序。两条按日随机流的播种输入是 `date`/`baseAttack`/`bagCapacity`（`SeedDailyStreams`），不要在这里另存一份种子。
- 文件从 `Assets/Game/Data/` 迁到 `Assets/Data/Rules/`，最终状态 0 error / 0 warning、EditMode 41/41、PlayMode 8/8。

## Links
- Parent: INDEX.md
