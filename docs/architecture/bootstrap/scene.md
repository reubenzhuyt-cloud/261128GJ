# Scene

> last-verified: 296da37 @ 2026-12-02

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
- 视口几何（实测，pager 在三页均可见）：pager 世界矩形 `L 354.52 / R 431.49 / T 34.82 / B 11`。P1 `Loot` 底 42.15、`BagGrid` 底 49.48（离 pager 14.7px）；P2 视口底 42.15、最大滚动时最低内容 115.45（余量 80.6px）；P3 最低内容 447.16。
- P1/P2 视口用 `offsetMin.y = 46` 保证 pager 不压内容；**改 pager 高度/尺寸必须同步重调这两处 offset**，否则再次出现遮挡。

## 已知约束 / 坑
- 通过 Unity Editor 编辑场景，不要手改 YAML；手改易造成悬空 `fileID` 或 missing script。
- 删除或漏放 `XTween Manager` → 所有动画静默退化为瞬间完成，不报错；缺配置文件则 `XTween_Manager.Awake` 抛 NRE。
- 重置 `GameBootstrapper` 的序列化字段会静默解绑场景，必须在同一次改动里同步场景。
- 场景残留空键 `verticalScrollers: []` (`:6783`) 是旧序列化残留、无对象引用，Unity 下次保存会丢弃；不要手工编辑 YAML。
- PlayMode 按精确路径加载场景；改名或移动会打断测试。当前 8/8 通过。
- 场景结构由审计核对（四根、无 missing script、节点路径）；端到端行为已由 PlayMode 覆盖（8/8）。
- 三项重大布局缺陷（P2 标题被盖、pager 压住最后一张设施卡、P1 状态文字被按钮裁切）均已修复并经视觉核对，不要再按「未解决」处理；回归时优先复测上述几何数值。

## Links
- Parent: INDEX.md
