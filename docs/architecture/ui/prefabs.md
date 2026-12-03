# UI Prefabs

> last-verified: f85dd6c(工作区) @ 2026-12-04

## 职责范围
登记 `Assets/Prefabs/UI/` 下的可复用预制体及其根组件，供 P1/P2/P3 引用。只写清单与复用边界，不重复视图脚本职责（见 ui/p1-expedition.md 等）。

## 关键路径
- `261128GJ/Assets/Prefabs/UI/` — 当前 12 个 `.prefab`，每个都有 `.meta`（GUID 必须提交并保持稳定）
- `261128GJ/Assets/Scripts/UI/Common/UiTween.cs` — 唯一允许直接调用 XTween 的适配层（多数预制体挂此组件）
- `docs/specs/ui-rebuild-spec.md` — UI 构建规范，本页只引用不复制

## 核心符号
- `CompareSheet.prefab` — 根组件 `CompareSheet`：穿戴对比（当前/候选、战力差、放弃/穿戴）。
- `DropDown.prefab` — 根组件 `DropDownView`：掉落物 3D Plane（MPB 写 `_MainTex`，见 ui/floating-text.md；工作区新增）。
- `FloatingText.prefab` — 根组件 `FloatingTextView`：伤害/掉落跳字实例（工作区新增，旧同名预制体已重挂新脚本）。
- `EquipSlot.prefab` — 根组件 `EquipSlotView`：单个装备槽按钮。
- `ItemDetailSheet.prefab` — 根组件 `ItemDetailSheet`：物品详情，立绘走 `IconInspector` 的 RenderTexture（见 ui/sheets.md）。
- `ResourcePill.prefab` — 根组件 `ResourcePillView`：顶部资源胶囊。
- `RoomChip.prefab` — 根组件 `RoomChipView`：房间进度 chip（组件随战斗区分支移出 P1 场景，预制体仍登记）。
- `SettingRow.prefab` — 根组件 `SettingRowView`：P3 设置行（Range/Switch/Text/Button）。
- `SettlementSheet.prefab` — 根组件 `SettlementSheet`：结算表（战利品、回家/重开）。
- `StorageCell.prefab` — 根组件 `StorageCellView`：仓库格（编排尺寸是网格列数的真源，见 ui/storage-grid.md）。
- `StorageGrid.prefab` — 根组件 `StorageGridView`：仓库网格（由 `StorageCell` 组成，列数运行期推导）。
- `UpgradeCard.prefab` — 根组件 `UpgradeCardView`：属性/设施升级卡。
- 根组件名已按预制体脚本 GUID 对照 `.meta` 核实；`UiTween` 为附加组件，不是根组件。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、ui/visuals.md。
- 下游: ui/p1-expedition.md、ui/p2-character.md、ui/p3-settings.md、bootstrap/composition-root.md、tests/playmode.md。

## 数据与配置
- 预制体只依赖注入的快照数据（如 `P1Snapshot`、`P2Snapshot`、`SettlementData`），不持有游戏状态。
- 序列化引用由场景/视图绑定；改名或改 GUID 会造成引用丢失。

## 已知约束 / 坑
- 本轮按磁盘核对 `261128GJ/Assets/Prefabs/UI/` 为上述 12 个 `.prefab`；`HeroUnit.prefab`、`MobUnit.prefab` 已随战斗区分支删除，不要再登记或引用。`FloatingText.prefab` 现已重挂 `FloatingTextView` 恢复可用。
- `ResourcePill.prefab` 尚无 `Button` 且 4 个 Graphic 的 `m_RaycastTarget: 0`，`ResourcePillView.Clicked` 不触发（仅 `Warn("p1.goldPill")`）；需 unitymaster 补 Button、把根 Graphic 的 `raycastTarget` 置 1 并绑定 `ResourcePillView.button`。`GoldPill` 必须在场景常驻 Active。
- 可复用块不得在代码里拼装；新预制体必须放本目录并挂对应 `*View` 组件。
- 只有本页登记预制体清单；P1/P2/P3 只描述组合与状态，避免双写。
- 多数预制体挂 `UiTween` 组件，依赖场景中的 `XTween Manager`；缺失时动画静默完成（见 repo/third-party.md）。
- PlayMode 8/8 通过，已覆盖仓库格、物品详情表与结算表的端到端行为。

## Links
- Parent: INDEX.md