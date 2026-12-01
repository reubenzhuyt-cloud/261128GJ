# Visual Adaptors

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
负责表现层适配：安全区/竖屏锚定与像素肖像渲染，以及 UI 贴图目录。既不触碰游戏状态，也不定义游戏规则。

## 关键路径
- `261128GJ/Assets/Scripts/UI/PortraitSafeArea.cs` — 锚定与字体选择
- `261128GJ/Assets/Scripts/UI/CombatPortrait.cs` — `MaskableGraphic` 像素画
- `261128GJ/Assets/Textures/UI/` — UI 贴图目录（当前为空）

## 核心符号
- `PortraitSafeArea` (`PortraitSafeArea.cs:7`) — `Awake` (`:14`)、`LateUpdate` (`:27`)、`UpdateAnchors` (`:45`)；从 `Screen.safeArea` 重算锚点，面板宽度上限为安全区高度的 70%。
- `CalculateAnchors(Rect, Vector2)` (`PortraitSafeArea.cs:35`) — 纯函数，返回归一化锚点。
- `CombatPortrait` (`CombatPortrait.cs:7`) — `Traveler` (`:9`) / `Shadow` (`:13`) 9×9 字符图。
- `CombatPortrait.Attach(Text,bool)` (`CombatPortrait.cs:20`) — 给标签挂 36×36 图形；`Flash()` (`:36`) — 0.16s 非缩放白闪；`OnPopulateMesh` 直接生成 quad 保证小数缩放清晰。

## 依赖关系
- 上游: UnityEngine.UI、宿主 OS 字体；不引用 core/ 任何类型。
- 下游: ui/P1Expedition（肖像挂载）、tests/EditMode（锚点数学）、tests/PlayMode（场景字体校验）。

## 数据与配置
- 字体候选：Microsoft YaHei、PingFang SC、Noto Sans CJK SC、Noto Sans SC、Arial（`PortraitSafeArea.cs:17`）。
- UI 贴图放在 `261128GJ/Assets/Textures/UI/`，当前为空；新贴图需保留 `.meta` GUID。

## 已知约束 / 坑
- CJK 字形覆盖依赖宿主 OS；PlayMode 断言解析出的字体含「远」字。
- 面板宽度封顶为安全区高度 70%，宽屏设备仍保持竖屏比例。
- XTween 动画落地后由 ui/P1Expedition 引用 `XTween.Runtime`；本模块不直接引用第三方程序集。
- 本页文件从旧 UI 路径迁来，尚未首次编译验证。

## Links
- Parent: INDEX.md
