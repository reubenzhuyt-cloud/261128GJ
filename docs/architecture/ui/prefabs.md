# UI Prefabs

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
登记 `Assets/Prefabs/UI/` 下 13 个可复用预制体及其根组件，供 P1/P2/P3 引用。只写清单与复用边界，不重复视图脚本职责（见 ui/p1-expedition.md 等）。

## 关键路径
- `261128GJ/Assets/Prefabs/UI/` — 13 个 `.prefab`，每个都有 `.meta`（GUID 必须提交并保持稳定）
- `261128GJ/Assets/Scripts/UI/Common/UiTween.cs` — 唯一允许直接调用 XTween 的适配层（多数预制体挂此组件）
- `docs/specs/ui-rebuild-spec.md` — UI 构建规范，本页只引用不复制

## 核心符号
- `CompareSheet.prefab` — 根组件 `CompareSheet`：穿戴对比（当前/候选、战力差、放弃/穿戴）。
- `EquipSlot.prefab` — 根组件 `EquipSlotView`：单个装备槽按钮。
- `FloatingText.prefab` — 根组件 `FloatingTextView`：战斗飘字。
- `HeroUnit.prefab` — 根组件 `HeroUnitView`：英雄立绘与武器动画部件。
- `ItemDetailSheet.prefab` — 根组件 `ItemDetailSheet`：物品详情（图标/稀有度/属性/描述/关闭）。
- `MobUnit.prefab` — 根组件 `MobUnitView`：怪物单位与血条。
- `ResourcePill.prefab` — 根组件 `ResourcePillView`：顶部资源胶囊。
- `RoomChip.prefab` — 根组件 `RoomChipView`：房间进度 chip。
- `SettingRow.prefab` — 根组件 `SettingRowView`：P3 设置行（Range/Switch/Text/Button）。
- `SettlementSheet.prefab` — 根组件 `SettlementSheet`：结算表（战利品、回家/重开）。
- `StorageCell.prefab` — 根组件 `StorageCellView`：仓库格。
- `StorageGrid.prefab` — 根组件 `StorageGridView`：6 列仓库网格（由 `StorageCell` 组成）。
- `UpgradeCard.prefab` — 根组件 `UpgradeCardView`：属性/设施升级卡。
- 根组件名已按预制体脚本 GUID 对照 `.meta` 核实；`UiTween` 为附加组件，不是根组件。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、ui/Visuals。
- 下游: ui/P1Expedition、ui/P2Character、ui/P3Settings、bootstrap/CompositionRoot、tests/PlayMode。

## 数据与配置
- 预制体只依赖注入的快照数据（如 `P1Snapshot`、`P2Snapshot`、`SettlementData`），不持有游戏状态。
- 序列化引用由场景/视图绑定；改名或改 GUID 会造成引用丢失。

## 已知约束 / 坑
- 本轮复核 `261128GJ/Assets/Prefabs/UI/` 仍为上述 13 个 `.prefab`（每个带 `.meta`），清单无增减。
- 可复用块不得在代码里拼装；新预制体必须放本目录并挂对应 `*View` 组件。
- 只有本页登记预制体清单；P1/P2/P3 只描述组合与状态，避免双写。
- 多数预制体挂 `UiTween` 组件，依赖场景中的 `XTween Manager`；缺失时动画静默完成（见 repo/third-party.md）。
- PlayMode 8/8 通过，已覆盖仓库格、物品详情表与结算表的端到端行为。

## Links
- Parent: INDEX.md
