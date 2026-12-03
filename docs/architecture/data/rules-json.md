# Rules JSON

> last-verified: f85dd6c(工作区) @ 2026-12-04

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
- `daily` (`:20`) — 正式远征：三容器容量、有限补给、战力常量、层段成长、怪物池、次级掉落、A/B/C 预设与损失比例；`bagCapacity`/`warehouseCapacity` (`:21`) 现为 50/1000，真源在 `Core/StorageCapacityDefaults.cs`（JSON 可覆盖）。五个调参分组：`policy` (`:24`，策略上下界)、`combat` (`:27`，攻速上限/深度上限/伤害刻度/起始补给)、`drop` (`:29`，掉落概率)、`rating` (`:31`，撤离评估权重与除数)、`loot` (`:33`，`maxMoments`/`preferenceMultiplier`)，另有 `decision.probabilityGain = 2.0` (`:34`，自动决策继续概率增益)。DTO 侧对应 `PolicyLimits`/`CombatTuning`/`DropTuning`/`RatingTuning`/`LootTuning`/`DecisionTuning`，`DailyExpeditionRules.ApplyDefaults` 补齐缺失段。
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
- 平衡常量硬编码债务**已解决**：`DailyExpedition.cs` / `ExpeditionGame.cs` / `ExpeditionMath.cs` 的字面量已机械抽取到 `daily` 五分组，DTO 默认值与抽取前一致，`ExpeditionMath` 仍为纯函数（值由参数传入），行为不变。
- 文件从 `Assets/Game/Data/` 迁到 `Assets/Data/Rules/`，最终状态 0 error / 0 warning、EditMode 41/41、PlayMode 8/8。

## Links
- Parent: INDEX.md
