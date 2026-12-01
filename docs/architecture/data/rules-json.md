# Rules JSON

> last-verified: f5b892f @ 2026-12-02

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
- `daily` (`:20`) — 正式远征：三容器容量、有限补给、战力常量、层段成长、怪物池、次级掉落、A/B/C 预设与损失比例。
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
- delta「设计稿 v2 补齐闭环」已并入：撤离判定唯一在关卡之间（X-5 Boss 结算后），`ForceRetreatBeforeBoss` 已删除，改用 `HpRetreatThreshold`（v2 §3.1.5.0、§3.2.4）。文档核对过，JSON 是否已经同步该字段**未验证**（当前 `daily.presets` 用 `healthLine`，没有 `HpRetreatThreshold` 字段）。
- 文件从 `Assets/Game/Data/` 迁到 `Assets/Data/Rules/`，已随各程序集编译通过；平衡常量硬编码债务见 repo/layout.md「已知债务」。

## Links
- Parent: INDEX.md
