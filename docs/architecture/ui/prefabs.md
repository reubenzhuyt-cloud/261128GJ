# UI Prefabs

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
定义四类可复用 UI 预制体的契约：仓库格、物品详情表、穿戴对比表、结算表。只写契约与复用边界，不实现各页业务逻辑。

## 关键路径
- `261128GJ/Assets/Prefabs/UI/` — 目标目录（**当前为空，0 个预制体**）
- `261128GJ/Assets/Scripts/UI/LootGrid.cs` — 仓库格现有运行时实现
- `docs/ui/expedition-anew-ui-mockup.html` — 四类面板的视觉稿

## 核心符号
- 仓库格契约 — 输入 `Dictionary<string,int>` + `ExpeditionRules`，输出点选 `OnItem(id, qty)`；现由 `LootGrid.Show` (`LootGrid.cs:60`) 实现，`OccupiedCount` (`:31`)。
- 物品详情表契约 — `#itemSheet` (`expedition-anew-ui-mockup.html:829`)：图标/稀有度/属性表/描述/关闭；现由 `ExpeditionChoices.ShowItem` (`ExpeditionChoices.cs:181`) 运行时搭建。
- 穿戴对比表契约 — `#cmpSheet` (`expedition-anew-ui-mockup.html:842`)：当前/候选两侧属性、战力差、放弃/穿戴；现由 `ExpeditionChoices.Compare` (`:215`) 搭建。
- 结算表契约 — `#sheet` (`expedition-anew-ui-mockup.html:815`)：结果标题、说明、战利品列表、回家/重开；现由会话控制器结果面板处理。
- `docs/specs/ui-rebuild-spec.md` — 另一 agent 正在编写的 UI 构建规范，本页只引用不复制。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md、ui/Visuals。
- 下游: ui/P1Expedition、ui/P2Character、ui/P3Settings、tests/PlayMode。

## 数据与配置
- 预制体应只依赖注入的数据与规则，不持有游戏状态；`.meta` GUID 需提交且保持稳定。

## 已知约束 / 坑
- 四类预制体**未实现**；目录已存在但为空。不得为不存在的资产编造 GUID 或 `file:line` 锚点。
- 当前功能由代码运行时搭建（`ExpeditionChoices` 的 `Sheet`/`Label`/`ButtonAt` 辅助方法，`:171`、`:239`、`:246`），迁移到预制体时需保持 PlayMode 测试依赖的按钮文本。
- 只有本页描述预制体契约；P1/P2/P3 只描述组合与状态，避免双写。
- 目录已落到磁盘但未提交、未编译验证。

## Links
- Parent: INDEX.md
