# UNARCHIVED

> 本文件只暂存「待归档」的架构变更 delta。archivist 归档后必须删除对应条目。
> 不要在这里堆积历史记录——历史应已并入 `INDEX.md` / 模块文档。
>
> 追加 delta 的格式见 `AGENTS.md` 的 `## 架构文档维护格式约定`。
> 2026-12-04 归档核对：已把 29 条代码侧 delta 并入叶子文档（详见下方「归档记录」）；`abaced3` 音频轮次的 3 条（归档记录摘要行 + 2 条详 delta）已并入 `ui/audio.md`/`bootstrap/composition-root.md`/`ui/p3-settings.md`/`core/domain-types.md`/`repo/asmdefs.md` 并删除。下列 18 条因依赖工作区未提交的场景/材质/Shader 接线、或涉及需人工决策的资源删除而保留。

## 归档记录（2026-12-04, HEAD f85dd6c 工作区；音频轮次 HEAD abaced3）

- 关卡进度块状态机/过渡/幂等/三态色/场景放大 → `ui/p1-expedition.md`（新增 `StageTransitionMath`、`StageProgressLook`、`RefreshCount` 等符号）。
- 战斗表现 Octopath 化/单目标/血条自检/自动排布 → `ui/world.md`；角色血条满格与槽位互不污染回归 → `ui/world.md`、`tests/editmode.md`。
- 跳字系统骨架/逐件独立/2D 偏置/时间轴/抛射掉落物 → 新建 `ui/floating-text.md`（及 `ui/prefabs.md`、`rules/no-runtime-construction.md`、`ui/p1-expedition.md` 的 `statusText`/`reasonText` 下线）。
- 仓库网格列数/滚动/虚拟化/容量 50-1000/PagePager 首尾边界 → `ui/storage-grid.md`、`ui/navigation.md`、`core/domain-types.md`、`data/rules-json.md`、`ui/visuals.md`。
- 王国币钱包 → `core/domain-types.md`、`gameplay/daily-loop.md`、`gameplay/run-simulation.md`、`bootstrap/composition-root.md`、`ui/p1-expedition.md`、`ui/prefabs.md`、`repo/asmdefs.md`。
- 自动决策概率与策略侧拉栏 → `gameplay/daily-loop.md`、`ui/p1-expedition.md`、`data/rules-json.md`。
- PagePager 每帧轮询/让路/可滚才让路/弹层屏蔽 → `ui/navigation.md`；P2 滚动复位 → `ui/p2-character.md`。
- 测试/asmdef、双面掉落 shader、三怪材质拆分、Sprite3D shader 变更 → `tests/editmode.md`、`tests/playmode.md`、`repo/asmdefs.md`、`ui/world.md`。

## Delta: 世界精灵恢复渲染 + 图标批量转为 Sprite + P2/P3 取消整页背景

- Task/source: 交接稿 Part A–D（世界层不可见 / 图标导入类型错误 / 页面整页背景挡住世界）
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`, `261128GJ/Assets/Textures/Icon/**/*.png.meta`
- Change: `/Background Camera` 的 cullingMask=Everything、clearFlags=SolidColor、背景 `#F4EFE3`、position `(0,0,-10)`、tag=MainCamera；`/Game` 归零，`/Game/Battle` localScale `0.78125`，SpriteRenderer 改用生命泉.png。66 张 PNG importer 就地改 Sprite/Single/PPU100/无 mipmap（GUID 保留）。P2/P3 页根 `Image` 置 `enabled=false`，内容区 alpha 0.82。
- Verification: 编辑器读回 camera 设置与 bounds；Play Mode 截图确认精灵可见、P2/P3 无整页底色；图标 66/66 转为 Sprite。
- 未归档原因: 改动完全落在未提交的 `ExpeditionPreview.unity`；图标 importer 与 P2/P3 页根背景的代码侧事实已并入 `ui/visuals.md`/`ui/world.md`，场景侧接线无法与已提交快照逐行区分。

## Delta: 物品详情「检视」——IconCamera RenderTexture + 拖拽转动

- Task/source: 人类需求「物品详情立绘用专用 IconCamera 渲染到 RenderTexture，并可在立绘区拖动轻微转动」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `ItemDetailSheet.cs`, `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`
- Change: `IconInspector` 旋转序列化 `iconPivot`、`SoftClamp` 30°/45°、`iconPivot` 未接线自禁用；`ItemDetailSheet` 经 `SetIcon` 交大图并启用 `artTexture`。代码侧已并入 `ui/sheets.md`。
- Verification: recompile 0 error / 0 warning，IconInspectorTests 9/9。
- 未归档原因: 场景 IconCamera/IconPivot/ArtImage 接线依赖未提交的 `ExpeditionPreview.unity`。

