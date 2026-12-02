# Debug Probes

> last-verified: 5dbaf0c @ 2026-12-02

## 职责范围
拥有编辑器内的布局占位块（Debug Placeholders）与其总开关。只在 Editor 生效，不进 Player 构建；不参与运行期布局。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Debug/DevOverlayToggle.cs` — 整文件 `#if UNITY_EDITOR` 的总开关
- `261128GJ/Assets/Scripts/UI/Debug/LayoutProbe.cs` — `DevOnlyLayout`（静态工具）与 `LayoutProbe` 组件
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — 每页一个 `Debug Placeholders` 父节点

## 核心符号
- `DevOverlayToggle` — `SetAll(bool)` 与 `Tools/Debug/{Show,Hide,Toggle} Layout Placeholders` 菜单，按名字批量开关所有 `Debug Placeholders`；Player 构建不编译。
- `LayoutProbe` (`LayoutProbe.cs:34`) — 探针组件；`DevOnlyLayout` (`LayoutProbe.cs:10`) — 编辑器侧辅助。
- 9 个探针：P1 4 个（430×34 / 100×100 / 48×48 / 96×96）、P2 3 个（96×96 / 300×32 / 100×100）、P3 2 个（300×32 / 200×60），洋红 α0.30 + 静态 `SizeLabel`，`raycastTarget=false`，父节点默认 `SetActive(false)`。

## 依赖关系
- 上游: UnityEngine.UI（仅 Editor 编译）。
- 下游: 无运行时下游；截图脚本（`Assets/Editor/UiScreenshotRunner.cs`）需要时手动开启。

## 数据与配置
- 探针尺寸直接写在场景里，无配置文件。

## 已知约束 / 坑
- P2 的 `Debug Placeholders` 必须挂在 `/P2/Viewport` 下，不能放进 `EquipCard`（带 `VerticalLayoutGroup`+`ContentSizeFitter`），否则探针进入布局组参与排版。
- 探针默认关闭；截图/验收需先跑 `Tools/Debug/Show Layout Placeholders`。
- `DevOverlayToggle` 与 `LayoutProbe` 都在 `#if UNITY_EDITOR` 下，Player 构建里不存在，不要从运行时代码引用。

## Links
- Parent: INDEX.md