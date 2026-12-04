# Screen Fit Math

> last-verified: 1a78b00 @ 2026-12-04（文件为工作区未提交新增，已按源码核对）

## 职责范围
定义单一导出比例（1280×2772，竖屏 9:19.5）的等比 contain 取景数学：由屏幕与目标尺寸算出归一化视口矩形。只做纯计算，不写 `Camera.rect`、不碰 UI 锚点、不读写文件，也不依赖 `UnityEngine`。

## 关键路径
- `261128GJ/Assets/Scripts/Core/Layout/ScreenFitMath.cs` — `NormalizedRect` 与 `ScreenFitMath`（namespace `ExpeditionAnew.Core`）
- `261128GJ/Assets/Tests/EditMode/ScreenFitMathTests.cs` — 9 条纯数学断言
- `261128GJ/docs/specs/export-resolution-spec.md` — 导出比例规范与 20 行分辨率对照表

## 核心符号
- `NormalizedRect` (`ScreenFitMath.cs:8`) — `readonly struct`，归一化视口 `(XMin,YMin)-(XMax,YMax)`；构造时逐分量 `Clamp01` 再保证 `max >= min`（`:15`–`:24`），读到的实例恒在 [0,1]。
- `NormalizedRect.Full` (`ScreenFitMath.cs:27`) — 全屏 `(0,0,1,1)`，所有非法输入兜底返回它。
- `NormalizedRect.Width` / `Height` (`ScreenFitMath.cs:29` / `:31`) — 归一化宽高，供 `Camera.rect` 直接使用。
- `NormalizedRect.Clamp01` (`ScreenFitMath.cs:33`) — NaN 归零、负值归 0、>1 归 1，其余原样返回。
- `ScreenFitMath.ComputeContainRect` (`ScreenFitMath.cs:62`) — 屏幕比目标宽 → 占满高度左右留黑（`:75`–`:80`）；比目标窄 → 占满宽度上下留黑（`:82`–`:87`）；相等 → 全屏（`:89`）。用 `double` 算比例避免 float 中间误差。
- `ScreenFitMath.IsPositiveFinite` (`ScreenFitMath.cs:92`) — `value > 0 && !NaN && !Infinity`，任一输入不满足即回全屏（`:65`–`:69`）。
- `ScreenFitMathTests.NonFiniteInputFallsBackToFullScreen` (`ScreenFitMathTests.cs:115`) — 屏幕与目标分别取 NaN / ±∞（含组合）断言回 `(0,0,1,1)`；其余 8 条覆盖满屏、左右/上下留黑、极端比例居中与等比、零/负输入。

## 依赖关系
- 上游: 无（仅 BCL；不引用任何运行时层）。
- 下游: ui/screen-letterbox.md（调用 `ComputeContainRect`）、tests/editmode.md（`ScreenFitMathTests`）。

## 数据与配置
- 目标比例由调用方传入（场景接线为 `targetWidth=1280`、`targetHeight=2772`），本模块内**没有**硬编码目标常量；规范真源见 `docs/specs/export-resolution-spec.md`。
- 逻辑设计区 430×932 与导出像素 1280×2772 的比例差 0.084%，规范判定可忽略；该结论不写进代码。

## 已知约束 / 坑
- 非法输入（0 / 负数 / NaN / 无穷）一律**静默回全屏**而不抛错：调用方若传错目标尺寸，画面会悄悄退化成拉伸满屏，必须靠测试与场景接线核对。
- `NormalizedRect` 构造钳制会掩盖越界参数（如 XMin > XMax 被压成零宽），调试异常矩形时先检查原始输入，不要只看构造结果。
- 保持零 `UnityEngine` 依赖：一旦引入 `Rect`/`Screen` 等类型，本文件就不能在纯 BCL 探针与 EditMode 中独立编译；层约束见 repo/asmdefs.md。
- 改 contain 算法会同时改变相机 rect 与 UI 锚点，必须重跑 9 条 EditMode 并对照三分辨率黑边截图（1280×2772 / 1080×2400 / 1080×1920），不能只改数学不验表现。

## Links
- Parent: INDEX.md