## Delta: P1 战斗区分支彻底移除（残留预制体）

- Task/source: 战斗区分支已删除后的人工审计
- Affected paths: `261128GJ/Assets/Prefabs/UI/FloatingText.prefab`, `261128GJ/Assets/Materials/IconLit3D.mat`（疑似）
- Change: 原审计认为 `FloatingText.prefab` 是悬浮脚本预制体待删；现状已变化 —— `FloatingText.prefab` 已重挂新 `FloatingTextView`（见 ui/floating-text.md、ui/prefabs.md），清单改为 12 个。`IconLit3D.mat` 未核实。
- Verification: `git ls-files` 列出 `FloatingText.prefab`；磁盘 prefab 根组件已核对。
- 未归档原因: 涉及资源删除，已与源码核对并更新 `ui/prefabs.md`；`IconLit3D.mat` 是否删除仍需人工决定。

## Delta: 3D 图标光照管线（IconLit3D）场景接线

- Task/source: 交接稿「物品图标用 3D 光照渲染，而不是平面 Sprite」
- Affected paths: `261128GJ/Assets/Materials/IconLit3D.mat`, `261128GJ/Assets/Shaders/IconLit3D.shader`, `261128GJ/Assets/Meshes/IconQuad.asset`, `261128GJ/Assets/Textures/Utility/MaskWhite.png`, `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Change: shader/网格/遮罩贴图已在提交 `8de0b93`；场景侧接线仍在并行编辑。
- Verification: 截图 `docs/evidence/ui/icon3d-*.png`；无测试结论。
- 未归档原因: 全部依赖工作区未提交的场景接线；材质/场景现状与已提交快照无法逐行区分。

## Delta: 3D 检视换图走 MPB + 展示底板稀有度着色 + SpriteLit2D

- Task/source: 修复 3D 检视贴图不切换 / 底板按稀有度着色 / 新增受光 2D Sprite shader
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `ItemDetailSheet.cs`, `261128GJ/Assets/Shaders/SpriteLit2D.shader`, `261128GJ/Assets/Materials/SpriteLit2D.mat`
- Change: `SetIcon` 对 MeshRenderer 用 MPB 写 `_MainTex`；`ShowPlaneColorFor` 经 MPB 写 `_BaseColor`；新增 `SpriteLit2D.shader`。代码侧已并入 `ui/sheets.md`。
- Verification: 镜像 EditMode 101/101，两个 shader 无错误。
- 未归档原因: 场景 `/inspector/ShowPlane` 接线未提交。

## Delta: 世界层改用 GameManager（enum 状态机 + entry 表），WorldScenePresenter 废弃

- Task/source: 新建 GameManager 管理世界层渲染内容激活切换
- Affected paths: `261128GJ/Assets/Scripts/UI/World/GameManager.cs`, `WorldScenePresenter.cs`, `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs`
- Change: `GameManager` + `WorldState{P1,P2,P3}` + `ApplyPage`/`ApplyState`（幂等、空 root 跳过），订阅 `PagePager.PageChanged`，不做淡入；`WorldScenePresenter` 加 `[Obsolete]`；`GameBootstrapper.world` 改为 `GameManager`。代码侧已在 `ui/world.md`。
- Verification: 镜像 EditMode 107/107，GameManagerTests 6/6。
- 未归档原因: 场景 `GameManager` 宿主接线依赖未提交的 `ExpeditionPreview.unity`。

## Delta: IconLit3D 背面 UV 镜像修复 + Sprite3D 初版 + 材质重命名

- Task/source: 修 IconLit3D 贴图左右镜像 / 新建 3D 立牌 shader / 金属度粗糙度槽位
- Affected paths: `261128GJ/Assets/Shaders/IconLit3D.shader`, `Sprite3D.shader`, `261128GJ/Assets/Materials/Sprite3D.mat`
- Change: `_BackfaceFlip`/`IS_FRONT_VFACE` UV 翻转；Sprite3D URP PBR 立牌；材质重命名 `_ReliefStrength=0`。工作区 shader/材质已被后续改动覆盖。
- Verification: shader 无错误；镜像渲染 PASS；EditMode 107/107。
- 未归档原因: 原文已被后续 `Sprite3D` 改动覆盖，无法按原文归档；当前状态见 `ui/world.md`。

## Delta: Sprite3DOutline 独立描边 shader + PlayerOutline 材质（向内 1px 黑边）

- Task/source: Sprite3D 被 7 个材质共用，复制专用副本做描边
- Affected paths: `261128GJ/Assets/Shaders/Sprite3DOutline.shader`, `261128GJ/Assets/Materials/PlayerOutline.mat`
- Change: 复制 `Sprite3D.shader` 为 `Sprite3DOutline.shader`，新增描边属性/函数，共用 `_Cutoff`；`Sprite3D.shader` 已回退 HEAD。
- Verification: 未跑 Unity；`fxc` 编译通过、离线复刻白边 963 → 0。
- 未归档原因: `PlayerOutline.mat` 未接到场景（改动未提交）；待场景接线与材质提交后归档。

## Delta: 世界精灵几何缩放 SpriteAspectFitter（未跟踪文件）

- Task/source: 非方形贴图改走几何缩放
- Affected paths: `261128GJ/Assets/Scripts/UI/World/SpriteAspectFitter.cs`, `SpriteAspectFitterTests.cs`, `261128GJ/Assets/Shaders/Sprite3D.shader`, `261128GJ/Assets/Materials/Sprite3D.mat`
- Change: `SpriteAspectFitter.Fit()` 只写 `localScale.x/y`；`Sprite3D` 的 `_AspectMode` 默认 1→0（Stretch，当前 shader 已是 0）。
- Verification: Roslyn 类型检查 EXIT=0；5 条 EditMode 用例；未跑 Test Runner。
- 未归档原因: `SpriteAspectFitter.cs`/测试在工作区为未跟踪文件，HEAD 完全没有；代码侧符号已在 `ui/world.md` 描述。

## Delta: 新增双面掉落物 shader `Expedition/IconLit3DDoubleSided` 及配套材质（场景接线）

- Task/source: 掉落物 3D Plane 双面渲染
- Affected paths: `261128GJ/Assets/Shaders/IconLit3DDoubleSided.shader`, `261128GJ/Assets/Materials/DropDownDoubleSided.mat`
- Change: 复制 `IconLit3D`，删 `_Cull`、四 Pass `Cull Off`、`frontSign` 取代 flip；材质复制 `DropDown.mat` 去 `_Cull`。shader/材质技术事实已并入 `ui/world.md`。
- Verification: 静态核对差异仅三类改动；GUID 无冲突；4 文件 UTF-8 无 BOM/LF。Unity 未验证（Editor 锁被占用）。
- 未存档原因: 材质 `_MainTex` 仍是占位图，需把 Plane 原本的 `DropDown.mat` 换成新材质才双面；该接线未提交。

## Delta: 仓库网格场景补 ScrollRect（三网格根）

- Task/source: 仓库 1000 格滚动/虚拟化场景侧落地
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`, `261128GJ/Assets/Prefabs/UI/StorageGrid.prefab`
- Change: 代码侧已完成（见 `ui/storage-grid.md`）；`BagGrid`/`WarehouseGrid`/`P2 GearGrid` 三个实例目前自身与子节点均无 ScrollRect，`scrollRect` 为 null，超出可见行的条目被裁掉且不可滚。
- Verification: 镜像工程 394 EditMode / 9 PlayMode 通过；场景现状经源码核对。
- 未归档原因: 需 unitymaster 给每个网格根加 ScrollRect 并绑定 `StorageGridView.scrollRect`，改动未提交。

