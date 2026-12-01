# P2 Character

> last-verified: 296da37 @ 2026-12-02

## 职责范围
负责角色页：装备槽/娃娃、属性与设施升级卡、仓库装备格。只读 `P2Snapshot`，点击经 Bootstrap 转发到 Gameplay，不自行改模型。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P2/` — `P2View.cs`、`EquipDollView.cs`、`EquipSlotView.cs`、`UpgradeCardView.cs`、`UpgradeGridView.cs`
- `261128GJ/Assets/Scripts/UI/Storage/{StorageGridView,StorageCellView}.cs` — P2 复用的仓库格
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿（`#p2`、`.equip-panel`、`#attrGrid`、`#facGrid`）

## 核心符号
- `P2View` (`P2/P2View.cs`) — `P2Snapshot`；`gearGrid` 绑定 `StorageGridView + Common/ItemEntry`（`StorageGridMode.Ware`）；`LabelsCollide` 在 summary/count 指向同一 Text 时折叠文案；`ApplyTextColors()` 在 Awake/OnEnable/Refresh 三次写色。
- `EquipDollView` / `EquipSlotView` (`P2/`) — 五个槽位（weapon/head/chest/legs/feet）与点选。
- `UpgradeCardView` / `UpgradeGridView` (`P2/`) — 升级卡两列手工布局（gap 8）、`UpgradeLabels.Display` 把英文 id 映射为中文、`Lacks(have,need)` 判定材料不足。
- `AttributeCard` / `FacilityCard` 布局结构 — `VerticalLayoutGroup` + `ContentSizeFitter`：`Title` 位于 sibling 0、`LayoutElement.preferredHeight = 22`；内容容器 `preferredHeight = 216`。此结构解决了 P2 标题被覆盖的缺陷。
- `SettingRowView.SettingKind` (`P3/SettingRowView.cs`) — Range/Switch/Text/Button 枚举，P3 与 P2 共用。
- `SnapshotMapper.BuildP2` (`Bootstrap/SnapshotMapper.cs:56`) — P2 快照构造；槽位/装备/属性/设施分别由 `Slots` (`:137`)、`Gear` (`:152`)、`Attributes` (`:176`)、`Facilities` (`:197`) 生成。
- 视觉稿槽位 `SLOTS` (`expedition-anew-ui-mockup.html:967`) — weapon/head/chest/legs/feet；早期 `off/护手` 笔误已修为 `weapon/武器`。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、ui/Storage、ui/Prefabs、bootstrap/SnapshotMapper。
- 下游: bootstrap/CompositionRoot（点击转发到 `game.Upgrade` / `game.Build` / 装备）、tests/PlayMode（8/8 通过）。

## 数据与配置
- 装备/属性/设施定义来自 SO 目录与 `ExpeditionRules.json`；文案映射集中在 `UpgradeCardView.UpgradeLabels`。

## 已知约束 / 坑
- `gearCountLabel` 与 `gearSummaryLabel` 在场景中指向同一 Text（已由 `LabelsCollide` 兜底），建议拆成两个 Text。
- `UpgradeCardView.iconGlyph` 在无 Sprite 时显示金色半透明块 + 首字占位；`UpgradeLabels.Display` 是英文 id → 中文的唯一映射，新增升级项必须登记。
- 新增视图字段若由场景/预制体绑定，必须同步更新资产；序列化字段缺失会静默为 null。
- Legacy `ExpeditionChoices`/`DailyExpeditionControls` 已删除；PlayMode 8/8 通过，装备/升级流程已有端到端覆盖。
- 不要移除卡片的 `ContentSizeFitter` 或把 `Title` 挪出 sibling 0——标题遮挡缺陷会复现；视口 `offsetMin.y = 46` 与 pager 几何的对应约束见 bootstrap/scene.md。

## Links
- Parent: INDEX.md
