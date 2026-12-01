# Navigation

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
负责 P1 远征 / P2 角色 / P3 设置三页的切换与拖拽轴裁决。不负责各页内部控件与数据绑定。

## 关键路径
- `261128GJ/Assets/Scripts/UI/PageNavigator.cs` — 页面状态、页签、拖拽起止
- `261128GJ/Assets/Scripts/UI/PageScrollRect.cs` — `ScrollRect` 子类
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — Canvas 与页签骨架

## 核心符号
- `PageNavigator` (`PageNavigator.cs:7`) — `PageCount = 3`、`SelectPage(int)` (`:28`)、`CompleteSwipe(Vector2)` (`:39`)、`OnBeginDrag` (`:63`)、`OnEndDrag` (`:71`)、`Refresh` (`:82`)。
- `ShowExpedition()` / `ShowCharacter()` / `ShowSettings()` (`PageNavigator.cs:24`、`:25`、`:26`) — 分别跳到 P1/P2/P3。
- `DragAxis` — 1 横向 / 2 纵向 / 0 未决，需 1.35 倍 x/y 比值余量；`SwipePageOffset` — 横向位移 ≥ 64px × canvas scale 换一页。
- `PageScrollRect` (`PageScrollRect.cs:7`) — `LockAxis(PointerEventData)` (`:55`) 锁定轴向后纵向交给 `base`、横向交给 `navigator.CompleteSwipe`。

## 依赖关系
- 上游: UnityEngine.UI / EventSystems、bootstrap/Scene（Canvas 与页签）。
- 下游: bootstrap/CompositionRoot（页面路由）、ui/P1Expedition、ui/P2Character、ui/P3Settings、tests/EditMode、tests/PlayMode。

## 数据与配置
- 无配置文件；页数与阈值是 `PageNavigator` 常量。

## 已知约束 / 坑
- 三页硬编码，增页要同时改 `PageCount`、`pages`、`tabs` 及测试期望。
- 近斜向拖拽故意不换页，避免误触。
- 设计目标是把 P1/P2/P3 做成独立 UI 单元覆盖在游戏视图上；当前仍是单场景内三页，尚未拆分（见 `docs/specs/ui-rebuild-spec.md`，本页不重复其内容）。
- 文件从旧 UI 路径迁来，尚未首次编译验证。

## Links
- Parent: INDEX.md
