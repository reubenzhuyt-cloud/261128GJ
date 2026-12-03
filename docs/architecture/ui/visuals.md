# Visual Assets

> last-verified: f85dd6c(工作区) @ 2026-12-04

## 职责范围
管理 UI 贴图目录、主题令牌与物品图标目录约定。原来的安全区锚定与像素肖像组件（`PortraitSafeArea` / `CombatPortrait`）已随 legacy UI 删除；本页不再描述已不存在的类。

## 关键路径
- `261128GJ/Assets/Textures/UI/` — UI 贴图目录（新增贴图需带 `.meta`）
- `261128GJ/Assets/Textures/Icon/` — 物品大图（256²，66 张，Sprite/Single/PPU100/无 mipmap）
- `261128GJ/Assets/Textures/Icon_64/` — 物品缩略图（64²，66 张，`maxTextureSize=64`）
- `261128GJ/Assets/Textures/Level/`、`261128GJ/Assets/Textures/Utility/` — 关卡与通用遮罩贴图
- `261128GJ/Assets/Scripts/UI/Common/UiTheme.cs` — 当前视觉令牌与稀有度映射的唯一来源
- `261128GJ/Assets/Prefabs/UI/` — 视图预制体（清单见 ui/prefabs.md）

## 核心符号
- `UiTheme` (`Common/UiTheme.cs`) — 颜色、稀有度 1..5 映射、圆角与字号，数值取自 `docs/ui/expedition-anew-ui-mockup.html`；含高对比令牌 `TextOnLight` (#2c2721)、`TextMutedOnLight` (#6b6154)、`TextFaintOnLight` (#8a7f6d，仅大字可用)。新增 `GridColumns = 8`（`:49`，列数上限）与关卡三态 `StageActive #3fd05a`/`StageDone #d8b866`/`StagePending #6b6154`（`:53`–`:57`）。
- 对比度实测（WCAG 相对亮度，#fffdf8 底）：14.56:1 / 5.97:1 / 3.87:1。
- 已删除：`PortraitSafeArea.CalculateAnchors`、`CombatPortrait.Attach/Flash`；不得再引用这些符号或 `Portrait Canvas`。

## 依赖关系
- 上游: 视觉稿 `docs/ui/expedition-anew-ui-mockup.html`；不引用 core/ 任何类型。
- 下游: ui/p1-expedition.md、ui/p2-character.md、ui/p3-settings.md、ui/prefabs.md、ui/sheets.md、ui/storage-grid.md。

## 数据与配置
- 新增颜色/字号令牌只加在 `UiTheme`，不要散落在视图脚本里。
- UI 贴图放在 `261128GJ/Assets/Textures/UI/`；物品图标放 `Icon/` 与 `Icon_64/`。`.meta` GUID 必须提交并保持稳定。
- `Icon/` 与 `Icon_64/` 必须一一对应（按文件名与分类），两套各 66 张、零孤儿。`Icon/` 下 PNG 的 importer 为 Sprite/Single/PPU100/alphaIsTransparency/Bilinear/Clamp/无 mipmap（`.meta` 中 `textureType: 8`/`spriteMode: 1`/`spritePixelsToUnits: 100`）。

## 已知约束 / 坑
- XTween 由 `Common/UiTween.cs` 统一门面；本模块不直接引用第三方程序集。
- `Portrait Canvas` 已删除（连同 91 个对象）；不要再写依赖它的锚定逻辑。
- 颜色改动的对比度需按 WCAG 复算；`TextFaintOnLight` 只能用于大字。
- 图标贴图的 importer 类型错误会导致 `LoadAssetAtPath<Sprite>` 落空、SO 图标引用失效；改 importer 必须保持 GUID 与文件名。

## Links
- Parent: INDEX.md