## Delta: 王国币钱包 prefab/场景接线（ResourcePill Button）

- Task/source: 王国币剥离为独立钱包后的场景接线
- Affected paths: `261128GJ/Assets/Prefabs/UI/ResourcePill.prefab`, `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Change: 代码侧完成（见 `core/domain-types.md`/`bootstrap/composition-root.md`）；`ResourcePill.prefab` 当前 4 个 Graphic 全 `m_RaycastTarget: 0` 且无 Button，`ResourcePillView.Clicked` 不触发；`GoldPill` 必须场景常驻 Active。
- Verification: 镜像 EditMode 403 / PlayMode 9；prefab 现状经源码核对。
- 未归档原因: 需 unitymaster 补 Button、置根 Graphic `raycastTarget=1`、绑定 `ResourcePillView.button`，改动未提交。

## Delta: 跳字/掉落物场景接线（dropPrefab / dropLayer）

- Task/source: 伤害跳字时间轴 + 掉落物抛射的 Editor 接线
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`, `261128GJ/Assets/Prefabs/UI/DropDown.prefab`, `FloatingText.prefab`
- Change: 代码侧完成（见 `ui/floating-text.md`）；`FloatingTextSpawner.dropPrefab`/`dropLayer` 仍为 null，日志告警后跳过跳字；`DropDown.prefab`（guid `ccf9e287…`）需挂 `DropDownView` 并绑 `planeRenderer`/`group`；场景需新建世界空间 `DropDownLayer`（不能用 UI Canvas 的 RectTransform 层）。
- Verification: 镜像 EditMode 432 / PlayMode 10；prefab/scene 现状经源码核对。
- 未归档原因: prefab 组件与场景接线依赖未提交改动；PlayMode `IsKnownWiringGap` 仍放行这两条缺口。

