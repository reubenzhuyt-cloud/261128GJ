# Visual Assets

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
管理 UI 贴图目录与视觉资源约定。原来的安全区锚定与像素肖像组件（`PortraitSafeArea` / `CombatPortrait`）已随 legacy UI 删除；本页不再描述已不存在的类。

## 关键路径
- `261128GJ/Assets/Textures/UI/` — UI 贴图目录（新增贴图需带 `.meta`）
- `261128GJ/Assets/Scripts/UI/Common/UiTheme.cs` — 当前视觉令牌与稀有度映射的唯一来源
- `261128GJ/Assets/Prefabs/UI/` — 视图预制体（清单见 ui/prefabs.md）

## 核心符号
- `UiTheme` (`Common/UiTheme.cs`) — 颜色、稀有度 1..5 映射、圆角与字号，数值取自 `docs/ui/expedition-anew-ui-mockup.html`；含高对比令牌 `TextOnLight` (#2c2721)、`TextMutedOnLight` (#6b6154)、`TextFaintOnLight` (#8a7f6d，仅大字可用)。
- 对比度实测（WCAG 相对亮度，#fffdf8 底）：14.56:1 / 5.97:1 / 3.87:1。
- 已删除：`PortraitSafeArea.CalculateAnchors`、`CombatPortrait.Attach/Flash`；不得再引用这些符号或 `Portrait Canvas`。

## 依赖关系
- 上游: 视觉稿 `docs/ui/expedition-anew-ui-mockup.html`；不引用 core/ 任何类型。
- 下游: ui/P1Expedition、ui/P2Character、ui/P3Settings、ui/Prefabs。

## 数据与配置
- 新增颜色/字号令牌只加在 `UiTheme`，不要散落在视图脚本里。
- UI 贴图放在 `261128GJ/Assets/Textures/UI/`；`.meta` GUID 必须提交并保持稳定。

## 已知约束 / 坑
- XTween 由 `Common/UiTween.cs` 统一门面；本模块不直接引用第三方程序集。
- `Portrait Canvas` 已删除（连同 91 个对象）；不要再写依赖它的锚定逻辑。
- 颜色改动的对比度需按 WCAG 复算；`TextFaintOnLight` 只能用于大字。
- 最终状态 0 error / 0 warning、PlayMode 8/8 通过。

## Links
- Parent: INDEX.md
