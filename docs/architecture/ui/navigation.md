# Navigation

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
负责 P1 远征 / P2 角色 / P3 设置三页的切换与拖拽轴裁决。不负责各页内部控件与数据绑定。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs` — 唯一分页器（轨道位移 + 圆点）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Game UI` 下 `Pages/Track/{P1,P2,P3}`、`Pages/Pager`

## 核心符号
- `PagePager` (`PagePager.cs`) — `CurrentPage`、`PageChanged`、`GoTo(int,bool)` (`:87`)、`SetPageEnabled(int,bool)` (`:104`)、`IsHorizontalGesture(Vector2)` (`:111`)，判据 `x > MinDrag(12f) && x > y * AxisRatio(1.4f)` (`:116`)。
- `verticalScrolls` (`ScrollRect[]`, `PagePager.cs:27`) — **当前唯一有效接线**，索引即页号；`Release...` 逻辑只停当前页 (`:189`–`:191`)。旧 `verticalScrollers` (`PageScrollRect[]`) 已删除。
- `GameBootstrapper.OnPageChanged(int)` (`GameBootstrapper.cs:261`) — 按 `PagePager.PageChanged` 切换三视图可见性。
- 视觉稿 (`docs/ui/expedition-anew-ui-mockup.html:898`–`:934`) — 手势常量来源；圆点 7px → 18px 金色高亮。

## 依赖关系
- 上游: UnityEngine.UI / EventSystems、bootstrap/Scene。
- 下游: bootstrap/CompositionRoot、ui/P1Expedition、ui/P2Character、ui/P3Settings、tests/EditMode、tests/PlayMode（41/41 + 8/8 通过）。

## 数据与配置
- 页数与手势阈值来自视觉稿常量；无独立配置文件。

## 已知约束 / 坑
- `PageNavigator` / `PageScrollRect` 已连同 `.meta` 删除，UI 层引用为 0；不要再引用这两个类型。
- 场景中残留空键 `verticalScrollers: []` (`ExpeditionPreview.unity:6783`) 属旧序列化残留、无对象引用，Unity 下次保存场景会丢弃；不要手工编辑 YAML。
- `IsHorizontalGesture` 是纵向 ScrollRect 的仲裁入口，改阈值需同步视觉稿与 EditMode 测试。
- 新接线必须写进 `verticalScrolls` 且索引与页号一致，否则对应页的滚动不会停止。

## Links
- Parent: INDEX.md