## Delta: 策略侧拉栏与决策概率显示场景接线

- Task/source: 自动决策概率 + 右侧策略侧拉栏的场景接线
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`, `261128GJ/Assets/Scripts/UI/P1/DecisionRateView.cs`, `DrawerPanelView.cs`, `StrategyPanelView.cs`
- Change: 代码侧完成（见 `ui/p1-expedition.md`/`gameplay/daily-loop.md`）；`decisionRate`/`strategyPanel`/`drawer` 场景引用未接线，PlayMode `IsKnownWiringGap` 放行其缺失告警。
- Verification: 镜像 EditMode 462 / PlayMode 10 / capture PASS。
- 未归档原因: 场景接线依赖未提交的 `ExpeditionPreview.unity`；接好后删除白名单。

## Delta: StageProgress 场景放大 1.25 倍 + 三怪材质实例拆分

- Task/source: 材质需分别挂 3 个不同的 / 进度块整体放大 1.25
- Affected paths: `261128GJ/Assets/Materials/Enemy1.mat`, `Enemy2.mat`, `Enemy3.mat`, `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Change: 从 `Enemy.mat` 复制出 `Enemy1/2/3.mat`，shader 与属性不变；三只怪 `sharedMaterial` 互不相同（`Enemy.mat` 已无引用）。`Progress` 的 `sizeDelta` 113.27x27.93 → 139.58x34.41，子格/文本同步 ×1.25（符号 10→12、标签 16→20）。代码侧缩放基准 `inactiveScale/activeScale/dashScale` 未改，无需改代码。
- Verification: Editor pipeline 读回三 renderer `sharedMaterial` entityId 互异；layout 保持；编译 0 error。
- 未归档原因: 材质为工作区未跟踪文件、场景放大改动未提交；技术事实已并入 `ui/world.md`/`ui/p1-expedition.md`，待提交后确认归档。

## Delta: SceneBootsRulesAndShowsOnlyP1 / GameplayAdvancesAndP1ReflectsState 两项 PlayMode 修复

- Task/source: StageText 节点删除导致两项 PlayMode 失败
- Affected paths: `261128GJ/Assets/Tests/PlayMode/ExpeditionPreviewTests.cs`
- Change: 删除两处 `FindText(..., "StageText")` 及其断言，其余断言保留；场景仍残留 `stageText: {fileID: 0}` 空键（Unity 静默忽略，需编辑器保存清除）。
- Verification: 镜像 PlayMode 10/10（原 2 条 StageText 失败用例转绿）。
- 未归档原因: 测试代码在工作区未提交；事实已并入 `tests/playmode.md`/`ui/p1-expedition.md`。

## Delta: P1 概率文案去冒号 / 策略卡条翻页提示 / Bind 脏检查

- Task/source: 用户截图 `docs/evidence/ui/p1-drawer-edge-open.png` 反馈（`:68%` 多冒号、BtmPanel 三卡只露两张、每帧重写文本）
- Affected paths: `261128GJ/Assets/Scripts/UI/P1/DecisionRateView.cs`, `261128GJ/Assets/Scripts/UI/P1/StrategyPanelView.cs`
- Change: `DecisionRateView.Format` / `StrategyPanelView.ProbabilityFormat` 由 `":{0}%"` 改为 `"{0}%"`，`Summary()` 随之去掉 `TrimStart(':')`。`StrategyPanelView` 新增可选字段 `presetHintText` / `presetPrevButton` / `presetNextButton` 与 `BindPagerCore` / `WirePager` / `UnwirePager` / `StepPage` / `StepFromPosition` / `StripCanScroll` / `Write`：页码 `N/M` 与首尾置灰由 `ScrollRect.onValueChanged` 事件驱动（订阅时读一次缓存到 `currentStep`，`Bind` 不再每帧读 `horizontalNormalizedPosition`），`OnDisable`/`OnDestroy` 解绑。可翻判定复用 `PagePagerMath.ShouldScrollTakeHorizontal`。`Bind` 全量改为 `Write(ref cache, text, value)` 脏检查，内容未变不写 `Text.text`。
- Verification: 镜像工程 `E:\TempUnityCheck\proj` batchmode：`UI-CHECK COMPILE PASS`；EditMode `passed=524 failed=0 skipped=0 inconclusive=0`；PlayMode `passed=10 failed=0`。本次未新增/修改任何测试文件，EditMode 524 与基线 513 的差额来自工作区既有未提交的 `StageProgressViewTests.cs` 等测试改动。
- 只读核查（未修）: `g1`–`g9` 九个物品 SO 无 `icon`/`iconThumb`，`ItemIconIndex.Get/GetThumb` 返回 null 后各消费点均降级不崩 —— `DropDownView.ApplyIcon`（告警 + 保留占位、不抛）、`StorageCellView`（`icon.enabled=false` 回落 `Glyph`）、`CompareSheet.ApplySide`（`RarityTile` 底色 + glyph）、`ItemDetailSheet`（`artGlyph` 字形占位）、`EquipSlotView.Bind`（`glyph.enabled = isFilled && icon`）。已知一般性缺陷：`DropDownView` 池化复用时 icon 为 null 不清 `MaterialPropertyBlock`，会残留上一件贴图（`HideNow` 也不复位）。
- 未归档原因: `presetHintText` / `presetPrevButton` / `presetNextButton` 的场景接线与 `AutoDecisionRatePanel/text (1)` 初始文本 `:68%` → `68%` 尚未落地（待 unitymaster），代码侧为可选降级。

