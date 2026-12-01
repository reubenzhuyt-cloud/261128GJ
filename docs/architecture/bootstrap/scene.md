# Scene

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
拥有已编写的场景、构建设置与序列化引用骨架。不实现 UI 细节（由 UI 预制体与视图脚本提供）。

## 关键路径
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — 主场景（原在 `Assets/Game/Scenes/`）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity.meta` — GUID `fa86e8d8cd87a4344a4e25a27ef4d96a`（迁移保持）
- `261128GJ/Assets/Scenes/SampleScene.unity` — 构建 index 1
- `261128GJ/ProjectSettings/EditorBuildSettings.asset` — 场景列表

## 核心符号
- `EditorBuildSettings.m_Scenes` (`EditorBuildSettings.asset:7`) — `ExpeditionPreview` index 0 (`:8`)、`SampleScene` index 1 (`:11`)。
- **四个场景根**：`Background Camera` (`ExpeditionPreview.unity:1802`)、`EventSystem` (`:6374`)、`Game UI` (`:939`)、`XTween Manager` (`:7631`)；`missingScripts = 0`。
- `Game UI` Canvas — `Pages/Track/{P1,P2,P3}`、`Pages/Pager`、`Overlays`（挂 ItemDetailSheet/CompareSheet/SettlementSheet）、`Bootstrapper`；`verticalScrolls` 为当前分页滚动接线 (`:6784`)。
- `XTween Manager` — `XTween_Manager` 单例节点，`DontDestroyOnLoad`、`[DefaultExecutionOrder(-100)]`；所有 UI tween 的前置条件（见 repo/third-party.md）。
- `Portrait Canvas` 已删除（连同 91 个对象）；旧 `PageNavigator`/`PageScrollRect` 类型引用为 0。
- `m_configObjects` (`EditorBuildSettings.asset:14`) — Input System 动作资源 GUID `052faaac586de48259a63d0c4782560b`。

## 依赖关系
- 上游: 无（人工编写内容）。
- 下游: bootstrap/CompositionRoot（绑定全部引用）、ui/Navigation（PagePager）、ui/P1Expedition / P2 / P3、tests/PlayMode（按精确路径加载，8/8 通过）。

## 数据与配置
- 场景 GUID `fa86e8d8cd87a4344a4e25a27ef4d96a` 必须稳定——构建设置与 PlayMode 测试引用它。
- `GameBootstrapper` 的序列化引用（规则 TextAsset、catalog SO、三视图、pager、三弹层、rootGroup）见 bootstrap/composition-root.md。
- 场景必须保留 `XTween Manager`，且 `Assets/SevenStrikeModules/XTween/Resources/Config/XTweenConfigData.json` 必须存在。

## 已知约束 / 坑
- 通过 Unity Editor 编辑场景，不要手改 YAML；手改易造成悬空 `fileID` 或 missing script。
- 删除或漏放 `XTween Manager` → 所有动画静默退化为瞬间完成，不报错；缺配置文件则 `XTween_Manager.Awake` 抛 NRE。
- 重置 `GameBootstrapper` 的序列化字段会静默解绑场景，必须在同一次改动里同步场景。
- 场景残留空键 `verticalScrollers: []` (`:6783`) 是旧序列化残留、无对象引用，Unity 下次保存会丢弃；不要手工编辑 YAML。
- PlayMode 按精确路径加载场景；改名或移动会打断测试。当前 8/8 通过。
- 场景结构由审计核对（四根、无 missing script、节点路径）；端到端行为已由 PlayMode 覆盖。

## Links
- Parent: INDEX.md
