# Item Catalog

> last-verified: 工作区 @ 2026-12-04

## 职责范围
以 ScriptableObject 注册物品/装备定义、维护物品图标索引，并合成 `ExpeditionRules`。不定义数值平衡（数值写在 SO 或 JSON），不写存档。

## 关键路径
- `261128GJ/Assets/Data/Items/` — 76 个 `.asset`（75 个物品 SO + `ExpeditionItemCatalog.asset` 目录），GUID 迁移时保持
- `261128GJ/Assets/Data/Items/ExpeditionItemCatalog.asset` — 目录资产
- `261128GJ/Assets/Scripts/Data/ExpeditionItemAsset.cs` — 单个物品 SO 定义（含两级图标）
- `261128GJ/Assets/Scripts/Data/ExpeditionItemCatalog.cs` — 目录 SO 与 `LoadRules`
- `261128GJ/Assets/Scripts/Data/ItemIconIndex.cs` — ID → Sprite 静态旁路
- `261128GJ/Assets/Textures/Icon/`、`261128GJ/Assets/Textures/Icon_64/` — 大图与缩略图（各 66 张）
- `261128GJ/Assets/Scripts/Core/ExpeditionRules.cs` — `Parse` 的注入目标

## 核心符号
- `ExpeditionItemAsset` (`ExpeditionItemAsset.cs:6`) — `[CreateAssetMenu("Expedition/Item")]`；内部 `Id`、 `CreateDefinition()` 生成 `ExpeditionRules.Item`（含 hp/speed/healing/starter）。
- `ExpeditionItemAsset.Icon` (`ExpeditionItemAsset.cs:12`、`:20`) — 大图（256²）；`IconThumb` (`:14`、`:23`) — 缩略图（64²）。图标不进 `ExpeditionRules.Item`，Core 仍无 UnityEngine 依赖。
- `ItemIconIndex` — Data 层静态旁路，ID → Sprite；由 `ExpeditionItemCatalog.LoadRules` 在每次构建规则前 `Rebuild`；`GetThumb` 解析顺序 缩略图 → 大图 → null（调用方回退 `glyph`）。
- `ExpeditionItemCatalog` (`ExpeditionItemCatalog.cs:9`) — `[CreateAssetMenu("Expedition/Item Catalog")]`，持有 `ExpeditionItemAsset[] items`。
- `ExpeditionItemCatalog.LoadRules(TextAsset)` (`ExpeditionItemCatalog.cs:13`) — 校验空引用/空 id/重复 id，构造 `Dictionary<string,Item>` 后调用 `ExpeditionRules.Parse`。

## 依赖关系
- 上游: core/rules-model.md（`ExpeditionRules.Parse` 与 `Item` 形状）；`Assets/Data/Rules/ExpeditionRules.json` 作为 TextAsset 传入。
- 下游: bootstrap/composition-root.md（启动时 `LoadRules`）、ui/p1-expedition.md、ui/p2-character.md、ui/storage-grid.md、ui/sheets.md、gameplay/*（通过 rules.catalog 查找）。

## 数据与配置
- 物品 ID 为存档与规则共用的稳定键；迁移保持原 ID 与存档格式兼容。
- 展示字形、稀有度、类型、描述、价值、属性与两级图标在各自 `.asset` 中；房间/掉落/升级数值仍在 `ExpeditionRules.json`。
- 66 个图标各自恰好对应一个非装备 SO；9 个装备（g1–g9）两级图标均为 null、按设计走 `glyph`。

## 已知约束 / 坑
- `ExpeditionItemAsset.cs` 与 `ExpeditionItemCatalog.cs` 在 `Assets/Scripts/Data/`，属于 `Expedition.Data`（→ Core）；不得移回 UI 层。
- `LoadRules` 对空引用、空 ID、重复 ID 一律抛 `InvalidDataException`；`.asset` 丢失 GUID 会导致目录出现空引用。
- 不得重命名已有物品 id 或 SO 文件名——存档按 id 引用，改名即坏档。`daily.drop.pools` 的 `itemId` 也在 `DailyExpeditionRules.ValidateDropPools` (`DailyExpeditionRules.cs:152`) 中对本目录做解析校验，新增池条目必须用既有 SO id；写错在 `Parse` 阶段抛 `InvalidDataException`，不会运行期静默回退。
- g1–g9 装备 SO 无 `icon`/`iconThumb`（`ExpeditionItemAsset.Icon`/`IconThumb` 为空），`ItemIconIndex.Get` 回 null（`ItemIconIndex.cs:38`）；`DropDownView.ApplyIcon` 走 `ClearIcon()` + `GameLog.Warn` 回落占位图、不崩（见 ui/floating-text.md）。不要为「补图标」重命名 id 或 SO 文件名，存档按 id 引用。
- `Icon/` 与 `Icon_64/` 必须 1:1 对应且零孤儿；缩略图 importer 必须 `spriteMode=Single`，否则没有 Sprite 子资产、`iconThumb` 落空。
- `ItemCatalogIntegrityTests` 会断言目录项数、图标绑定与一图一物；新增物品必须同时补 `.asset` + 目录注册 + 图标。

## Links
- Parent: INDEX.md