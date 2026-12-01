# Item Catalog

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
以 ScriptableObject 注册物品/装备定义并合成 `ExpeditionRules`。不定义数值平衡（数值写在 SO 或 JSON），不写存档。

## 关键路径
- `261128GJ/Assets/Data/Items/` — 20 个 `.asset`（18 原型物品 + 装备 + 目录），GUID 迁移时保持
- `261128GJ/Assets/Data/Items/ExpeditionItemCatalog.asset` — 目录资产
- `261128GJ/Assets/Scripts/UI/ExpeditionItemAsset.cs` — 单个物品 SO 定义
- `261128GJ/Assets/Scripts/UI/ExpeditionItemCatalog.cs` — 目录 SO 与 `LoadRules`
- `261128GJ/Assets/Scripts/Core/ExpeditionRules.cs` — `Parse` 的注入目标

## 核心符号
- `ExpeditionItemAsset` (`ExpeditionItemAsset.cs:6`) — `[CreateAssetMenu("Expedition/Item")]`；内部 `Id`、 `CreateDefinition()` 生成 `ExpeditionRules.Item`（含 hp/speed/healing/starter）。
- `ExpeditionItemCatalog` (`ExpeditionItemCatalog.cs:9`) — `[CreateAssetMenu("Expedition/Item Catalog")]`，持有 `ExpeditionItemAsset[] items`。
- `ExpeditionItemCatalog.LoadRules(TextAsset)` (`ExpeditionItemCatalog.cs:13`) — 校验空引用/空 id/重复 id，构造 `Dictionary<string,Item>` 后调用 `ExpeditionRules.Parse`。

## 依赖关系
- 上游: core/rules-model.md（`ExpeditionRules.Parse` 与 `Item` 形状）；`Assets/Data/Rules/ExpeditionRules.json` 作为 TextAsset 传入。
- 下游: bootstrap/CompositionRoot（启动时 `LoadRules`）、ui/*（展示元数据）、gameplay/*（通过 rules.catalog 查找）。

## 数据与配置
- 物品 ID 为存档与规则共用的稳定键；迁移保持原 ID 与存档格式兼容。
- 展示字形、稀有度、类型、描述、价值与属性在各自 `.asset` 中；房间/掉落/升级数值仍在 `ExpeditionRules.json`。

## 已知约束 / 坑
- `ExpeditionItemAsset.cs` 与 `ExpeditionItemCatalog.cs` **当前仍在 `Assets/Scripts/UI/`**，按目标边界应属 Data 层； asmdef 拆分未完成时 `Expedition.Core` 与 UI 同程序集，拆分后这两文件必须移入 Data 程序集，否则引用方向倒挂。
- `LoadRules` 对空引用、空 ID、重复 ID 一律抛 `InvalidDataException`；`.asset` 丢失 GUID 会导致目录出现空引用。
- 当前 20 个 `.asset` 已核对存在；SO 内字段取值未逐一复核。
- delta「P1 场景页签与物品目录资产」已并入：18 原型物品 + 装备由 SO 注册，ID 与存档格式兼容；其 32 项 EditMode / 6 项 PlayMode 通过是迁移前的验证，迁移后**需重跑**。

## Links
- Parent: INDEX.md
