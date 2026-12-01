# Scene

> last-verified: f5b892f @ 2026-12-02

## 职责范围
拥有已编写的场景、构建设置与序列化引用骨架。不实现 UI 细节（由 UI 预制体与视图脚本提供）。

## 关键路径
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — 主场景（原在 `Assets/Game/Scenes/`）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity.meta` — GUID `fa86e8d8cd87a4344a4e25a27ef4d96a`（迁移保持）
- `261128GJ/Assets/Scenes/SampleScene.unity` — 构建 index 1
- `261128GJ/ProjectSettings/EditorBuildSettings.asset` — 场景列表

## 核心符号
- `EditorBuildSettings.m_Scenes` (`EditorBuildSettings.asset:7`) — `ExpeditionPreview` index 0 (`:8`)、`SampleScene` index 1 (`:11`)。
- `Game UI` Canvas (`ExpeditionPreview.unity:1656`) — ScreenSpaceOverlay (`:1711`)、`m_SortingOrder: 10` (`:1724`)、GameObject `m_IsActive: 1` (`:1661`)；层级含 `Pages/Track/{P1,P2,P3}`、`Pages/Pager` (`:12199`)、`Overlays` (`:17340`，挂 ItemDetailSheet/CompareSheet/SettlementSheet)、`Bootstrapper` (`:15312`)。
- `Portrait Canvas` (`ExpeditionPreview.unity:14902`) — ScreenSpaceOverlay、`m_SortingOrder: 0` (`:14970`)、GameObject `m_IsActive: 0` (`:14907`)；legacy `PortraitSafeArea` 遗留，待清理。
- 页面节点 `P1` (`:8764`)、`P2` (`:10289`)、`P3` (`:14474`)、`Pages` (`:11647`)、`Track` (`:16495`) — 由 `PagePager` 位移切换。
- `m_configObjects` (`EditorBuildSettings.asset:14`) — Input System 动作资源 GUID `052faaac586de48259a63d0c4782560b`。

## 依赖关系
- 上游: 无（人工编写内容）。
- 下游: bootstrap/CompositionRoot（绑定全部引用）、ui/Navigation（PagePager）、ui/P1Expedition / P2 / P3、tests/PlayMode（按精确路径加载，迁移中）。

## 数据与配置
- 场景 GUID `fa86e8d8cd87a4344a4e25a27ef4d96a` 必须稳定——构建设置与 PlayMode 测试引用它。
- `GameBootstrapper` 的序列化引用（规则 TextAsset、catalog SO、三视图、pager、三弹层、rootGroup）见 bootstrap/composition-root.md。

## 已知约束 / 坑
- 通过 Unity Editor 编辑场景，不要手改 YAML；场景约 7700 行，手改易造成悬空 `fileID`。
- Legacy UI（`ExpeditionSession` 等）仍绑定在场景中，与新视图并存；`Portrait Canvas` 未启用，属待清理状态（见 repo/layout.md「已知债务」）。
- 重命名 `GameBootstrapper` 的序列化字段会静默解绑场景，必须在同一次改动里同步场景。
- PlayMode 按精确路径加载场景；再次移动或改名会打断测试。PlayMode 目前正按新 UI 迁移，尚未通过。
- 场景结构由审计核对（双 Canvas、节点路径、排序顺序）；端到端行为未由 PlayMode 覆盖。

## Links
- Parent: INDEX.md
