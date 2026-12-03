# P2 Character

> last-verified: f85dd6c(工作区) @ 2026-12-04

## 职责范围
负责角色页：装备槽/娃娃、属性与设施升级卡、仓库装备格。只读 `P2Snapshot`，点击经 Bootstrap 转发到 Gameplay，不自行改模型。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P2/` — `P2View.cs`、`EquipDollView.cs`、`EquipSlotView.cs`、`UpgradeCardView.cs`、`UpgradeGridView.cs`
- `261128GJ/Assets/Scripts/UI/Storage/{StorageGridView,StorageCellView}.cs` — P2 复用的仓库格（见 ui/storage-grid.md）
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿（`#p2`、`.equip-panel`、`#attrGrid`、`#facGrid`）

## 核心符号
- `P2View` (`P2/P2View.cs`) — `P2Snapshot`；`gearGrid` 绑定 `StorageGridView + Common/ItemEntry`（`StorageGridMode.Ware`）；`LabelsCollide` 在 summary/count 指向同一 Text 时折叠文案；`ApplyTextColors()` 在 Awake/OnEnable/Refresh 三次写色。`RefreshFromState` (`:144`) 结尾调 `ResetScrollToTopOnContentChange` (`:189`)：用装备 id+数量顺序敏感指纹 `GearStamp` (`:202`) 判定，只有装备集合真变化才 `scroll.verticalNormalizedPosition = 1f`；单纯滚动/属性刷新不再复位（修「P2 上下滑动无响应」根因——旧实现无条件逐帧写回顶部）。
- `EquipDollView` / `EquipSlotView` (`P2/`) — 五个槽位（weapon/head/chest/legs/feet）与点选；图标走 `Thumb`（缩略图优先，见 ui/sheets.md 与 data/item-catalog.md）。
- `UpgradeCardView` (`P2/UpgradeCardView.cs`) — 单卡内容与材料判定；`UpgradeLabels.Display` 把英文 id 映射为中文、`Lacks(have,need)` 判定材料不足。
- `UpgradeGridView` (`P2/UpgradeGridView.cs`) — 自驱排版：`OnRectTransformDimensionsChange` (`:76`)、`LateUpdate` 重试预算 (`:62`)、只读 `Rows` (`:45`)/`ContentHeight` (`:48`)/`CardCount` (`:51`)；容器高度 `rows*cardHeight+(rows-1)*Gap`，宽读不到时退父级并 `ForceRebuildLayoutImmediate`，永不早退。
- `AttributeCard` / `FacilityCard` 布局结构 — `VerticalLayoutGroup` + `ContentSizeFitter`：`Title` 位于 sibling 0、`LayoutElement.preferredHeight = 22`；内容容器 `preferredHeight = 216`。
- `SettingRowView.SettingKind` (`P3/SettingRowView.cs`) — Range/Switch/Text/Button 枚举，P3 与 P2 共用。
- `SnapshotMapper.BuildP2` (`Bootstrap/SnapshotMapper.cs:56`) — P2 快照构造；槽位/装备/属性/设施分别由 `Slots` (`:137`)、`Gear` (`:152`)、`Attributes` (`:176`)、`Facilities` (`:197`) 生成。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、ui/storage-grid.md、ui/prefabs.md、bootstrap/SnapshotMapper。
- 下游: bootstrap/composition-root.md（点击转发到 `game.Upgrade` / `game.Build` / 装备）、tests/playmode.md。

## 数据与配置
- 装备/属性/设施定义来自 SO 目录与 `ExpeditionRules.json`；文案映射集中在 `UpgradeCardView.UpgradeLabels`。

## 已知约束 / 坑
- `gearCountLabel` 与 `gearSummaryLabel` 在场景中指向同一 Text（已由 `LabelsCollide` 兜底），建议拆成两个 Text。
- `UpgradeCardView.iconGlyph` 在无 Sprite 时显示金色半透明块 + 首字占位；`UpgradeLabels.Display` 是英文 id → 中文的唯一映射，新增升级项必须登记。
- `UpgradeGridView` 的高度只写容器与父级 `LayoutElement`（有布局组时只写 LayoutElement，因为它拥有 anchor/sizeDelta）；不要在卡片里再手改这些值，否则重叠缺陷会复现。
- 新增视图字段若由场景/预制体绑定，必须同步更新资产；序列化字段缺失会静默为 null。
- `GearStamp` 是哈希指纹，理论上碰撞；碰撞只导致「内容变了不回顶部」，不会造成滚动失效，故接受。首帧绑定（`gearStamped == false`）仍复位到顶部，保持原有手感。
- 不要移除卡片的 `ContentSizeFitter` 或把 `Title` 挪出 sibling 0——标题遮挡缺陷会复现；视口 `offsetMin.y = 46` 与 pager 几何的对应约束见 bootstrap/scene.md。

## Links
- Parent: INDEX.md