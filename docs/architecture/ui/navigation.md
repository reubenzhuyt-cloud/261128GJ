# Navigation

> last-verified: c3cfc57 @ 2026-12-04

## 职责范围
负责 P1 远征 / P2 角色 / P3 设置三页的切换、拖拽轴裁决与连续过渡视觉。不负责各页内部控件与数据绑定，也不写页面以外的 `interactable`/`blocksRaycasts`。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs` — 唯一分页器（轨道位移 + 圆点）
- `261128GJ/Assets/Scripts/UI/Navigation/PagePagerMath.cs` — 手势归属/让路纯函数
- `261128GJ/Assets/Tests/EditMode/PagePagerMathTests.cs` — 纯函数断言
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Game UI` 下 `Pages/Track/{P1,P2,P3}`、`Pages/Pager`

## 核心符号
- `PagePager` (`PagePager.cs`) — `CurrentPage`、`PageChanged`、`GoTo(int,bool)` (`:563`)/`GoTo(int,bool,float)` (`:572`)、`IsDragging` (`:217`)、`CancelGesture()` (`:1026`)、`IsHorizontalGesture(Vector2)` (`:780`)。
- `PageBinding` (`PagePager.cs`, 内嵌 `[Serializable]`) — `{ int page; RectTransform root; CanvasGroup group; ScrollRect scroll; }[]` 显式页号绑定，取代旧 `pageGroups[]`/`verticalScrolls[]` 的「下标即页号」；旧数组仅作 `EnsureBindings` 一次性迁移源。
- `ApplyTransitionVisuals()` (`PagePager.cs`) — 由 `track.anchoredPosition.x` 推导 progress，出页 `1-SmoothStep(t)`、入页 `max(SmoothStep(t),0.35t)`；`interactable`/`blocksRaycasts` 只在 `PageBinding.group` 上按 `alpha ≥ 0.5` 写入。`Tuning.MaxEdgeOverpull = 0` (`:129`) 封顶首尾越界位移（原 0.3 会露背景），`Resist` (`:1805`) 用 `Mathf.Min(resisted, cap)`；`GoTo` 与 `IsHorizontalGesture` (`:1397`) 未改。
- `PagePagerMath` (`PagePagerMath.cs:16`) — 纯函数 `IsScrollable` (`:29`，高度读不到即 0 时按「可滚」处理)、`HasRoomToward` (`:40`，uGUI 归一化 1=顶部)、`ShouldScrollTakeVertical` (`:57`，内容矮于视口不归 ScrollRect；elastic 贴边仍归它；钳制按方向余量)、`ShouldScrollTakeHorizontal` (`:83`)。`PagePager` 的 `ResolveOwner(GameObject,out ScrollRect)` (`:1432`) 同一次上溯给出归属与接手滚动器，裸 `Graphic` 跳过继续上溯（修 P2 卡片挡住纵向手势的根因）；`ScrollTakesVertical` (`:1485`)、`ScrollForPage` (`:1847`) 兜底，全空 `WarnAlways` 一次；`GestureOwner.HorizontalScroll` (`:188`) 让路横向滚动条。
- `IsGestureBlocked` (`PagePager.cs:376`) — 唯一权威为 `SheetBase.OpenCount > 0`（任一弹层打开即屏蔽手势），旧的 `blockingSheets`/`blockCount` 已删除，新增弹层继承 `SheetBase` 即自动生效。
- `AdvanceGestureGuard(float)` (`:346`) / `Tuning.MaxGuardStep` (`:125`，`0.25s`) — 陈旧手势守卫逐帧累计静默时长，在 `OnBeginDrag`/`OnDrag` 清零；判据优先取 uGUI 的 `PointerEventData`，拿不到才退到 Input System（无 legacy `Input.*`）。
- `GameBootstrapper.OnPageChanged(int)` (`GameBootstrapper.cs:276`) — 按 `PagePager.PageChanged` 切换三视图可见性；圆点改走 `CmdGoToPage(int)` (`GameBootstrapper.cs:339`)。
- 视觉稿 (`docs/ui/expedition-anew-ui-mockup.html:898`–`:934`) — 手势常量来源；圆点 7px → 18px 金色高亮。

## 依赖关系
- 上游: UnityEngine.UI / EventSystems、Unity.InputSystem、bootstrap/scene.md。
- 下游: bootstrap/composition-root.md、ui/p1-expedition.md、ui/p2-character.md、ui/p3-settings.md、tests/editmode.md、tests/playmode.md。

## 数据与配置
- 页数与手势阈值来自视觉稿常量；无独立配置文件。

## 已知约束 / 坑
- `PageNavigator` / `PageScrollRect` 已连同 `.meta` 删除，UI 层引用为 0；不要再引用这两个类型。
- `WireDots` 已整体删除；圆点点击由持久监听器 `CmdGoToPage(int)` + 可选 `dotPages[]` 驱动，恢复视图内订阅会双触发。
- `Expedition.UI.asmdef` 引用 `Unity.InputSystem`（AGENTS.md §1 已允许）；legacy `UnityEngine.Input.*` 禁止使用——handler 内与守卫中一律用 Input System 或 uGUI 事件数据。
- `PagePager.Tuning` (`PagePager.cs:84`) 是 `private static class`，成员全部是 `const`（如 `MaxEdgeOverpull = 0f` `:129`、`HorizontalDrag = 8f` `:90`），**不是 `[SerializeField]`**；手势调参是已裁定豁免，不属 AGENTS §3 的玩法数值（玩法数值仍在 `ExpeditionRules.json`），不要当缺陷修。
- 手势阈值（起点 8px、轴比 1.25、24px 单次轴重估、甩动或 0.25 页距离提交）是回归重点，改阈值需同步视觉稿与 EditMode 测试。
- 场景中残留空键 `verticalScrollers: []` 属旧序列化残留、无对象引用，Unity 下次保存场景会丢弃；不要手工编辑 YAML。

## Links
- Parent: INDEX.md