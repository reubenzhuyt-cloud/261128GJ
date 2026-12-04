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

## Delta: BtmPanel 翻页提示三件套 + 概率读数去冒号收尾

- Task/source: 用户任务「落地 BtmPanel 翻页提示三件套 + 修一处初始文本」（2026-12-04）
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Change: `AutoDecisionRatePanel/text (1)` 初始文本 `:68%` → `68%`，与 `DecisionRateView.Format` 的 `{0}%` 对齐。`BtmPanel` 由 188×50 增高到 188×80，`RightPanel` 与 `RightPanel/Layout` 的 `sizeDelta.y` 由 280 增至 288 腾出高度（VLG 为 `childControlHeight=false`，`BtmPanel.sizeDelta` 不会被 layout 覆盖，实测改前 rect 就等于 sizeDelta）。`Strip` 改为顶端锚定 `anchor(0,1)..(1,1)`、`pivot(0.5,1)`、`sizeDelta(-4,50)`、`pos(0,-2)`，视口高度保持 50 不压缩。新增场景节点 `BtmPanel/PagerBar`（188×24，`HorizontalLayoutGroup` spacing=6 / MiddleCenter），其下预置 `PrevButton`(24×24，`<`)、`HintText`(40×24，`1/3`)、`NextButton`(24×24，`>`)，两个 Button 均 `m_TargetGraphic`=各自 Image / `m_Transition=0` / `m_Navigation.m_Mode=3` / `m_OnClick` 留空。`HintText` 用 `UiTheme.LabelDim`(#9AA0A9) 且 `raycastTarget=false`；两个按钮 Image 为 `#FFFFFF40`(alpha 0.25) 且 `raycastTarget=true`。`StrategyPanelView` 的 `presetHintText` / `presetPrevButton` / `presetNextButton` 已绑到上述三个节点。全部为场景预置，无运行时构造。
- Verification: `unity recompile --strict` → `compilationFailed=false`、errors 0、warnings 0。几何回读：`BtmPanel` 高 80、`Strip` 50（`Y[28..78]`）、`Viewport` 50、`PagerBar` 24（`Y[0..24]`），两者间隙 4px 不重叠且都在 BtmPanel 内；`BtmPanel` 在 `RightPanel` 内。PlayMode 实测：初始 `1/3` + `prev.interactable=false`，Next 两次后 `3/3` + `next.interactable=false`，`ScrollRect.horizontalNormalizedPosition` 同步 0→0.5→1。截图 `docs/evidence/ui/p1-pagerbar-closed.png` / `p1-pagerbar-open.png`。
- 未归档原因: 场景接线随工作区未提交；独立 `PresetPagerView` 方案未采用，复用 `StrategyPanelView` 内置 pager。

## Delta: 怪物帧动画池 + 主角喝药动画接入
- Task/source: 交接任务「5 种怪物站立/攻击/受击动画 + 主角喝药动画接入 Unity」
- Affected paths: `261128GJ/Assets/Scripts/UI/World/MonsterPoolMath.cs`, `261128GJ/Assets/Scripts/UI/World/MonsterAppearanceList.cs`, `261128GJ/Assets/Scripts/UI/World/SpriteFrameAnimator.cs`, `261128GJ/Assets/Scripts/UI/World/BattleStageView.cs`, `261128GJ/Assets/Scripts/UI/World/PlayerAnimationState.cs`, `261128GJ/Assets/Scripts/Gameplay/CombatEvent.cs`, `261128GJ/Assets/Scripts/Gameplay/ExpeditionGame.cs`, `261128GJ/Assets/Scripts/UI/Audio/CombatSfxMap.cs`, `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs`, `261128GJ/Assets/Editor/MonsterAnimationSetup.cs`, `261128GJ/Assets/Data/Animations/*`, `261128GJ/Assets/Textures/怪物动作/**`, `261128GJ/Assets/Textures/主角动作/喝药/gamejamzhujiao_drink.aseprite`, `261128GJ/Assets/Tests/EditMode/MonsterPoolMathTests.cs`, `261128GJ/Assets/Tests/EditMode/PotionEventTests.cs`
- Change: 新增 `MonsterPoolMath.Pick(typeCount, slots, seed)`（部分 Fisher-Yates + xorshift32，同种子可复现、下标不重复、非法参数返回空数组）。新增 `MonsterAppearance` / `MonsterAppearanceList` 资产类型（id 与 `ExpeditionRules.json` 的 `enemyPools` 逐字对齐；`TryGetLibrary` / `IdAt` 按「压缩后下标」取值）。`SpriteFrameAnimator` 新增 `SetLibrary(SpriteAnimationLibrary)`：只换库并重置播放状态，不动 transform、不建对象。`BattleStageView` 新增 `monsterAppearances` / `monsterSeed` / 三个 clip id 字段与 `BindMonsterPool`；`RunStarted` 时按池抽 3 个外观并 `GameLog.Combat` 记录，`Apply`/事件里 `BindSlotAppearance` 只在 `SetLibrary` 上换库 + 播 idle；`HeroAttacked` 给目标播 hit、`EnemyAttacked` 给存活槽位播 attack（`PlayOnce` + 完成回调回 idle）。`PlayerAnimationState` 加 `Drink`；`BattleStageView.PlayDrink()` 由新事件驱动。`CombatEventType.PotionUsed = 9` 在 `HealBeforeRoom` 每消耗一瓶后发出（`Damage` = 回血量、`HeroHp` = 喝药后血量）；`DescendAtGate` 改为先 `Descended` 再 `HealBeforeRoom`，保证下层节拍先到。`CombatSfxMap` 显式给 `PotionUsed` 映射 `(null,null)`。`GameBootstrapper` 新增 `monsterAppearancePool` 序列化字段并在 `WireBattleStage` 注入。新增 `Assets/Editor/MonsterAnimationSetup.cs`（`[MenuItem] Expedition/Assets/配置怪物与喝药动画`，幂等）：以 `主角动作/待机/gamejamzhujiao_zhanli.aseprite` 导入器为唯一基准，用 `SerializedObject.CopyFromSerializedProperty` 整段照抄 `textureImporterSettings` / `asepriteImporterSettings` / `previousAsepriteImporterSettings` / `generatePhysicsShape`；再从 `.aseprite` Sprite 子资产按帧号顺序生成 clip、按二进制头部 duration 算 fps（全 100ms → 10fps）。生成 15 个怪物 clip + 1 个喝药 clip、5 个怪物 `SpriteAnimationLibrary`、1 个 `MonsterAppearanceList`。另经定位确认：工程内**只有购买**（`DailyExpedition.BuyPotion`）与携带量设置（`SetPotionLoad`），**不存在主动「使用药水」的入口**；真正消耗药水的唯一路径是 `HealBeforeRoom` 的房间间自动回血，故 `PotionUsed` 只挂在这一条既有路径上，未新增手动使用语义。
- Verification: 镜像 `E:\TempUnityCheck\proj` batchmode：`UI-CHECK COMPILE PASS`；EditMode `passed=542 failed=0 skipped=0 inconclusive=0`（基线 513；本次新增 `MonsterPoolMathTests` 13 个用例 + `PotionEventTests` 5 个用例共 18 项，其余差额来自工作区既有未提交测试改动）；PlayMode `passed=10 failed=0`；capture 4 张 PNG 全部 ok。导入设置逐项回读与基准 `gamejamzhujiao_zhanli.aseprite` 的三个段 `IDENTICAL`：`pixelsPerUnit=100`、`filterMode=0`(Point)、`spriteMode=2`(Multiple)、`spriteMeshType=1`(Tight)、`alphaSource=1`、`alphaIsTransparency=1`、`nPOTScale=1`、`sRGBTexture=1`、`wrapU/V/W=1`、`fileImportMode=1`(AnimatedSprite)、`layerImportMode=1`(MergeFrame)、`defaultPivotAlignment=7`(BottomCenter)、`defaultPivotSpace=0`(Canvas)、`mosaicPadding=4`、`canvasSize=256x256`。clip 帧数与源 `.aseprite` 逐一对齐（哥布林拾荒者 4/4/1、哥布林鼓手 4/7/1、影从 10/5/1、虫族掘地者 6/5/1、虫族翅卫 5/6/1、喝药 17）。
- 未归档原因: 场景接线未落地 —— `/Game/P1/Enemy1`、`Enemy1 (1)`、`Enemy1 (2)` 三个槽位尚未挂 `SpriteFrameAnimator`，`GameBootstrapper.monsterAppearancePool` 未在场景里引用 `Assets/Data/Animations/Monsters/MonsterAppearanceList.asset`，`/Game/P1/Player` 的 `PlayerAnimationStateMachine` 尚未加 `Drink` binding；待 unitymaster 落地。

## Delta: 湖泊水面倒影（资产接线 + 场景侧静态相机门控）
- Task/source: coder 水面反射代码/shaders 交付后的资产接线轮次 + 审计修复（unitymaster，2026-12-04，共三轮）
- Affected paths: `261128GJ/Assets/Scripts/Rendering/WaterReflectionFeature.cs`, `261128GJ/Assets/Scripts/Rendering/WaterMirrorSource.cs`, `261128GJ/Assets/Textures/WaterReflection.renderTexture`, `261128GJ/Assets/Materials/WaterLake.mat`, `261128GJ/Assets/Settings/PC_Renderer.asset`, `261128GJ/ProjectSettings/TagManager.asset`, `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Symbols: `WaterReflectionFeature.AddRenderPasses` / `Create` / `Dispose` / `WaterReflectionPass.RecordRenderGraph`, `WaterMirrorSource.ActiveCamera` / `mirrorCamera` / `waterPlane` / `OnEnable` / `OnDisable` / `OnValidate` / `LateUpdate` / `ApplyNow`
- Change:
  - 资产侧：新增 384×832 ARGB32 反射 RT（`Depth Stencil Format = None`、Point、无 mipmap、`enableRandomWrite=false`），走全局 `_ReflectionTex`，材质无对应槽；新增 `WaterLake.mat`（shader `Expedition/Water2D`）；`TagManager.asset` 第 6 层命名 `WaterReflectable`；`WaterReflectionFeature` 作为 sub-asset 注册进 `PC_Renderer.asset` 的 `rendererFeatures`（index 1，`reflectLayers`=bit6 only、`reflectionTexture` 指向该 RT、`disableInSceneView=true`、`renderPassEvent=450`）；`/Game/P1/Player`、`Enemy1`、`Enemy1 (1)`、`Enemy1 (2)` 及全部子节点移到 `WaterReflectable`；`/Game/P1/WaterLake` 为内置 Plane（去 Collider），世界 y=-17.35、layer=`Water`(4)、挂 `WaterMirrorSource`（`waterPlane` 自指、`autoUpdate=true`）。
  - 相机门控改为**场景侧静态门控**：`WaterReflectionFeature` 删除 `[SerializeField] Camera targetCamera` 及配套判断/日志字段（`m_LoggedMissingCamera`），`AddRenderPasses` 改读 `WaterMirrorSource.ActiveCamera`——`gate == null` 时静默 return（场景无水面不算配置错误，不再逐帧 LogError），`cameraData.camera != gate` 时 return；`cameraType`/`targetTexture`/`isSceneViewCamera`/RT/深度/Render Graph 逻辑不动。`WaterMirrorSource` 新增 `[SerializeField] Camera mirrorCamera`（场景内 `/Game/GameCamera`，同场景引用合法可序列化）与 `public static Camera ActiveCamera { get; private set; }`；`OnEnable` 写 `ActiveCamera = mirrorCamera`（`mirrorCamera == null` → `LogError` 一次，`[ExecuteAlways]` 下反复触发靠 `m_LoggedMissingCamera` 去重），`OnDisable` 仅在 `ActiveCamera == mirrorCamera` 时清空；`LateUpdate`/`ApplyNow` 的 `_WaterPlaneY` 写入不变。
- Verification: 未验证：待 unitymaster 重编译 + 接线 + 截图。上一轮已实测（内存态设定相机时）：`unity recompile --strict` errors 0 / warnings 0，RT 内容非空（alpha>8 占 3.35%，4 角色像素在位），逐角色「倒影带 vs 精灵带」亮度差 `dFlip/dSame` = 0.74/0.83/0.81/0.79（均 <1，正确垂直镜像），截图 `docs/evidence/ui/water-02-reflection-rt.png`、`water-03-noui.png`、`water-07-compare.png`、`water-08-final.png`、`water-09-zoom.png`。本轮改动自检仅：括号平衡、UTF-8 无 BOM、LF、`grep targetCamera` = 0。
- 已知约束: **`WaterReflectionFeature` 是 `PC_Renderer.asset` 的 sub-asset，无法序列化「资产 → 场景对象」的引用**（`SaveAssets` / `SaveAssetIfDirty` / `ApplyModifiedProperties` / `ForceUpdateImport` 四种写法落盘后 YAML 恒为 `fileID: 0`，Inspector 显示 `None (Camera)`），这是 `targetCamera` 方案作废的原因；场景 → 场景引用不受影响，故相机引用留在 `WaterMirrorSource.mirrorCamera`，资产侧只读静态门控。也不使用 `Camera.main`（AGENTS.md §5 禁止 `GameObject.Find*` 类查找），缺引用必须显式报错。`[ExecuteAlways]` 回归通过：毒化 `_WaterPlaneY=12345` 后重开场景，未手动调用即回到 -17.35。

## Delta: 湖泊水面倒影资产与场景接线（RT / 材质 / 层 / Feature / 水面 quad / 相机门控）
- Task/source: coder 交付水面反射代码与 shader 后的资产接线轮次（unitymaster，2026-12-04，共三轮）
- Affected paths: `261128GJ/Assets/Textures/WaterReflection.renderTexture`, `261128GJ/Assets/Materials/WaterLake.mat`, `261128GJ/Assets/Settings/PC_Renderer.asset`, `261128GJ/ProjectSettings/TagManager.asset`, `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Change: 384×832 ARGB32 反射 RT（Depth Stencil=None、Point、无 mipmap、`enableRandomWrite=false`），走全局 `_ReflectionTex`；`WaterLake.mat`（shader `Expedition/Water2D`）；第 6 层 `WaterReflectable`；`WaterReflectionFeature` 为 `PC_Renderer.asset` sub-asset（index 1，`reflectLayers`=bit6、`reflectionTexture` 指向 RT、`disableInSceneView=true`、`renderPassEvent=450`）；`/Game/P1/Player` 与 3×`Enemy1*` 及全部子节点移到 `WaterReflectable`；`/Game/P1/WaterLake` 为内置 Plane（去 Collider），世界 y=-17.35、layer=`Water`(4)、挂 `WaterMirrorSource`。
- 相机门控最终形态: `WaterReflectionFeature` **不再有** `targetCamera` 字段（经证实 renderer sub-asset 无法序列化「资产 → 场景对象」引用，四种落盘写法后 YAML 恒为 `fileID: 0`）；改为场景侧 `WaterMirrorSource.mirrorCamera`（同场景引用，已落盘为 `mirrorCamera: {fileID: 378369661}` = GameCamera 的 Camera 组件）+ 静态 `WaterMirrorSource.ActiveCamera` 门控，资产侧只读静态量且无兜底查找。
- Verification: `unity recompile --strict` → errors 0 / warnings 0；重开场景后不手动调用即 `_WaterPlaneY=-17.350000`（毒化 99999 后自动恢复），`ActiveCamera=GameCamera`；RT `alpha>8`=10711（与首轮基线 10711 偏差 0.00%）、`nonBlack`=10084；四角色「倒影带 vs 精灵带」亮度差 `dFlip/dSame`=0.736/0.826/0.807/0.787（与首轮逐位一致，正确垂直镜像）；console 清空后 0 error / 0 warning。截图 `docs/evidence/ui/water-12-final.png`、`water-13-rt-final.png`。
- 已知约束: 编辑器非播放态依赖 `WaterMirrorSource` 的 `[ExecuteAlways]` `OnEnable` 写入门控与 `_WaterPlaneY`；本轮接线后曾观察到组件需一次 disable→enable 才刷新 `ActiveCamera`，但**存盘并重开场景后自动恢复**，无需人工触发。`WaterLake` 的 localPos `(0.4,-0.15,0.6)` / scale `(0.8,1,0.75)` 由 `GameCamera` 视口反推，美术改相机后需复调。已顺手清掉旧的 `targetCamera` 残键（Unity 重新序列化，非手改 YAML）。
