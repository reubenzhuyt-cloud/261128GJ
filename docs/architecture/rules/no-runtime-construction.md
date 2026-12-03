# No Runtime Construction

> last-verified: 工作区(未提交) @ 2026-12-03

## 职责范围
记录 AGENTS.md §9 的跨层硬约束：游戏内一切可见对象必须在场景或预制体资产里预先存在。本页只描述约定与判例，不负责条目执行（由各层模块文档落实）。不适用于非可见诊断对象。

## 关键路径
- `AGENTS.md:99` — §9 原文（白名单、禁止项、落地要求、判例）
- `261128GJ/Assets/Scripts/UI/World/BattleStageView.cs` — 判例：3 个怪物槽位与血条全用 `[SerializeField]` 引用场景节点
- `261128GJ/Assets/Scripts/UI/P1/StageProgressView.cs` — 判例：进度块改为场景写入器
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — 判例：`WireBattleStage()` 只注入引用，缺引用 `LogError` 跳过

## 核心符号
- `BattleStageView.MonsterSlot` (`BattleStageView.cs:78`) / `BarView` (`:43`) — 场景节点的可序列化引用容器；`slots` (`:98`) 与 `heroBar` (`:111`) 均由 Inspector 注入。
- `BattleStageView.ValidateSlots()` (`BattleStageView.cs:303`) — 引用不全时 `GameLog.Error` 一次并返回 false，跳过表现，不 fallback 建对象。
- `StageProgressView.Apply(in P1View.P1Snapshot)` (`StageProgressView.cs:116`) — 纯写入：赋值/`SetActive`/改色/改 `localScale`；缺引用 `GameLog.Error` 一次 (`:277`)。
- `GameBootstrapper.WireBattleStage()` (`GameBootstrapper.cs:367`) — 只接场景引用；`battleStage` 为 null 走 `Warn` 跳过 (`:369`)。

## 依赖关系
- 上游: AGENTS.md §9（规范权威）。
- 下游: ui/world.md、ui/p1-expedition.md、bootstrap/composition-root.md；所有会写可见对象的模块。

## 数据与配置
- 可视元素先在场景或 `261128GJ/Assets/Prefabs/` 下做好资产，再用 `[SerializeField]` 注入。
- 位置与缩放由场景摆放决定；代码里的坐标/缩放只能作为可选自动排布兜底且默认关闭（如 `BattleStageView.autoLayout = false`，`BattleStageView.cs:101`）。

## 已知约束 / 坑
- 允许的运行时操作只有四类：`SetActive(true/false)` 控制显隐；换贴图/材质/颜色（MPB 写 `_MainTex`/`_MainTex_ST`/`_Color` 或换材质）；播放已有帧动画（`SpriteFrameAnimator`）；`Instantiate` 已在 `Assets/Prefabs/` 下的预制体并挂到明确父节点。
- 禁止：`new GameObject(...)`、`CreatePrimitive`、运行时拼 `MeshFilter`/`MeshRenderer`/`Collider`、代码构建 UI 层级、给可视对象 `AddComponent` 补渲染/UI 组件、引用为 null 时兜底生成占位物、用 `Resources.Load` 拿预制体。
- 引用为 null 就 `Debug.LogError`（经 `GameLog.Error`）并跳过表现，不得静默补建——这是唯一的缺失处理路径。
- 例外只有非可见诊断对象（如截图用的临时 `RenderTexture`、临时相机参数覆盖），必须 `finally` 还原或释放；见 `UiScreenshotRunner.CaptureWorld`（经 ui/debug-probes.md）。
- 判例：`BattleStageView` 的槽位必须引用 `/Game/P1/Enemy1`、`Enemy1 (1)`、`Enemy1 (2)`；`StageProgressView` 若运行时拼标签与符号属违规，必须改为场景占位。
- 跳字/掉落池（ui/floating-text.md）的 `Rent()`/`RentDrop()` 只 `Instantiate` 已有 `FloatingText.prefab`/`DropDown.prefab` 并挂到序列化 `layer`/`dropLayer`，播完 `SetActive(false)` 回收；`DropDownView` 自写重力积分，不建 Rigidbody/Collider。缺引用 `GameLog.Error` 后跳过，不兜底补建。
- 曾存在的 `GameBootstrapper.EnsureBattleStage()`（运行时 `new GameObject` + `AddComponent`）已删除；不要恢复。世界层兜底 `EnsureWorldLayer()` 建的是空宿主 + `GameManager`（非可见对象），不属于本约定的禁止范围。

## Links
- Parent: INDEX.md
