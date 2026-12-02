# P1 Expedition

> last-verified: 5dbaf0c @ 2026-12-02

## 职责范围
负责远征页：顶栏、阶段状态条、背包/仓库格与撤离入口。只呈现 `P1Snapshot`，不做规则计算、不碰存档文件。**不负责**战斗画面/怪物/英雄/HUD——该分支已随源码删除。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P1/` — 5 个视图脚本：`P1View.cs`、`TopInfoBar.cs`、`StageStatusBar.cs`、`ResourcePillView.cs`、`P1Tween.cs`
- `261128GJ/Assets/Scripts/UI/Storage/{StorageGridView,StorageCellView}.cs` — 背包/仓库格（见 ui/storage-grid.md）
- `261128GJ/Assets/Scripts/UI/Common/{UiTween,IUiTween}.cs` — 唯一 XTween 门面
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿

## 核心符号
- `P1View` (`P1/P1View.cs:149`) — `RefreshFromState(P1Snapshot)` 只读快照不回写；`SetStorageTab(int)` (`:93`)、`ActiveTab` (`:83`) 切背包/仓库；`BagItems`/`WarehouseItems` 为 `[NonSerialized] List<T>`。
- `TopInfoBar` (`P1/TopInfoBar.cs`) — 资源胶囊与本次收益；`clockDate` 及日期格式化已删除。
- `StageStatusBar` (`P1/StageStatusBar.cs`) — 大关-房间与状态行；脱离场景侧事件订阅，由 Bootstrap 的 `CmdNextFloor`/`CmdExtract` 转发。
- `P1Tween.Resolve` (`P1/P1Tween.cs`) — 从 serialized `tweenProvider` 或父/子组件解析 `IUiTween` 并缓存；失败仅告警跳过动画。
- `SnapshotMapper.BuildP1` (`Bootstrap/SnapshotMapper.cs:15`) — 构造 `P1Snapshot`；已无 `Mobs`/`TargetMob` 字段。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、gameplay/RunSimulation、gameplay/DailyLoop、ui/Navigation、ui/Storage、ui/Prefabs、bootstrap/SnapshotMapper。
- 下游: bootstrap/CompositionRoot、tests/PlayMode。

## 数据与配置
- 展示数据全部来自 `P1Snapshot`（由 Bootstrap 构造）；视觉稿 `SLOTS`/`GEAR`/`RARITY` 是原型占位，正式值以 SO 为准。

## 已知约束 / 坑
- 战斗区脚本（`BattleSceneView`/`HeroUnitView`/`MobGroupView`/`MobUnitView`/`PlayerHudView`/`FloatingTextView`/`RoomChipBar`/`RoomChipView`）已删除；不要再引用这些类型或对应预制体。
- 页面上的「继续深入」「撤离」按钮由持久监听器的 `CmdNextFloor`/`CmdExtract` 驱动（见 bootstrap/composition-root.md），`P1View`/`StageStatusBar` 不持有点击事件；重新在视图里订阅会造成双触发。
- 动画只经 `IUiTween`；XTween 只允许在 `Common/UiTween.cs` 直接调用；场景必须保留 `XTween Manager`（见 repo/third-party.md）。
- Legacy UI 已全部删除，场景 `missingScripts = 0`。
- `BagItems`/`WarehouseItems` 为 `[NonSerialized]` 运行期 DTO，新增列表字段时仍须按此处理，否则 Unity 序列化报错。

## Links
- Parent: INDEX.md