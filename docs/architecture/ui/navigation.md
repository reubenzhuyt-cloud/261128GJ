# Navigation

> last-verified: f5b892f @ 2026-12-02

## 职责范围
负责 P1 远征 / P2 角色 / P3 设置三页的切换与拖拽轴裁决。不负责各页内部控件与数据绑定。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs` — 新分页器（轨道位移 + 圆点）
- `261128GJ/Assets/Scripts/UI/PageNavigator.cs`、`PageScrollRect.cs` — legacy 分页器，待删除
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Game UI` 下 `Pages/Track/{P1,P2,P3}`、`Pages/Pager`

## 核心符号
- `PagePager` (`PagePager.cs`) — `CurrentPage`、`PageChanged`、`GoTo(int,bool)`、`SetPageEnabled(int,bool)`、`IsHorizontalGesture(Vector2)`（给纵向 ScrollRect 的轴仲裁契约）；常量 MinDrag 12f / AxisRatio 1.4f / EdgeFactor 0.3f / VelocityThreshold 0.45f / CommitFraction 0.18。
- `GameBootstrapper.OnPageChanged(int)` (`GameBootstrapper.cs:261`) — 按 `PagePager.PageChanged` 切换三视图可见性。
- `PageNavigator` (`PageNavigator.cs:7`) — legacy，仍绑定在场景中，待删除。`PageScrollRect` (`PageScrollRect.cs:7`) 同理。
- 视觉稿 (`docs/ui/expedition-anew-ui-mockup.html:898`–`:934`) — 新手势常量来源。

## 依赖关系
- 上游: UnityEngine.UI / EventSystems、bootstrap/Scene。
- 下游: bootstrap/CompositionRoot、ui/P1Expedition、ui/P2Character、ui/P3Settings、tests/PlayMode（迁移中）。

## 数据与配置
- 页数与手势阈值来自视觉稿常量；圆点 7px → 18px 金色高亮。

## 已知约束 / 坑
- 新分页器与 legacy `PageNavigator`/`PageScrollRect` 并存；删除 legacy 前不要重复绑定输入。
- `IsHorizontalGesture` 是纵向 ScrollRect 的仲裁入口，改动手势阈值需同步视觉稿与测试。
- PlayMode 测试仍按 legacy UI 编写，正在迁移，尚未通过。

## Links
- Parent: INDEX.md
