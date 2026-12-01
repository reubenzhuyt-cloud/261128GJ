# P1 Expedition

> last-verified: 296da37 @ 2026-12-02

## 职责范围
负责远征页：场景化战斗画面、血条/房间覆盖层、背包/仓库格与撤离入口。只呈现 `P1Snapshot`，不做规则计算、不碰存档文件。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P1/` — 13 个新视图脚本（`P1View.cs`、`TopInfoBar.cs`、`BattleSceneView.cs`、`HeroUnitView.cs`、`MobGroupView.cs`、`MobUnitView.cs`、`RoomChipBar.cs`、`RoomChipView.cs`、`PlayerHudView.cs`、`FloatingTextView.cs`、`ResourcePillView.cs`、`StageStatusBar.cs`、`P1Tween.cs`）
- `261128GJ/Assets/Scripts/UI/Common/{UiTween,IUiTween}.cs` — 唯一 XTween 门面
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿

## 核心符号
- `P1View` (`P1/P1View.cs`) — `P1Snapshot` DTO；`RefreshFromState` 只读快照不回写；`Mobs`/`BagItems`/`WarehouseItems` 为 `[NonSerialized] List<T>`（运行期 DTO，不可 Unity 序列化）。
- `BattleSceneView` (`P1/BattleSceneView.cs`) — 组合英雄、敌群、房间条、玩家 HUD、暗角与飘字；`TopInfoBar` 管时钟/资源胶囊/本次收益。
- `StageStatusBar` (`P1/StageStatusBar.cs`) — 大关-房间与状态行；按 v2 无玩家主动撤离，`extractButton` 仅供教程/强制结算态；其 `StatusText` 宽 118、溢出策略为 `Wrap`/`Truncate`（曾因按钮遮挡被裁切，现已修复并视觉核对）。
- `P1Tween.Resolve` (`P1/P1Tween.cs`) — 从 serialized `tweenProvider` 或父/子组件解析 `IUiTween` 并缓存；失败仅告警跳过动画。
- 13 个预制体清单及根组件见 ui/prefabs.md；`SnapshotMapper.BuildP1` (`Bootstrap/SnapshotMapper.cs:15`) 负责构造快照。
- 视觉稿战斗区 (`expedition-anew-ui-mockup.html:672`–`:711`) — `#scene`/`#hero`/`#mobs`/`#rooms`/`.player-hud`。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、gameplay/RunSimulation、gameplay/DailyLoop、ui/Navigation、ui/Prefabs、bootstrap/SnapshotMapper。
- 下游: bootstrap/CompositionRoot、tests/PlayMode（8/8 通过，含 `SceneBootsRulesAndShowsOnlyP1`、`GameplayAdvancesAndP1ReflectsState`、`BagGridLaysOutSixColumnsWithRarityColor`）。

## 数据与配置
- 展示数据全部来自 `P1Snapshot`（由 Bootstrap 构造）；视觉稿 `SLOTS`/`GEAR`/`RARITY` 是原型占位，正式值以 SO 为准。

## 已知约束 / 坑
- delta「P1 战斗区重绘」已并入：250px 侧视战斗背景、左角色右怪物、血条/房间 chip 覆盖层及挥剑/斩击/冲撞动画；`UiTween.FadeIn` 实测为渐进动画（alpha 0 → 0.898 over ~2s），非跳变。
- 动画只经 `IUiTween`；XTween 只允许在 `Common/UiTween.cs` 直接调用；场景必须保留 `XTween Manager`（见 repo/third-party.md）。
- Legacy UI 已全部删除，场景 `missingScripts = 0`。
- `P1Snapshot.Mobs`/`BagItems`/`WarehouseItems` 为 `[NonSerialized]` 运行期 DTO，新增列表字段时仍须按此处理，否则 Unity 序列化报错。
- 不要缩小 `StatusText` 宽 118 或改其 `Wrap`/`Truncate` 溢出策略，否则状态文字被按钮裁切的缺陷会复现。
- PlayMode 8/8 通过，P1 视图的启动、分页与状态反射已有端到端覆盖。

## Links
- Parent: INDEX.md
