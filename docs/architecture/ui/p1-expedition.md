# P1 Expedition

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
负责远征页：场景化战斗画面、血条/房间覆盖层、背包/仓库格与撤离入口。只呈现 Gameplay 状态，不做规则计算、不碰存档文件。

## 关键路径
- `261128GJ/Assets/Scripts/UI/ExpeditionSession.cs` — 会话控制器（组合与生命周期在 bootstrap/CompositionRoot 详述）
- `261128GJ/Assets/Scripts/UI/ExpeditionChoices.cs` — P1 页签与统计
- `261128GJ/Assets/Scripts/UI/LootGrid.cs` — 仓库格显示
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿（`#p1`、`#scene`、`#hero`、`#mobs`、`#rooms`、`.player-hud`、`#lootGrid`）

## 核心符号
- `ExpeditionSession.Initialize(string)` (`ExpeditionSession.cs:60`) — 加载规则/存档、构造 `ExpeditionGame`、绑定按钮与肖像。
- `ExpeditionSession.EnterOrContinue()` (`:117`)、`Extract()` (`:128`)、`Confirm()` (`:129`)、`AdvanceDailyView()` (`:180`)、`Refresh()` (`:237`)。
- `ExpeditionChoices.SelectTab(bool)` (`ExpeditionChoices.cs:66`)、`OpenBag()` / `Home()` (`:73`、`:74`)、`Draw()` (`:75`)、`SetupDailyControls()` (`DailyExpeditionControls.cs:16`)、`DrawDailyControls()` (`:30`)。
- `LootGrid.Show(Dictionary<string,int>, ExpeditionRules, string)` (`LootGrid.cs:60`)、`ScrollToTop()` (`:14`)、`OccupiedCount` (`:31`)、`OnItem` (`:12`)、`Arrange()` (`:77`) — 6 列、3px 间距、复用格子。
- 视觉稿装备槽 `data-slot="weapon"` (`expedition-anew-ui-mockup.html:737`)、物品详情 `#itemSheet` (`:829`)、对比 `#cmpSheet` (`:842`)、结算 `#sheet` (`:815`)。

## 依赖关系
- 上游: core/domain-types.md、core/rules-model.md、data/item-catalog.md、gameplay/RunSimulation、gameplay/DailyLoop、ui/Navigation、ui/Prefabs、ui/Visuals、repo/ThirdParty（XTween 动画待落地）。
- 下游: bootstrap/CompositionRoot、tests/PlayMode。

## 数据与配置
- 展示元数据来自 `ExpeditionRules.catalog`（SO 注入）；时间/收益/数量/价值统计通过场景引用呈现。
- 视觉稿中的 `SLOTS` / `GEAR` / `RARITY` 常量是原型占位，正式值以 SO 与 v2 设计稿为准。

## 已知约束 / 坑
- delta「P1 战斗区重绘」已并入：250px 固定侧视战斗背景、左角色右怪物、血条与房间 chip 为覆盖层；挥剑/斩击/冲撞/受击动画。该证据是 HTML 原型（`node --check` 与 Edge headless 实测），**Unity 端实现未验证**；动画落地后才可让 `Expedition.UI` 引用 `XTween.Runtime`。
- delta「P1 场景页签与物品目录资产」已并入：时间、收益、背包/仓库页签、数量价值统计、继续深入按钮改场景引用；迁移前 32 EditMode / 6 PlayMode 通过，迁移后需重跑。
- `LootGrid` 6 列与 3px 间距硬编码；格子复用，调用方只应依赖 `OccupiedCount` 语义。
- P1 作为独立 UI 单元覆盖游戏视图的目标**未实现**，当前仍是场景内页面；见 `docs/specs/ui-rebuild-spec.md`。

## Links
- Parent: INDEX.md
