# Screen Letterbox

> last-verified: 1a78b00 @ 2026-12-04（脚本与场景接线为工作区未提交改动，已按源码核对）

## 职责范围
运行时把画面锁在单一导出比例 1280×2772：按 contain 矩形写 `Camera.rect`，并把 `Pages`/`Overlays` 两个全屏根节点的 stretch 锚点收窄到同一矩形。不构造对象、不改材质、不接 UI 动画；不负责黑背景相机（场景资产），也不做规则计算。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Common/ScreenLetterbox.cs` — 唯一运行时组件（namespace `ExpeditionAnew.UI`）
- `261128GJ/Assets/Scripts/Core/Layout/ScreenFitMath.cs` — 纯数学 `ComputeContainRect`（见 core/screen-fit-math.md）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Game UI` 上的挂载与序列化引用（场景侧见 bootstrap/scene.md）
- `261128GJ/Assets/Tests/EditMode/ScreenFitMathTests.cs` — 数学侧 9 条断言
- `docs/evidence/ui/letterbox-{1280x2772,1080x2400,1080x1920}.png` — 三分辨率黑边截图

## 核心符号
- `ScreenLetterbox` (`ScreenLetterbox.cs:19`) — `sealed MonoBehaviour`、`[DisallowMultipleComponent]`；**无 ExecuteAlways**，纯运行时。
- 序列化字段 `renderCamera` (`:22`)、`viewportRoots` (`:25`)、`targetWidth=1280` (`:28`)、`targetHeight=2772` (`:31`) — 场景注入；留空/为 null 时只 `Debug.LogError` 并跳过，不补建对象。
- `Start` (`:41`) — 启动期唯一的 `Apply()` 入口，恰好应用一次（已删 `OnEnable` 重复入口）。
- `Update` (`:46`) — 屏宽/高、目标宽/高变化，或 `renderCamera`/`viewportRoots` 引用身份、`RootCount` 变化时才重算（`:50`–`:64`），不深比较内容。
- `Refresh` (`:73`) — 公开强制应用一次；验证时用它触发 `Update` 的轮询分支，**未**做真机窗口热切换（live resize）。
- `Apply` (`:78`) — 先缓存脏检查快照（`:80`–`:86`），再调 `ScreenFitMath.ComputeContainRect` (`:88`)；相机侧写 `renderCamera.rect` (`:97`)，UI 侧写各根 `anchorMin`/`anchorMax` 与 `offsetMin=offsetMax=0` (`:116`–`:119`)。
- `RootCount` (`:123`) — null 数组返回 `-1`，用于引用变化检测。

## 依赖关系
- 上游: core/screen-fit-math.md（`ComputeContainRect`）、bootstrap/scene.md（场景挂载与序列化引用）。
- 下游: 无（只作用于场景已有对象，不向其他模块暴露类型）。

## 数据与配置
- 目标比例 1280×2772、CanvasScaler Expand 430×932，规范见 `docs/specs/export-resolution-spec.md`；`ProjectSettings.asset` 默认分辨率同为 1280×2772（详见 bootstrap/scene.md）。
- 场景基线：`GameCamera.rect=(0,0,1,1)`，`Pages`/`Overlays` 锚点 (0,0)-(1,1) 零偏移；留黑完全由运行时计算。
- 验证记录：Unity 编译 0 error / 0 warning；`ScreenFitMathTests` 9/9（含非有限输入）；截图 1280×2772 无黑边、1080×2400 上下各约 30px、1080×1920 左右各约 97px；PlayMode 10 passed / 2 failed（其他 agent 未提交的 WIP）/ 1 skipped（`DropDownLayer` 未激活）。

## 已知约束 / 坑
- 引用缺失（相机或根节点为 null）只 `Debug.LogError` + 跳过，绝不静默补建——与 AGENTS.md §9 一致；看到黑边缺失先查 Console 与 Inspector 引用。
- 只写 `Camera.rect` 与已有根节点锚点；给黑背景相机加 AudioListener、或让 `cullingMask!=0`，会造成双重音频监听 / 世界层被黑相机渲染（见 bootstrap/scene.md）。
- 不要给本组件加 `ExecuteAlways`：编辑器反复加载场景会写脏 Scene；场景内必须保持中性全屏基线，否则运行时收窄与烘焙黑边叠加。
- 黑边只在 GameCamera 覆盖的世界层与 Overlay Canvas 上生效；H5 宿主页面仍需把页面背景设为 `#000`，WebGL 无自定义模板（见 export-resolution-spec）。
- 改动 `Apply`/`Update` 需复测三分辨率截图，并显式调用 `Refresh()` 覆盖轮询分支；仅凭真机截图不能证明 live resize 已验证。

## Links
- Parent: INDEX.md
