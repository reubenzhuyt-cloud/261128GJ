# P2 Character

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
负责角色页：装备槽位、装备对比/穿戴、属性加点、藏身处设施。只发起 `ExpeditionGame` 的成长操作，不自行改模型或写存档。

## 关键路径
- `261128GJ/Assets/Scripts/UI/ExpeditionChoices.cs` — 装备格、对比与穿戴
- `261128GJ/Assets/Scripts/UI/DailyExpeditionControls.cs` — 正式模式策略/设施控件
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿（`#p2`、`.equip-panel`、`#attrGrid`、`#facGrid`）

## 核心符号
- `ExpeditionChoices.BuildGear()` (`ExpeditionChoices.cs:151`) — 装备槽与仓库装备格，按 `slot`/`value` 排序。
- `ExpeditionChoices.ShowItem(string,int)` (`:181`)、`Compare(string)` (`:215`)、`Sheet(string,int)` (`:171`)、`Close()` (`:180`) — 物品详情与穿戴对比覆盖层。
- `DailyExpeditionControls.OpenPolicy()` (`DailyExpeditionControls.cs:69`)、`OpenReports()` (`:125`)、`ShowReports(int,bool)` (`:127`) — 正式模式策略与战报。
- 视觉稿槽位 `SLOTS` (`expedition-anew-ui-mockup.html:967`)：weapon/head/chest/legs/feet；`EQUIP` (`:1435`)、对比表 `#cmpSheet` (`:842`)。

## 依赖关系
- 上游: core/domain-types.md、core/rules-model.md、data/item-catalog.md、gameplay/RunSimulation、gameplay/DailyLoop、ui/Navigation、ui/Prefabs。
- 下游: bootstrap/CompositionRoot、tests/PlayMode。

## 数据与配置
- 装备槽与属性来自 SO 目录与 `ExpeditionRules`；正式设施/加点口径见 v2 设计稿 §3.2。

## 已知约束 / 坑
- 视觉稿早期 `off/护手` 笔误已修为 `weapon/武器`（SLOTS、EQUIP、GEAR g8/g9 同步，新增新手短剑 g9）；**以 v2 设计稿与当前 HTML 为准**。
- 原 `ExpeditionChoices` 把 P1/P2/P3 控件混在一个类里；独立 P2 单元**未实现**，当前是 partial 拆分过渡态。
- PlayMode 测试按生成按钮文本定位（如「雾行头盔  120」「穿戴」），改文案会打断测试。
- 本页文件从旧 UI 路径迁来，尚未首次编译验证。

## Links
- Parent: INDEX.md
