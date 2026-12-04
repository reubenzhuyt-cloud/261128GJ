# Scene

> last-verified: c3cfc57 @ 2026-12-04

## 职责范围
拥有已编写的场景、构建设置与序列化引用骨架。不实现 UI 细节（由 UI 预制体与视图脚本提供）。

## 关键路径
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — 主场景（原在 `Assets/Game/Scenes/`）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity.meta` — GUID `fa86e8d8cd87a4344a4e25a27ef4d96a`（迁移保持）
- `261128GJ/Assets/Scenes/SampleScene.unity` — 构建 index 1
- `261128GJ/ProjectSettings/EditorBuildSettings.asset` — 场景列表

## 核心符号
- `EditorBuildSettings.m_Scenes` (`EditorBuildSettings.asset:7`) — `ExpeditionPreview` index 0 (`:8`)、`SampleScene` index 1 (`:11`)。
- **四个场景根**：`Background Camera`、`EventSystem`、`Game UI`、`XTween Manager`；`missingScripts = 0`。世界层改由 `GameManager`（`[System.Obsolete]` 的 `WorldScenePresenter` 已被取代）驱动，见 ui/world.md。具体 fileID 随最近几次场景改动漂移，引用时以编辑器实际层级为准。
- `Game UI` Canvas — `Pages/Track/{P1,P2,P3}`、`Pages/Pager`、`Overlays`（挂 ItemDetailSheet/CompareSheet/SettlementSheet）、`Bootstrapper`；分页绑定用 `PagePager` 的 `PageBinding[]`（见 ui/navigation.md）。
- `XTween Manager` — `XTween_Manager` 单例节点，`DontDestroyOnLoad`、`[DefaultExecutionOrder(-100)]`；所有 UI tween 的前置条件（见 repo/third-party.md）。
- `Portrait Canvas` 已删除；旧 `PageNavigator`/`PageScrollRect` 类型引用为 0。
- `m_configObjects` (`EditorBuildSettings.asset:14`) — Input System 动作资源 GUID `052faaac586de48259a63d0c4782560b`。
- 相机：`GameCamera` (`ExpeditionPreview.unity:3843`) tag=`MainCamera` (`:3844`)、`cullingMask`=Everything (`m_Bits: 4294967295`, `:3888`)、`clearFlags=2` SolidColor、背景 `(0,0.1598,1,1)` (`:3859`)；`IconCamera` (`:3301`) `cullingMask` 仅 bit3 `IconInspect` (`m_Bits: 8`, `:3390`)、`targetTexture` 指向 `IconInspect.renderTexture` (`:3392`)。世界精灵不可见的旧根因（相机 tag/cullingMask 错误）已消除。
- P1 进度块 `Progress` (`ExpeditionPreview.unity:16679`) 的 RectTransform `sizeDelta` 为 `(139.58398,34.412)` (`:16758`)，子格/文本同步放大；`PagerBar` (`:4267`) 为场景预置，策略提示绑定 `presetHintText`/`presetPrevButton`/`presetNextButton` (`:7897`–`:7899`)，`AutoDecisionRatePanel` 初始文本已是 `68%`（如 `:12130`）；`RightPanel` 锚定 x=196 (`:7833`) 与 P1 的 `RectMask2D` 均在位（已与源码核对）。
- 水面：`/Game/P1/WaterLake` (`:341`) layer 4 `Water`，挂 `WaterMirrorSource`（`mirrorCamera` 指向 `GameCamera` 的 Camera `{fileID: 378369661}`，`:375`；详见 rendering/water-reflection.md）；Player 与三只 Enemy 在 layer 6 `WaterReflectable`。

## 依赖关系
- 上游: 无（人工编写内容）。
- 下游: bootstrap/composition-root.md（绑定全部引用）、ui/navigation.md（PagePager）、ui/p1-expedition.md / p2-character.md / p3-settings.md、ui/world.md、tests/playmode.md（按精确路径加载）。

## 数据与配置
- 场景 GUID `fa86e8d8cd87a4344a4e25a27ef4d96a` 必须稳定——构建设置与 PlayMode 测试引用它。
- `GameBootstrapper` 的序列化引用（规则 TextAsset、catalog SO、三视图、pager、三弹层、rootGroup）见 bootstrap/composition-root.md。
- 场景必须保留 `XTween Manager`，且 `Assets/SevenStrikeModules/XTween/Resources/Config/XTweenConfigData.json` 必须存在。
- 视口几何（历史实测，pager 在三页均可见）：pager 世界矩形 `L 354.52 / R 431.49 / T 34.82 / B 11`。P1/P2 视口用 `offsetMin.y = 46` 保证 pager 不压内容；**改 pager 高度/尺寸必须同步重调这两处 offset**，否则再次出现遮挡。

## 已知约束 / 坑
- 通过 Unity Editor 编辑场景，不要手改 YAML；手改易造成悬空 `fileID` 或 missing script。
- 删除或漏放 `XTween Manager` → 所有动画静默退化为瞬间完成，不报错；缺配置文件则 `XTween_Manager.Awake` 抛 NRE。
- 重置 `GameBootstrapper` 的序列化字段会静默解绑场景，必须在同一次改动里同步场景。
- PlayMode 按精确路径加载场景；改名或移动会打断测试。当前 10/10 通过。
- P2/P3 页根 `Image` 应保持 `enabled=false`（组件保留），否则整页底色会挡住世界精灵。
- 场景结构由审计核对（四根、无 missing script、节点路径）；端到端行为已由 PlayMode 覆盖（10/10）。
- 三项重大布局缺陷（P2 标题被盖、pager 压住最后一张设施卡、P1 状态文字被按钮裁切）均已修复并经视觉核对，不要再按「未解决」处理；回归时优先复测上述几何数值。

## Links
- Parent: INDEX.md