## Delta: 场景湖泊像素风水面倒影（顶点镜像 + 预建反射 RT）
- Task/source: 交接任务「场景内湖泊像素风水面」任务 1–3
- Affected paths: `261128GJ/Assets/Scripts/Rendering/Expedition.Rendering.asmdef`, `261128GJ/Assets/Scripts/Rendering/WaterReflectionFeature.cs`, `261128GJ/Assets/Scripts/Rendering/WaterMirrorSource.cs`, `261128GJ/Assets/Shaders/Sprite3D.shader`, `261128GJ/Assets/Shaders/Sprite3DOutline.shader`, `261128GJ/Assets/Shaders/Water2D.shader`
- Change: 新增 `Expedition.Rendering` 程序集（仅引用 `Unity.RenderPipelines.Universal.Runtime` / `...Core.Runtime`，`autoReferenced: false`）。`WaterReflectionFeature` 用 Render Graph 的 `RecordRenderGraph` 把 `ShaderTagId("ExpeditionMirror")` + `reflectLayers` 的镜像体画进 Inspector 引用的预建 `RenderTexture`（`RTHandles.Alloc` + `ImportTexture`，`SetRenderAttachment` + 自建 transient 深度附件，清透明黑，`AllowPassCulling(false)`；`cameraType != Game` / `targetTexture != null` / RT 缺引用一律跳过并 LogError）。两个 sprite shader 各加第 5 个 `Pass "WaterMirror"`（`LightMode = ExpeditionMirror`、硬编码 `Cull Off`），并把顶点/片元主体提到 `HLSLINCLUDE`（`BuildVaryings` / `Vert` / `VertMirror` / `FragCore` / `Frag` / `FragMirror`）：`VertMirror` 先按主 pass 原样算全部输出，最后只覆盖 `o.positionCS = TransformWorldToHClip(mirrored)`（`mirrored.y = 2*_WaterPlaneY - y`），`normalWS` / `shadowCoord` / UV 链不重算。`Varyings` 新增 `clipAbove`（主视图 `1e4`、镜像视图 `positionWS.y - _WaterPlaneY`），两个片元入口都 `clip(input.clipAbove)`。`_WaterPlaneY` 声明在两 shader 的 `UnityPerMaterial` 之外且不进 `Properties`，由 `WaterMirrorSource.LateUpdate` 用 `Shader.SetGlobalFloat` 写入（`waterPlane` 为空 LogError 跳过）。新增 `Water2D.shader`（Transparent、`Cull Off`/`ZWrite Off`/`SrcAlpha OneMinusSrcAlpha`，抓屏 UV + `UNITY_UV_STARTS_AT_TOP` 校正，`floor(suv*_PixelRes)/_PixelRes` 像素量化、按列正弦扰动、浅/深水色插值，水面线以上 `clip`）；`_ReflectionTex` 只走全局贴图、不进 `Properties`（否则 SRP Batcher 按材质绑定覆盖全局）。
- Verification: 未验证：待 Unity 编译。需 unitymaster 创建 `Assets/Textures/WaterReflection.renderTexture`（384×832、ARGB32、Depth Stencil None、Point、无 mip）、按属性清单创建 `Assets/Materials/WaterLake.mat`、把 feature 加入 `PC_Renderer.asset`、加 `WaterReflectable` 层并移动水面以上精灵、摆湖面占位并挂 `WaterMirrorSource`。
