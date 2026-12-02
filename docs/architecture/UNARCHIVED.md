# UNARCHIVED

> 本文件只暂存「待归档」的架构变更 delta。archivist 归档后必须删除对应条目。
> 不要在这里堆积历史记录——历史应已并入 `INDEX.md` / 模块文档。
>
> 追加 delta 的格式见 `AGENTS.md` 的 `## 架构文档维护格式约定`。
>
> 2026-12-03（HEAD = `8be1d2a`）归档核对：`Sprite3D 帧动画机 + _FlipU` 已归档进 `ui/world-frame-animation.md` 并从本文件删除；其余 15 条仍未满足「代码已在 HEAD」条件，全部保留。每条末尾的 `- HEAD 状态:` 行给出当前具体未提交文件；此前记录的 Blocked 原因在 `b11888e` 之后未变。文末另有本轮核对出的旁支事实，待并入叶子文档。

## Delta: 世界精灵恢复渲染 + 图标批量转为 Sprite + P2/P3 取消整页背景

- Task/source: 交接稿 Part A–D（世界层不可见 / 图标导入类型错误 / 页面整页背景挡住世界）
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`, `261128GJ/Assets/Textures/Icon/**/*.png.meta`
- Change: `ExpeditionPreview` 场景内 `/Background Camera` 改为 cullingMask=Everything、clearFlags=SolidColor、背景 `#F4EFE3`、position `(0,0,-10)`、tag=MainCamera；`/Game` 归零，`/Game/Battle` localPosition `(0,0,0)`、localScale `0.78125`（=2 世界单位，因图标 PPU 100 且图幅 256px），SpriteRenderer 改用项目内 `Assets/Textures/Icon/4.1_消耗品/生命泉.png`（guid `3be70a7cb5846eb4aaede49207185739`），不再依赖包内置 Editor-only `Square`。`Assets/Textures/Icon` 下 66 张 PNG 的 importer 就地改为 Sprite/Single/PPU100/alphaIsTransparency/Bilinear/Clamp/无 mipmap，GUID 全部保留。P2、P3 页根 `Image` 置 `enabled=false`（组件保留），内容区 `EquipCard`/`AttributeCard`/`FacilityCard`/`Row0..Row4` 的 alpha 设 0.82 以保留可读性。
- Verification: 编辑器读回 camera cullingMask=-1 / clearFlags=SolidColor / bg RGBA(0.957,0.937,0.89,1) / pos (0,0,-10) / tag MainCamera（`Camera.main` 非空）；Battle 世界 bounds 2.00×2.00，屏幕 554×554px = 43.3%×20.0%（1280×2772）。Play Mode 截图 `docs/evidence/ui/{p1-world-sprite,p2-nobg,p3-nobg}.png`（1280×2772）确认精灵可见、P2/P3 无整页底色且文字可读；Console 0 error 0 warning。图标 66/66 转为 Sprite（7 个分类目录各抽样 `textureType=8 spriteMode=1`，`LoadAssetAtPath<Sprite>` 非空）。
- 保留原因: 该 delta 完全落在 `261128GJ/Assets/Scenes/ExpeditionPreview.unity`，而该文件工作区有未提交改动；场景侧的相机/节点接线无法与已提交快照区分，按约定不归档。仅代码侧事实（`Icon/` 66 张 Sprite、P2/P3 页根背景）已并入 `ui/visuals.md` 与 `ui/world.md`。
- Blocked: 待 `261128GJ/Assets/Scenes/ExpeditionPreview.unity` 提交后归档（2026-12-03 核对：该文件仍 `M`，HEAD 不含相机/节点改动）
- HEAD 状态: 仍未提交（`261128GJ/Assets/Scenes/ExpeditionPreview.unity` 为 `M`；`8be1d2a` 只提交了帧动画接线，HEAD 仍不含本条相机/节点改动）

## Delta: 物品详情「检视」——IconCamera RenderTexture + 拖拽转动

- Task/source: 人类需求「物品详情立绘用专用 IconCamera 渲染到 RenderTexture，并可在立绘区拖动轻微转动（检视/转台手感）」；随后追加指定：正交相机 + 斜置构图、跟手一部分、30°/45° 软钳制
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`（新增）, `261128GJ/Assets/Scripts/UI/Sheets/ItemDetailSheet.cs`, `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`（新增）
- Change:
  - **`IconInspector`（UI 层，`Expedition.UI` asmdef 内）**：实现 `IBeginDragHandler/IDragHandler/IEndDragHandler`，只旋转序列化的 `iconPivot`（立绘主体，**不是**相机）。相机保持正交；厚度感靠「斜置 + 偏航耦合」：`pitch = RestPitch*(faceCameraBias?1:0) + 俯仰 + yaw*PitchCoupling`、`roll = RestRoll*(faceCameraBias?1:0) + yaw*RollCoupling`、`yaw = 偏航`，以 `Quaternion.Euler(pitch, yaw, roll)` 写 `localRotation`。**直接写 localRotation 而非走 IUiTween**：这是拖拽驱动的状态而非补间动画，并发补间会互相打架（与 Pager 拖拽 alpha 同一约定，已注释说明）。
  - **手感常量**（全部 `const` + 注释）：`SoftLimit=30`、`HardLimit=45`、`PitchSoftLimit=14`、`PitchHardLimit=20`、`PitchCoupling=0.16`、`RollCoupling=-0.05`、`RestPitch=6`、`RestRoll=0`、`Smoothing=12`；可调序列化项 `degreesPerUnit=0.35`、`followFactor=0.45`（`[Range]`）、`returnToRest`、`faceCameraBias`。
  - **软钳制** `SoftClamp(x, soft, hard)`：`|x| ≤ soft` 线性；超出部分 `soft + (hard-soft)*(1-e^(-over/(hard-soft)))`，单调、渐近、永不超过 hard；偏航与俯仰共用同一条曲线。跟手映射 `RawTarget = 拖动量 * degreesPerUnit * followFactor`（因此不是 1:1 跟鼠标）。
  - **空安全**：`iconPivot` 未接线时 `Awake` 告警一次并 `enabled = false`，不抛异常。
  - **`ItemDetailSheet`**（该文件的 RT/RawImage/inspector 字段与 `BindIconTexture` 由并行 agent 先落，本次对齐其 API）：`Open` 在 `Apply` 后调 `inspector.ResetInspection()`；`Apply` 通过 `inspector.SetIcon(sprite)` 把大图交给主体渲染器（不直接摸 `Transform`），有图标时启用 `artTexture`（RawImage 显示序列化 `iconTexture`），无图标时回退稀有度色块 + 字形。`Open(ItemEntry)` 签名未变，`GameBootstrapper` 调用点不受影响。
- Verification: `unity recompile --strict` → `0 error / 0 warning`（`compilationFailed=false`，`consoleErrors=0`，`consoleWarnings=0`）。新增 `IconInspectorTests` 9 项全通过。PlayMode 未运行（编辑器被占用且场景刚被并行 agent 改动，避免干扰）。
- 待场景侧完成（代码已就绪，**仍是未提交的场景改动**）：`Assets/Textures/IconInspect.renderTexture` 已存在；`IconCamera` 需 `targetTexture` 指向它、`clearFlags = SolidColor` 且背景透明、near/far 覆盖主体；`/Icon` 需从相机同位 `(2778,2778,-10)` 前移（z 更负或缩小距离）并挂到 `IconPivot` 之下；图标与相机放到未被 `/Game/Square` 覆盖的专用 layer；`ArtImage` 的 `Image` 换成 `raycastTarget = true` 的 `RawImage`；最后在 Inspector 里接 `iconPivot`/`iconRenderer`/`iconTexture`/`artTexture`/`inspector`。
- 保留原因: 本 delta 的「待场景侧完成」依赖 `ExpeditionPreview.unity` 的未提交改动，属在途工作；代码侧（`IconInspector` 旋转/软钳制/取消归位、`ItemDetailSheet` API、`IconInspect.renderTexture`）已并入 `ui/sheets.md`。
- Blocked: 待 `261128GJ/Assets/Scenes/ExpeditionPreview.unity` 提交后归档（代码侧 `IconInspector.cs`/`ItemDetailSheet.cs` 已在 HEAD，场景接线仍在工作区）
- 已与源码核对（2026-12-03）: 场景 `IconCamera` 实际为 `orthographic: 0`（透视）+ 斜置构图，不是正交；`ui/sheets.md` 已按场景改正。
- HEAD 状态: 仍未提交（`261128GJ/Assets/Scenes/ExpeditionPreview.unity` 的 IconCamera / IconPivot / ArtImage 接线；代码侧已在 `ui/sheets.md`）

## Delta: P1 战斗区分支彻底移除（残留预制体）

- Task/source: 战斗区分支已删除后的人工审计——`Assets/Prefabs/UI/` 与 `Assets/Materials/` 中仍有引用已删脚本的残留
- Affected paths: `261128GJ/Assets/Prefabs/UI/FloatingText.prefab`, `261128GJ/Assets/Materials/IconLit3D.mat`（疑似）
- Change: 2026-12-02 只读核对发现 `261128GJ/Assets/Prefabs/UI/FloatingText.prefab` 仍在磁盘与 git 中，但其根组件 `FloatingTextView` 已随战斗区分支删除，属**悬浮脚本预制体**；`HeroUnit.prefab`、`MobUnit.prefab` 已不存在。尚未删除、尚未核实 `IconLit3D.mat` 是否引用被删脚本。
- Verification: 未验证（未在编辑器打开预制体；`git ls-files 261128GJ/Assets/Prefabs/UI` 仍列出 `FloatingText.prefab`）。
- 保留原因: 涉及 `Assets/` 下资源删除与 3D 图标管线未提交改动，需人工决定，archivist 不自行改动源码/资源。
- Blocked: 待人工决定删除 `FloatingText.prefab` 并提交后归档（2026-12-03 核对：该 `.prefab` 仍在磁盘，`Prefabs/UI` 共 11 个；`ui/prefabs.md` 已把清单写成 11 个，本 delta 删除动作仍未发生）
- HEAD 状态: 仍未提交（删除动作未发生；`261128GJ/Assets/Prefabs/UI/FloatingText.prefab` 仍受版本控制）

## Delta: IconInspector 松手归正改为 0.5s 弹性缓动

- Task/source: 交接稿「RT 检视视图松手回正从硬切改为弹性回正（0.5s 内到位）」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`
- Change: `OnEndDrag` 不再调 `RestoreRestPose` 硬切，改为 `BeginReturn()`：快照 `returnFromYaw/returnFromPitch` + 清零 `returnElapsed` + 置 `returning=true`，本帧不写任何角度。`Tick(float)` 分两路：`returning` 时走新增 `TickReturn`，按 `EaseOutBack`（纯静态函数，过冲系数 `ReturnOvershoot=0.85`，峰值 1.02658 @ t≈0.694，即 2.66% 过冲）插值，取 `Mathf.LerpUnclamped` 以保留过冲负角、**绕开 `SoftClamp`**；累加时间 >= `returnDuration-1e-6` 时精确赋 0 并精确写 `(RestPitch,0,RestRoll)`。新增序列化 `returnDuration`（默认 0.5f，`OnValidate` clamp 到 `[MinReturnDuration=0.01f, MaxReturnDuration=0.5f]`），新增只读 `IsReturning`/`ReturnDuration`。`OnBeginDrag`/`OnDrag`/`DragBy` 调 `CancelReturn()` 立刻打断缓动。
- Verification: 镜像工程 `Unity.exe -batchmode -runTests -testPlatform EditMode` 实跑 `IconInspectorTests` 16/16 passed、全量 EditMode 98/98 passed。
- 保留原因: 同一工作流里存在未提交的 `IconInspector.cs` / `IconInspectorTests.cs`（3D 图标管线），代码与测试原文与已提交版本无法逐行区分；正文已并入 `ui/sheets.md`，整条在未提交改动落地后再删。
- Blocked: 待 `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs` 提交后归档（2026-12-03 核对：`returnDuration`/`IsReturning` 已在 HEAD `IconInspector.cs`，HEAD 的 `IconInspectorTests.cs` 有 19 个 `[Test]`；delta 正文的 0.5s `EaseOutBack` 已在 `ui/sheets.md`）
- HEAD 状态: 代码侧已在 HEAD（`261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`、`261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs` 均不在未提交列表，事实已并入 `ui/sheets.md`）；仅因原文无法与已提交版本逐行区分而保留

## Delta: 3D 图标光照管线（IconLit3D）场景接线

- Task/source: 交接稿「物品图标用 3D 光照渲染，而不是平面 Sprite」
- Affected paths: `261128GJ/Assets/Materials/IconLit3D.mat`, `261128GJ/Assets/Shaders/IconLit3D.shader`, `261128GJ/Assets/Meshes/IconQuad.asset`, `261128GJ/Assets/Textures/Utility/MaskWhite.png`, `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Change: 新增 lit 3D 图标着色器、四边形网格与遮罩贴图（提交 `8de0b93`）；场景侧接线与 `IconInspector` 旋转主体/测试仍在并行编辑（工作区未提交）。
- Verification: 截图 `docs/evidence/ui/icon3d-*.png`（front / lit-yaw0 / lit-yaw35 / lit-yawm35 / shadow-proof）；无测试结论。
- 保留原因: 全部依赖工作区未提交的 3D 图标管线文件与场景改动，属在途工作，不能作为已归档事实。
- Blocked: 待 `261128GJ/Assets/Scenes/ExpeditionPreview.unity` 的场景接线提交后归档（shader/网格/材质已在 `8de0b93`；场景接线仍在工作区）
- HEAD 状态: 仍未提交（`261128GJ/Assets/Materials/IconLit3D.mat`、`261128GJ/Assets/Shaders/IconLit3D.shader` 为 `M`；场景接线不在 HEAD）

## Delta: 3D 检视换图走 MaterialPropertyBlock + 展示底板稀有度着色 + 新增 Expedition/SpriteLit2D

- Task/source: 人类需求「修复 3D 检视贴图不切换 / 展示底板按稀有度着色 / 新增同款受光 2D Sprite shader」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `261128GJ/Assets/Scripts/UI/Sheets/ItemDetailSheet.cs`, `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`, `261128GJ/Assets/Shaders/SpriteLit2D.shader`（新增）, `261128GJ/Assets/Materials/SpriteLit2D.mat`（新增）
- Change: `IconInspector.iconRenderer`（`IconInspector.cs:91`）类型从 `SpriteRenderer` 放宽为基类 `Renderer`；解析顺序改为 `IconInspector.ResolveRenderer`（`IconInspector.cs:220`）`GetComponentInChildren<SpriteRenderer>` → 未命中再 `GetComponentInChildren<MeshRenderer>`。`IconInspector.SetIcon`（`IconInspector.cs:249`）对 `SpriteRenderer` 保留老的 `.sprite` 路径，对 `MeshRenderer` 改用 `MaterialPropertyBlock` 写 `_MainTex`（**禁止 `renderer.material`**）；`sprite == null` 时写入缓存的 1×1 全透明 `Texture2D`（`IconInspector.TransparentTexture`，`IconInspector.cs:285`）而非 `null`。`ItemDetailSheet` 新增序列化字段 `showPlaneRenderer` / `showPlaneRarityStrength` / `showPlaneNeutralColor`，`ItemDetailSheet.Apply` 用纯函数 `ItemDetailSheet.ShowPlaneColorFor(int, Color, float)`（`UiTheme.RarityBadge` 结果按 strength 与 neutral 做 `Color.Lerp`，rarity clamp 到 [1,5]）经 `MaterialPropertyBlock` 写 `_BaseColor`；`Apply(null)` 与 `Hide()` 复原 neutral。新增 `Assets/Shaders/SpriteLit2D.shader`（`Expedition/SpriteLit2D`）：`Universal2D` + `UniversalForward` 两个主 pass 共用同一份 HLSL 光照数学（`_DiffuseWrap` / `_LightBoost` / `_AmbientBoost` / `_SpecStrength` / `_Gloss` / `_EdgeDarken` / `_ShadowStrength` 的属性名与默认值逐项对齐 `IconLit3D`），伪法线用 UV 穹顶 + 3 次贴图亮度梯度（`_MainTex_TexelSize`）按 `_ReliefStrength` 插值；遮罩不做 clip，改为乘进亮度并再乘一次 alpha。`Open(ItemEntry)` 签名未变。
- Verification: 镜像到 `E:\TempUnityCheck\proj` 后 `Unity.exe -batchmode -runTests -testPlatform EditMode` 输出 `EXITCODE=0`，`total=101 passed=101 failed=0`（`IconInspectorTests` 19/19，含新增 `MeshRendererReceivesIconTextureViaPropertyBlock` / `NullIconClearsToTransparentTexture` / `ShowPlaneColorForMapsRarity`）；日志 `Shader error` 0 处、`error CS` 0 处。`-executeMethod` 探针 `ShaderUtil.ShaderHasError` → `Expedition/IconLit3D hasError=False supported=True`、`Expedition/SpriteLit2D hasError=False supported=True`。实际渲染探针：Forward 与临时 Renderer2D 两种 pipeline 下用 `SpriteLit2D.mat` 渲染 64×64 RenderTexture，中心像素 (0.471,0.416,0.216) 为非背景亮色、角落为背景色，两个 pass 均真实出图。
- 待场景接线（本次未改场景/预制体）: `/inspector/ShowPlane` 的 `MeshRenderer` 需绑到 `ItemDetailSheet.showPlaneRenderer`；`/inspector/IconPivot/Icon3D` 保持留空，由代码自动解析。
- 保留原因: 场景（`ExpeditionPreview.unity`）与预制体有并行 agent 的未提交改动，本次按要求一律未触碰，接线由场景侧完成。
- Blocked: 待 `261128GJ/Assets/Scenes/ExpeditionPreview.unity` 的 `/inspector/ShowPlane` 接线提交后归档（`IconInspector.cs`/`ItemDetailSheet.cs`/`SpriteLit2D` 已在 `efba0d5`；`ui/sheets.md` 已登记代码侧）
- HEAD 状态: 仍未提交（`261128GJ/Assets/Scenes/ExpeditionPreview.unity` 的 `/inspector/ShowPlane` 接线；代码侧已在 `ui/sheets.md`）

## Delta: 世界层改用 GameManager（enum 状态机 + entry 表），WorldScenePresenter 废弃

- Task/source: 交接要求「新建 GameManager 用纯 enum 状态机 + entry 表管理世界层渲染内容激活切换，替代 WorldScenePresenter」
- Affected paths: `261128GJ/Assets/Scripts/UI/World/GameManager.cs`（新增，+ `.meta`）, `261128GJ/Assets/Scripts/UI/World/WorldScenePresenter.cs`（`WorldScenePresenter` 类加 `[System.Obsolete]`）, `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs`（字段 `world` 类型）, `261128GJ/Assets/Tests/EditMode/GameManagerTests.cs`（新增，+ `.meta`）
- Change: 新增 `ExpeditionAnew.UI.GameManager`（`Expedition.UI` asmdef 内）：`enum WorldState{P1,P2,P3}`、`[Serializable] class WorldEntry{state,root:GameObject,backgroundCamera,cameraBackground,fadeSeconds}`、`entries[]`/`initialState`/`pager`/`subscribeToPager`。`ApplyPage(int)` 经 `WorldSceneStateMap.FromPage` 的钳制规则再加显式翻译（越界→P1，不抛）；`ApplyState(WorldState,bool)` 幂等（`applied && state==current` 直接返回，不重写相机）；空 `root` 条目静默跳过；`OnEnable` 订阅 `PagePager.PageChanged` 并用 `CurrentPage` 对齐一次，`OnDisable`/`OnDestroy` 退订（带 `subscribed` 幂等位）。**不做淡入**：世界根只有 Transform + `SpriteRenderer`，`IUiTween` 入口只接受 `CanvasGroup`/`RectTransform`，且 AGENTS.md §5 禁止绕过门面调 XTween，故硬切 `SetActive`，`fadeSeconds` 仅保留为迁移字段。`WorldScenePresenter` 加 `[System.Obsolete]`（文件未删）；`GameBootstrapper.world` 字段类型改为 `GameManager`（字段名与 `OnPageChanged` 转发不变）。`WorldSceneState`/`WorldSceneStateMap` 未改。
- Verification: 镜像 `E:\TempUnityCheck\proj` 跑 `Unity.exe -batchmode -runTests -testPlatform EditMode`：全量 `total=107 passed=107 failed=0`、`EXITCODE=0`；单跑 `-testFilter GameManagerTests` 为 `total=6 passed=6 failed=0`。日志 `error CS` / `warning CS` / `Shader error` 均为 0 处。
- 待场景接线（未改场景）: 场景根需新建 `GameManager` 宿主（建议挂 `/Game`，其下已有 P1/P2/P3 子节点）并接 `entries`（P1→`/Game/P1`、P2→`/Game/P2`、P3→`/Game/P3`）、`pager`→`Game UI/Pages` 上的 `PagePager`；`GameBootstrapper.world` 指向该 `GameManager`；`/Game/P3` 占位子树尚不存在（代码已允许空 root）。
- Blocked: 待 `261128GJ/Assets/Scenes/ExpeditionPreview.unity` 的 `GameManager` 宿主接线提交后归档（`GameManager.cs`/`GameBootstrapper.world` 已在 `a6149dc`，`ui/world.md` 已改为以 `GameManager` 为权威符号）
- HEAD 状态: 仍未提交（`261128GJ/Assets/Scenes/ExpeditionPreview.unity` 的 `GameManager` 宿主接线；代码侧已在 `ui/world.md`）

## Delta: IconLit3D 背面 UV 镜像修复 + 新建 Expedition/Sprite3D（PBR 立牌）+ IconLit3D 1.mat → Sprite3D.mat

- Task/source: 交接需求「修 IconLit3D 贴图左右镜像 / 新建 3D 立牌 shader / 预留金属度粗糙度贴图槽位」（含两轮补充指令：重命名材质换 shader、支持全部 URP 光照类型）
- Affected paths: `261128GJ/Assets/Shaders/IconLit3D.shader`, `261128GJ/Assets/Shaders/Sprite3D.shader`（新建 + `.meta`）, `261128GJ/Assets/Materials/Sprite3D.mat`（由 `IconLit3D 1.mat` 重命名，`.meta` 同步重命名）, `261128GJ/docs/evidence/ui/sprite3d-*.png`
- Change:
  - `IconLit3D`：新增 `_BackfaceFlip`（`[Toggle]`，默认 1）与 `CBUFFER` 字段；通用片段新增 `ApplyBackfaceFlipUV()`，把 `FRONT_FACE_SEMANTIC` 包进 `FragInput` 结构，`Frag` 里用 `IS_FRONT_VFACE` 求 `faceSign` 后**先翻 U 再应用 `_ST`**（`u = faceSign>0 ? uv.x : 1-uv.x`，之后才乘 `st.x/st.z`），避免 offset 非 0 时二次偏移。`_BackfaceFlip == 0` 时 `faceSign` 被 `lerp` 钉成 +1，退化为原行为便于对比。仅 `UniversalForward` 主 pass 做翻转；`ShadowCaster` / `DepthOnly` / `DepthNormals` 不采样 albedo，保持原样。顶点不再写 `TRANSFORM_TEX`，改为传原始 UV。
  - `Sprite3D`（新）：`Expedition/Sprite3D`，URP PBR 立牌。属性含 `_MainTex`/`_BaseColor`/`_AlphaClip`+`_Cutoff`、`_UseNormalMap`+`_BumpMap`+`_BumpScale`、`_ReliefStrength`（默认 0 = 走几何法线）、`_UseMetallicMap`+`_MetallicGlossMap`+`_Metallic`+`_Smoothness`、`_OcclusionMap`+`_OcclusionStrength`、`_MaskTex`/`_MaskChannel`/`_MaskCutoff`/`_MaskStrength`、`_LightBoost`/`_AmbientBoost`/`_EdgeDarken`、`_Cull`/`_BackfaceFlip`/`_ShadowCutoff`；`_SpecStrength`/`_DiffuseWrap`/`_Gloss`/`_ShadowStrength` 保留为 `[Deprecated]` 只为材质切换不丢值。Pass：`UniversalForward` + `ShadowCaster` + `DepthOnly` + `DepthNormals`（不写 `UniversalGBuffer`）。
  - 光照：不用 `UniversalFragmentPBR`，改为 `InitializeBRDFData` + `LightingPhysicallyBased` 逐光累加——因为 `_LightBoost` / `_AmbientBoost` 必须分别乘「所有直接光之和」和「所有间接光」，`UniversalFragmentPBR` 内部已把两者合流，无法拆开。主光用 `GetMainLight(shadowCoord, positionWS, shadowMask)`；附加光用 `GetAdditionalLightsCount()` + `LIGHT_LOOP_BEGIN/END` + `GetAdditionalLight(lightIndex, positionWS, shadowMask)`（宏在 Forward+ 下走 cluster 索引，手写 for 会算错），因此覆盖 Point / Spot / Rect / 附加 Directional，cookie 与附加光阴影由 `GetAdditionalLight` 内部处理。
  - 切线：`IconQuad` / 内置 Plane 无 `TANGENT` 通道，`Sprite3D` 在 `dot(tangentWS,tangentWS) < 1e-6` 时改走 `BuildTangentBasisFromDerivatives`（ddx/ddy 重建切线基），有切线的高模仍用手工 TBN。
  - 材质：`Assets/Materials/IconLit3D 1.mat` → `Sprite3D.mat`，**GUID `08052d9faa1560f4596d364a8cf6f18f` 保留**，`m_Name` 改 `Sprite3D`，`m_Shader` 指向新 shader；`_MainTex`（`pic.png`）与 `_MaskTex`（`MaskWhite.png`）保留；`_LightBoost 2.45`/`_DiffuseWrap .445`/`_ShadowStrength 0`/`_EdgeDarken .5`/`_Gloss 20`/`_SpecStrength .3`/`_Cutoff .113`/`_AmbientBoost .25` 等原调值保留，新增属性取默认值（`_Metallic 0`、`_Smoothness .5`、`_AlphaClip 1`、`_UseMetallicMap 0`、`_BumpScale 1`、`_OcclusionStrength 1`）。`_ReliefStrength` 由 1 改为 **0**（Sprite3D 定位是「真 3D 面片走几何法线」，保留 1 会把 P1 背景变回伪穹顶法线）。`Assets/Materials/IconLit3D.mat` 与 `IconLit3D 2.mat` 未改动。
- Verification:
  - `ShaderUtil.ShaderHasError` / `GetShaderMessages`：`Expedition/IconLit3D hasError=False supported=True msgCount=0`；`Expedition/Sprite3D hasError=False supported=True msgCount=0`；`Expedition/SpriteLit2D hasError=False supported=True msgCount=0`。
  - 镜像实测（64×64 RT，程序化左红右蓝 + 左上白块贴图，正交相机，Plane 分别 `rotation=(90,0,0)` / `(90,180,0)`）：Sprite3D `meanFront=0.5169 meanBack=0.5097`，`A_vs_B_MAE=0.0090`（<0.02），`A_vs_flipX(B)_MAE=0.2794`（>0.05）→ PASS；IconLit3D `A_vs_B_MAE=0.0000`，`A_vs_flipX(B)_MAE=0.5773` → PASS。**负对照** `Sprite3D` 设 `_BackfaceFlip=0` 时 `A_vs_flipX(B)_MAE=0.0093`、`A_vs_B_MAE=0.2794`，精确复现原始镜像 bug，证明修复项确实生效。
  - 金属度/光滑度：`_Metallic` 0→1 图像 MAE `0.0743`；`_Smoothness` 0.1→0.9 maxLuma `0.2889→0.3699`（delta `0.0810`）、图像 MAE `0.0467`，均 EFFECTIVE。
  - 光照类型：`Directional` delta `0.4913`、`Point` intensity 0→5 delta `0.5502`、`Spot` 0→5 delta `0.2725`（阈值 0.05）；同场景 `Universal Render Pipeline/Lit` 对照组三项均 PASS，排除测试场景自身无光。
  - EditMode 全量：`Unity.exe -batchmode -runTests -testPlatform EditMode` 于镜像工程 `E:\TempUnityCheck\proj` 得 `total=107 passed=107 failed=0 skipped=0 result=Passed`，`EXITCODE=0`（基线未退化）。
  - 截图：`docs/evidence/ui/sprite3d-front.png`、`sprite3d-back.png`、`sprite3d-light-{directional,point,spot}.png`。
- 已知约束：`Sprite3D` 只有 `UniversalForward`，Deferred 渲染器下走 forward 补充渲染路径（`AlphaTest` 队列本身就不会进 GBuffer），这是 URP 官方支持的行为；项目 `PC_Renderer.asset` 实际为 **Forward+**（`m_RenderingMode: 2`，枚举 `Forward=0 / Deferred=1 / ForwardPlus=2`），故 shader 声明 `_CLUSTER_LIGHT_LOOP`。`Sprite3D.mat` 被 `ExpeditionPreview.unity` 的 `/Game/P1/Background`（原 `IconLit3D 1.mat` 引用点，`MeshRenderer` 行 `guid: 08052d9f…`）引用，GUID 不变故引用未断。
- 已与源码核对（2026-12-03）: `IconLit3D.shader` 的 `_BackfaceFlip`/`IS_FRONT_VFACE` 仍在 HEAD；但工作区中 `IconLit3D.mat` 与 `IconLit3D 2.mat` 已把 `m_Shader` 由 `IconLit3D`（`fbcda26f…`）改指 `Expedition/Sprite3D`（`f56a6d9b…`），正文「两者未改动」的假设已被工作区覆盖。
- Blocked: 待 `261128GJ/Assets/Shaders/IconLit3D.shader`、`261128GJ/Assets/Materials/Sprite3D.mat` 及 `IconLit3D*.mat` 提交后归档（HEAD 的 `Sprite3D` 仍是带 `_BackfaceFlip` 的旧版；工作区没有 `_BackfaceFlip`，与正文「Sprite3D 删背面翻转」冲突）
- HEAD 状态: 仍未提交（`261128GJ/Assets/Materials/IconLit3D.mat` 为 `M`；`IconLit3D 2.mat` 与 `Sprite3D.mat` 在工作区被删除；替代材质 `261128GJ/Assets/Materials/3D.mat` 等为 `??`）

## Delta: PagePager 手势改每帧轮询 + 轴分流（横向翻页 / 纵向让 ScrollRect）

- Task/source: 用户要求「整块屏幕任意位置都能左右翻页」，且修正「命中 ScrollRect 就无条件让路」导致 P2/P3 永远翻不动的缺陷。
- Affected paths: `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`, `261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs`
- Symbols: `PagePager.PollPointer`/`StepGesture`/`StepPointer`/`BeginGesture`/`AdvanceGesture`/`LockGesture`/`TrackHorizontal`/`EndGesture`/`FinishDrag`/`CancelGesture`/`StopPointerGesture`/`ResetGesture`/`ReadPointerSample`, `GesturePhase`, `GestureOwner`/`GestureAxis`/`GestureDecision`, `ResolveOwner`/`LockAxis`/`DecideGesture`/`ControlTakesClick`/`ReevaluateAxis`, `ApplyTransitionVisuals`/`WarnCurrentPageAlpha`, `Tuning.VerticalDrag`
- Change: 手势入口由 `IBeginDragHandler/IPointerDownHandler` 事件改为 `Update` 内每帧轮询（`PagePager.PollPointer`，读 `Pointer.current` → `Touchscreen` → `Mouse`，无 legacy `Input.*`），状态机 `GesturePhase{Idle,Pending,LockedHorizontal,LockedVertical}` 以按下边沿起手、抬起边沿 Commit/Cancel；`Pages` 无 Graphic 也不再影响起手。命中判定、轴判定、归属决策拆成三条 `public static` 纯函数：`ResolveOwner(GameObject)→GestureOwner{None,Scroll,Control}`、`LockAxis(dx,dy)→GestureAxis?`（1.25 轴比，不明确返回 null）、`DecideGesture(GestureAxis,GestureOwner)→GestureDecision{None,Pager,Scroll}`（横向恒归 Pager，纵向仅在起手 ScrollRect 时让出）。另加 `ControlTakesClick`（Selectable 上位移低于 `EventSystem.pixelDragThreshold` 时不接管）与 `ReevaluateAxis`（每次手势一次 24px 重估）。`ApplyTransitionVisuals` 增加不变式守卫：非手势/非回弹时 `CurrentPage` 必为 `alpha=1`、可交互，否则以 `CurrentPage` 覆盖并 `[PagerDBG]` 告警一次（`WarnCurrentPageAlpha`，`warnedAlphaPages` 锁存）。保留 `GoTo` 签名、`CurrentPage`/`PageChanged`、`PageBinding`/`EnsureBindings`、圆点持久监听器、`logGestures`、`StaleGestureSeconds` 语义（轮询下简化为按下状态卡住的兜底）。实现接口保留但仅作兼容转发，且承担「`pointerDrag` 非空使 uGUI 置 `eligibleForClick=false`」从而阻止接管后补发 `onClick` 的作用。`ResetGesture` 刻意不清 `pointerWasPressed` / `suppressRearmWhileHeld`（只由轮询的抬起下降沿清除），否则手指仍按着时 `CancelGesture` 会立刻被当成新按下重新起手，形成每帧循环；让路后同一次按下也不再重新起手，须真正抬起后的下一次按下才重新武装。
- Verification: 未跑 Unity（并发约束：另一 agent 正在改 `Assets/Shaders/**`）。已用 Roslyn `csc`（`D:\U3D\u3d\6000.5.5f1\...\csc.dll`）对 `PagePager.cs` 与测试文件做类型检查，`EXIT=0`、0 error（仅 CS0649/CS0169 既有序列化字段告警）。EditMode 测试由 12 条增至 25 条，新增 `ResolveOwnerMapsScrollRectToScroll`/`ResolveOwnerMapsButtonToControl`/`ResolveOwnerMapsBareGraphicToNone`/`LockAxisHorizontal`/`LockAxisVertical`/`LockAxisAmbiguous`/`HorizontalAlwaysGoesToPager`/`VerticalOnScrollRectGoesToScroll`/`VerticalOnButtonGoesToNone`/`VerticalOnEmptyGoesToNone`/`ControlOwnerKeepsPendingUnderDragThreshold`/`HorizontalDragOnScrollRectStillPages`/`VerticalDragOnScrollRectHandsOff`/`AxisReevaluationOnlyOnce`/`AxisReevaluationCanHandBackOnce`/`PollingEdgeDetectionOpensAndClosesTheGesture`/`HandedOffGestureDoesNotRearmWhileFingerIsDown`。尚未执行 Test Runner。
- 已与源码核对（2026-12-03）: `PollPointer`/`StepPointer`/`AxisLockDistance` 等只存在于工作区 `PagePager.cs`，HEAD 版仍是 `OnBeginDrag` 事件式；工作区 `ExpeditionPagerGestureTests.cs` 现含 35 个 `[Test]`（HEAD 为 12），本 delta 的「25 条」已被后续 delta 覆盖。
- Blocked: 待 `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs` 与 `261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs` 提交后归档（两者在 HEAD 均不含该轮询实现）
- HEAD 状态: 仍未提交（`261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`、`261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs` 均为 `M`）

## Delta: Sprite3D 删除背面翻转 + 默认 Cull Back + 新增 _FlipV（修 V 上下反）

- Task/source: 用户要求「只从法线方向看，不需要背面支持」；随后反馈 `Expedition/Sprite3D` 贴图上下反，需可开关的 V 翻转。
- Affected paths: `261128GJ/Assets/Shaders/Sprite3D.shader`, `261128GJ/Assets/Materials/Sprite3D.mat`
- Symbols: `Shader "Expedition/Sprite3D"` Properties `_Cull`/`_FlipV`, `UnityPerMaterial` CBUFFER, `Frag`, `ApplyAspect`, `ApplyBackfaceFlipUV`（已删）, `FragInput`（已删）, `ShadowCaster` pass
- Change: 删除 `_BackfaceFlip` 属性/字段、`FragInput` struct（含 `FRONT_FACE_SEMANTIC`）、`ApplyBackfaceFlipUV` 函数、`faceSign`/`IS_FRONT_VFACE` UV 翻转链、法线贴图 X 轴镜像补偿、以及「背面时翻转法线」的双面光照补偿。`_Cull` 默认值 0 → 2（Cull Back），属性保留供调试；`ShadowCaster` pass 的 `Cull Off` → `Cull [_Cull]`。新增 `[Toggle] _FlipV`（默认 1）及对应 `half _FlipV`，UV 链固定三步：`TRANSFORM_TEX` → 翻 V → `ApplyAspect`，Fit 越界 discard 仍在 `ApplyAspect` 之后。材质补 `_FlipV: 1`。
- Verification: 镜像工程 `E:\TempUnityCheck\sprite3d` 批处理实测（`Unity.exe -batchmode -executeMethod`）：`ShaderHasError = False`，`ShaderMessageCount = 0`；实际游戏网格（内置 Plane + `Euler(-90,0,0)`）上 `_FlipV=1` 时 (64,100)=绿 (0,0.247,0,1)、 (64,28)=红 (0.267,0,0,1)，`_FlipV=0` 时两者互换，证明 toggle 生效且默认值正确；Fit 模式 2:1 贴图上下留边各 37px 对称（`_FlipV` 0/1 均对称）；正面中心 8×8 均值 `(0.1478,0.1426,0.1866,1)` 非黑，相邻像素差均值 H `0.019826` / V `0.018315`；转 180° 后 `maxAlpha=0`、`0/16384` 非零像素，Cull Back 生效。另修正上游遗留的 `[Tooltip(...)]` 行——它不是合法 ShaderLab 语法，会导致 parse error、`isSupported=False`、材质变洋红。
- 已知: 上述相邻像素差 0.0198 高于 0.01 目标，基线（HEAD 版 shader）同条件为 0.0133/0.0118，差异来自 `pic.png` 自身纹理内容而非摩尔纹（无导数重建法线）。
- 已知: 游戏实际用的是内置 **Plane**（`mesh 10209`，`m_LocalRotation` 为 `Euler(-90,0,0)`，见 `ExpeditionPreview.unity:695`），不是 Quad；两者 UV/朝向不同，验证必须用 Plane，用 Quad 会得到相反结论。
- 已知: 运行中的 Unity 编辑器会重新序列化 `Sprite3D.mat` 并剥掉新增的 float key，`_FlipV` 首次写入后丢失过一次，需确认持久化；`.shader` 新增属性后必须同步 `.mat`，否则材质用 shader 默认值。
- 已知: 探针脚本放 `Assets/Editor/` 会参与编译并炸整个工程（曾因 `Light.intensity` 挂在 `GameObject` 而非 `Light` 组件上触发 CS1061），验证脚本只能放 `261128GJ/AgentScripts/`（已被 `.gitignore` 覆盖）。
- 已与源码核对（2026-12-03）: 工作区 `Sprite3D.mat` 当前 `_Cull: 2`（`Sprite3D.mat:54`）、`_FlipV: 0`、`_AspectMode: 0`；`Sprite3D.shader` 主 pass `Cull [_Cull]`（`:205`），`ShadowCaster` `Cull Off`（`:393`），与后续 delta 一致。
- Blocked: 待 `261128GJ/Assets/Shaders/Sprite3D.shader`、`261128GJ/Assets/Materials/Sprite3D.mat` 提交后归档（HEAD 版仍是带 `_BackfaceFlip` 的旧 shader）
- HEAD 状态: 仍未提交（shader 侧部分内容已进 HEAD；`261128GJ/Assets/Materials/Sprite3D.mat` 在工作区被删除，替代材质多为 `??`）

## Delta: PagePager 修竖直让路阻断 P2/P3 滚动 + 判轴门槛上调到 12px

- Task/source: 用户实测「改造后 P2 上下滑动被莫名阻断」，要求定位根因并修复（P3 同）。
- Affected paths: `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`, `261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs`
- Symbols: `Tuning.AxisLockDistance`（新增，12f）、`PagePager.AdvanceGesture`、`PagePager.HandOff`（新增）、`PagePager.ApplyTransitionVisuals`、`PagePager.HasAppliedVisual`/`WriteVisual`（新增）、`PagePager.appliedVisuals`（新增）
- Change: 根因是**判轴门槛等于起手阈值**——`Pending` 里 `travel >= Tuning.HorizontalDrag(8px)` 就判轴，真实竖直滑动刚过 8px 时横向抖动常占优，被判 `Horizontal` 后 `DecideGesture` 返回 `Pager`，pager 于是接管、对命中的 ScrollRect 调 `StopMovement()`、横移轨道并清选中态，用户读作「上下滑动被阻断」。修复：新增 `Tuning.AxisLockDistance = 12f`，`AdvanceGesture` 的 Pending 分支改用它与起手阈值（8px，`Tuning.HorizontalDrag` 仍是「是否开始动」的判据）。竖直让路改为**零侵入**新方法 `HandOff()`：只把 `phase` 退回 `Idle` 并置 `suppressRearmWhileHeld`，不停惯性、不改 `ScrollRect.enabled/horizontal/vertical/content`、不碰 `EventSystem`、不动 `track`、不写任何 `CanvasGroup`；原让路路径的 `StopPointerGesture()` 调用改为此方法，轴重估为纵向时先还原轨道再 `HandOff()`（原为 `CancelGesture()`）。`ApplyTransitionVisuals` 增加 `appliedVisuals` 三元组缓存 + `HasAppliedVisual`/`WriteVisual`：值与上次真正写入的一致时**一个 CanvasGroup 属性都不写**，避免拖拽期间重复写 alpha/interactable/blocksRaycasts 而重置 uGUI 的 hover/press。另修 `settled` 判据为 `!inFlight && t <= 0f`（此前仅为 `!inFlight`，会把过渡到一半时的当前页强行拉到 alpha=1，令两页 alpha 之和变成 1.5）。新增 `[PagerDBG] HandOffToScroll axis=... owner=... scroll=<名字>` 日志（受 `logGestures` 控制）。
- Verification: 镜像到 `E:\TempUnityCheck\proj` 后跑 `Unity.exe -batchmode -nographics -runTests -testPlatform EditMode`，结果 `total=126 passed=126 failed=0 skipped=0`（`EXITCODE=0`），`error CS` 0 条。`ExpeditionPagerGestureTests` 31 条全绿，其中新增 `VerticalHandoffLeavesScrollRectUntouched`（竖直拖 60px 后断言 `phase==Idle`、`ScrollRect.verticalNormalizedPosition` 未变、`CanvasGroup.alpha` 未变、`track.anchoredPosition.x` 未变、`scroll.enabled/vertical/horizontal` 未改、`blocksRaycasts` 未关）与 `VerticalDragWithLateralJitterIsNotStolenByPager`（9px 横抖 + 8px 竖维持在 Pending）。场景 P2/P3 的 `ScrollRect` 实测为 `m_Vertical: 1 / m_Horizontal: 0 / m_MovementType: 2(Elastic) / m_Inertia: 1`，非配置问题。
- 已与源码核对（2026-12-03）: 工作区有 `Tuning.AxisLockDistance = 12f`（`PagePager.cs:106`）与 `HorizontalDrag = 8f`（`:89`）、`AxisRatio = 1.25f`（`:92`），与正文一致；但仍在 HEAD 之外（HEAD `PagePager.cs` 无 `AxisLockDistance`）。
- Blocked: 待 `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs` 与 `261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs` 提交后归档
- HEAD 状态: 仍未提交（`261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`、`261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs` 均为 `M`）

## Delta: 非方形贴图改走几何缩放（新增 SpriteAspectFitter），Sprite3D 默认 Stretch

- Task/source: 用户要求「将 sprite3D 的几何宽高比改为几何宽高比缩放，按源图为 1」，统一解决非方形贴图变形。
- Affected paths: `261128GJ/Assets/Scripts/UI/World/SpriteAspectFitter.cs`（新增 + `.meta`）, `261128GJ/Assets/Tests/EditMode/SpriteAspectFitterTests.cs`（新增 + `.meta`）, `261128GJ/Assets/Shaders/Sprite3D.shader`, `261128GJ/Assets/Materials/Sprite3D.mat`
- Symbols: `ExpeditionAnew.UI.SpriteAspectFitter`（`Fit` / `ComputeScale(float,float,Vector3)` / `SourceTexture`，序列化字段 `texture`/`textureProperty`/`fitOnAwake`/`fitOnValidate`/`normalizedHeight`/`applyToLocalScale`）, `Shader "Expedition/Sprite3D"` 的 `_AspectMode` / `_QuadAspect` / `ApplyAspect`
- Change: 新增 `SpriteAspectFitter`（`[RequireComponent(typeof(MeshRenderer))]`，程序集 `Expedition.UI`）：源图高度归一化为 `normalizedHeight`（默认 1），宽度取 `texAspect * normalizedHeight`，只写 `transform.localScale.x/y`，z 与 position/rotation 不变，不用 MaterialPropertyBlock。贴图来源优先 `texture` 字段，为空则取 `MeshRenderer.sharedMaterial.GetTexture(textureProperty)`；取不到或尺寸为 0 时静默返回（`LogWarning` 只发一次）；`applyToLocalScale == false` 直接跳过；`Awake` 与 `OnValidate` 按开关调用 `Fit()`，`Fit()` 为公开方法供运行时换图后手动调用。`Sprite3D.shader` 的 `_AspectMode` 默认值 1→0（Stretch），`_QuadAspect` 默认仍 1.0 但语义改为「Stretch 下不参与计算；值 <= 0 在 `ApplyAspect` 内按 1.0 处理」，Fit/Cover 分支完整保留，供不改几何的场景使用。`Sprite3D.mat` 置 `_AspectMode: 0`、`_QuadAspect: 1`。
- Verification: 未跑 Unity 验证（并发约束：另一 agent 正在 batchmode 验证 `IconLit3D` 附加光，会撞 `Temp/UnityLockfile`）。已用 Roslyn `csc`（`D:\U3D\u3d\6000.5.5f1\Editor\Data\DotNetSdk\...\csc.dll`，引用 `Library/ScriptAssemblies` + Unity Managed + netstandard 2.1 参考集）对 `SpriteAspectFitter.cs` 与 `SpriteAspectFitterTests.cs` 做类型检查，两者 `EXIT=0`、0 error。并发期间另一 agent 已把 Sprite3D 各 pass 的 UV 链统一为 `ResolveSpriteUV`/`IsFitPadding`，本 delta 的 `_AspectMode`/`_QuadAspect` 默认值改动已落在其上、无冲突。新增 EditMode 用例 `SpriteAspectFitterTests`：`FitScalesWidthByTextureAspect`（256×128 → (2,1,1)）、`FitScalesNarrowTexture`（128×256 → (0.5,1,1)）、`FitPreservesZScale`（z=3 保持不变）、`FitIgnoresMissingTexture`（无贴图不改 scale、不抛异常）、`ComputeScaleIsPure`（纯函数含 z 取自 baseScale 与非法宽高比原样返回）。尚未执行 Test Runner。
- 已知约束: 运行时在 `Fit()` 之后手动改 `localScale` 会被下一次 `Fit()`（`OnValidate` 或显式调用）覆盖；预制体实例上改 `localScale` 只写实例覆盖，不污染源预制体，但会把该实例该属性标记为 modified。`OnValidate` 只存在于 Editor，构建包里仅 `Awake` 生效；`OnValidate` 内先判 `gameObject.scene.IsValid()`，预制体资产 / 导入阶段（无有效场景）直接跳过，避免写 transform 时编辑器报错。场景实测 `Background` 的 Transform 为 `m_ConstrainProportionsScale: 1`（`ExpeditionPreview.unity:698`）：Inspector 手拖会被等比约束打回，脚本直写 `localScale` 不受影响，要保留非等比几何需关掉该勾选。当前源图 `pic.png` 为 1600×900（宽高比 1.778）。
- 已与源码核对（2026-12-03）: `SpriteAspectFitter.cs`/`SpriteAspectFitterTests.cs` 在工作区为**未跟踪**（`??`），HEAD 完全没有；`Sprite3D.mat` 的 `_AspectMode: 0` 落在已修改但未提交的材质上。
- Blocked: 待 `261128GJ/Assets/Scripts/UI/World/SpriteAspectFitter.cs`（及 `.meta`/测试）、`261128GJ/Assets/Shaders/Sprite3D.shader`、`261128GJ/Assets/Materials/Sprite3D.mat` 提交后归档
- HEAD 状态: 仍未提交（`261128GJ/Assets/Scripts/UI/World/SpriteAspectFitter.cs`、`261128GJ/Assets/Tests/EditMode/SpriteAspectFitterTests.cs` 为 `??`；`Sprite3D.mat` 在工作区被删除）

## Delta: Sprite3D 抽公共 UV 链，ShadowCaster/DepthOnly/DepthNormals 与主 pass 一致

- Task/source: 用户反馈「_FlipV 翻转后图片翻了、阴影轮廓没翻」，要求把 UV 链抽成公用函数供所有采样 `_MainTex` 的 pass 调用。
- Affected paths: `261128GJ/Assets/Shaders/Sprite3D.shader`, `docs/architecture/UNARCHIVED.md`
- Symbols: `Shader "Expedition/Sprite3D"` 的 `HLSLINCLUDE` 新增 `ResolveSpriteUV(float2)` (`Sprite3D.shader:182`) 与 `IsFitPadding(float2)` (`Sprite3D.shader:192`)；`ApplyAspect` (`:156`) 保持原位（本就在 HLSLINCLUDE 内，四个 pass 均可见）
- Change: `ResolveSpriteUV` 统一封装「`_MainTex_ST` tiling/offset → `_FlipV` 翻 V → `ApplyAspect` 比例校正」，`ForwardLit`/`ShadowCaster`/`DepthOnly`/`DepthNormals` 四个 pass 的 Fragment 全部改为 `float2 uv = ResolveSpriteUV(input.uv)`，Vertex 只透传原始 `input.uv`（原先三个辅助 pass 用 `TRANSFORM_TEX`，只做了 tiling/offset，缺翻 V 与比例校正）。三个辅助 pass 的 alpha clip 由 `clip(tex.a - _ShadowCutoff/- _Cutoff)` 改为与主 pass 逐字一致的 `tex.a * _BaseColor.a * mask - _Cutoff`（`_MaskTex` 也参与且共用 `_Cutoff`），Fit 留边越界统一走 `IsFitPadding()` discard。`_ShadowCutoff` 因此不再被任何 pass 读取，属性改名标注 `[Deprecated]` 但保留在 Properties + `UnityPerMaterial` 中以免破坏既有材质与 CBUFFER 布局。
- Verification: 未跑 Unity 验证 —— 验证时 `261128GJ/Temp/UnityLockfile` 被占用且有 4 个 `Unity` 进程在跑（另一 agent 的 batchmode）。当前为静态自检：4 个 pass 各自都有 `o.uv = input.uv` 与 `ResolveSpriteUV(input.uv)` 调用；`clip` 四段文本一致；`_FlipV` 在 `UnityPerMaterial` CBUFFER 内（`:118`）；shader 花括号 41/41 平衡、`HLSLPROGRAM` 4 / `ENDHLSL` 5（含 HLSLINCLUDE）；文件 UTF-8 无 BOM、纯 LF。另把 shader 的 UV 数学原样搬到 CPU 跑了一遍（`_FlipV=1`、贴图洞在 `v_tex=0.75`）：主 pass 洞落在 quad `v=0.25`，改前 ShadowCaster 缺口落在 `v=0.75`（不一致），改后落到 `v=0.25`（一致）；改后 `_FlipV` 0/1 两档阴影缺口分别为 `v=0.75`/`v=0.25`，确认阴影随翻转变化。这是数学推演，不等于渲染实测。
- 已知约束: 阴影轮廓现在跟随 `_Cutoff` 而非 `_ShadowCutoff`，美术若曾单独调低 `_ShadowCutoff` 来加粗阴影，改动后该旋钮失效（这是有意的：轮廓必须唯一）。
- 已与源码核对（2026-12-03）: 工作区 `Sprite3D.shader` 四 pass 均调 `ResolveSpriteUV` 且 `IsFitPadding` 后 discard；`ResolveSpriteUV` 在 `:183`、`IsFitPadding` 在 `:193`、`ApplyAspect` 在 `:157`（与正文行号有 1–6 行偏移的漂移，行号以源码为准，非语义冲突）。HEAD 无这些函数。
- Blocked: 待 `261128GJ/Assets/Shaders/Sprite3D.shader` 提交后归档
- HEAD 状态: 技术内容已落 HEAD（`261128GJ/Assets/Shaders/Sprite3D.shader` 在 `837982a` 含该 UV 链，行号以源码为准）；事实已并入 `ui/world-frame-animation.md`，留待人工确认删除

## Delta: 弹层打开时 PagePager 完全屏蔽手势（SheetBase.OpenChanged + 计数式屏蔽）

- Task/source: 用户原话「layout 出来时屏蔽手势」——要求弹层（ItemDetailSheet / CompareSheet / SettlementSheet）打开期间 pager 不响应任何手势，关闭后恢复。
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/SheetBase.cs`, `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`, `261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs`
- Symbols: `SheetBase.OpenChanged`（新增 `public event Action<bool>`）、`SheetBase.openNotified`、`SheetBase.NotifyClosed()`、`SheetBase.Show`(`SheetBase.cs:60`)、`SheetBase.Hide`(`:91`)、`SheetBase.FinishHide`(`:115`)、`SheetBase.OnDestroy`(`:51`)；`PagePager.SetGestureBlocked(bool,string)`、`PagePager.IsGestureBlocked`、`PagePager.blockCount`、`PagePager.BindBlockingSheets`、`PagePager.UnbindBlockingSheets`、`PagePager.OnBlockingSheetOpenChanged`、`PagePager.Update`(`PagePager.cs:452`)、`PagePager.StepPointer`(`:558`)、`PagePager.OnBeginDrag`(`:1546`)
- Change: 采用方案 A。`SheetBase` 新增 `OpenChanged` 事件，`Show()` 成功置 `IsOpen=true` 后发 `true`（`openNotified` 保证重复 Show 不重发），`Hide()` 的无动画兜底分支、`FinishHide` 协程收尾、`HideImmediate()` 与 `OnDestroy()` 四处统一经 `NotifyClosed()` 发 `false`，只在 `openNotified` 为真时发一次，因此订阅方计数严格配平。`PagePager` 新增序列化字段 `SheetBase[] blockingSheets`，`OnEnable` 调 `BindBlockingSheets()` 订阅每个 sheet 的 `OpenChanged`（订阅时若已 `IsOpen` 则补一次屏蔽），`OnDisable` 调 `UnbindBlockingSheets()` 退订并把 `blockCount` 清零。`SetGestureBlocked` 用 `int blockCount` 计数（true 自增、false 自减并 `Mathf.Max(0, …)`），`IsGestureBlocked => blockCount > 0`；传入 true 时若 `phase != Idle` 立即 `CancelGesture()`（复用既有回弹路径，轨道精确回 `Boundary(CurrentPage)`），并把 `pointerWasPressed` 钉成 `true`、`pointerPressPendingSample` 置 false。`Update` 在 `AdvanceSnap` 之后、`PollPointer` 之前提前 return，屏蔽期间完全不读指针；`StepPointer` 开头同样有屏蔽守卫，保证测试注入的 `StepGesture` 与真实轮询走同一分支。`OnBeginDrag` 增加 `IsGestureBlocked` 早退。未触碰 `CanvasGroup`、`ScrollRect`、场景、预制体、`ItemDetailSheet.cs`。
- Verification: 未跑 Unity 验证（`E:\TempUnityCheck\proj` 正被另一 agent 占用做阴影验证，禁跑 Unity）。静态检查用项目自身 csproj 离线编译：`D:\U3D\u3d\6000.5.5f1\Editor\Data\DotNetSdk\dotnet.exe build Expedition.UI.csproj` → `0 个警告，0 个错误`；`build Expedition.Navigation.EditModeTests.csproj` → `0 个警告，0 个错误`（产物落 `261128GJ/Temp/bin/Debug/`）。新增 4 条 EditMode 用例：`BlockedPagerIgnoresPointerPress`、`BlockingMidDragCancelsAndSnapsBack`、`UnblockDoesNotSpawnPhantomGesture`、`NestedBlocksRequireMatchingUnblocks`；既有 31 条用例未改动；改动文件统一 CRLF、UTF-8 无 BOM。
- 已知约束: 屏蔽是**计数式**，任何 `SetGestureBlocked(true)` 都必须有配平的 `(false)`，否则 pager 永久锁死；`OnDisable` 会强制把 `blockCount` 归零作为兜底。`SheetBase.OnDestroy` 也会补发一次 `false`，避免弹层被直接销毁时计数卡住。三个弹层（`ItemDetailSheet`/`CompareSheet`/`SettlementSheet`）均直接继承 `SheetBase`，方案 A 一处覆盖全部；但场景里 `PagePager.blockingSheets` 数组需要在 Inspector 里挂上（本任务按约束不改场景，交付后需人工接线或由 Bootstrapper 补齐）。
- 已与源码核对（2026-12-03）: `SheetBase.OpenChanged`（`SheetBase.cs:32`）、`openNotified`（`:23`）；`PagePager.blockingSheets` 字段（`PagePager.cs:231`）、`blockCount`（`:341`）、`IsGestureBlocked`（`:344`）、`SetGestureBlocked`（`:500`）均只在工作区，HEAD 无 `OpenChanged`/`blockingSheets`。正文里 `PagePager.Update:452`/`StepPointer:558`/`OnBeginDrag:1546` 等行号已随工作区后续改动漂移，以源码为准。
- Blocked: 待 `261128GJ/Assets/Scripts/UI/Sheets/SheetBase.cs`、`261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`、`261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs` 提交后归档（且 `PagePager.blockingSheets` 场景接线完成）
- HEAD 状态: 仍未提交（`261128GJ/Assets/Scripts/UI/Sheets/SheetBase.cs`、`261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`、`261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs` 均为 `M`；场景接线未提交）

## Delta: Sprite3D 的 ShadowCaster 恢复 Cull Off（点光 / 聚光重新可投影）

- Task/source: 用户报「点光 / 聚光不投射阴影，只有方向光能投」；任务书初判为 ShadowCaster 缺 `#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW`，实测该 pragma 与 `_LightPosition` 分支都在，真实缺陷是渲染状态。
- Affected paths: `261128GJ/Assets/Shaders/Sprite3D.shader`
- Symbols: `Shader "Expedition/Sprite3D"` 的 `ShadowCaster` pass（`Sprite3D.shader:386`）渲染状态 `Cull`
- Change: `ShadowCaster` 的 `Cull [_Cull]` 改回写死 `Cull Off`（`:393`）。材质 `Sprite3D.mat` 的 `_Cull: 2`（Cull Back）在 shadow map 渲染时会让单面 Plane 在光源位于面片背面时被整体剔除，表现为只有方向光有影、点光 / 聚光无影；`IconLit3D` 的 ShadowCaster 一直是 `Cull Off`，这是它两种光都能投的原因。主 pass 仍用 `Cull [_Cull]`，不受影响。
- Verification: 未跑 Unity（另一 agent 正在 `E:\TempUnityCheck\proj` 跑 batchmode，避免抢锁）。静态自检：`#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW` 在 `ShadowCaster` 内 `:403`；`#if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)` 分支 `:435` 用 `normalize(_LightPosition - positionWS)`；`ApplyShadowBias(positionWS, normalWS, lightWS)` `:440` 用的是切换后的 `lightWS` 而非硬编码 `_LightDirection`。`dxc -T vs_6_0` 抽取同一段顶点数学分别按「无关键字 / 有关键字」编译，两次 `EXITCODE=0`。花括号 41/41 平衡，`HLSLPROGRAM` 4 / `ENDHLSL` 5（含 `HLSLINCLUDE`），`#if` 族 8 / `#endif` 8。文件 UTF-8 无 BOM、LF。
- URP 资产实测（只读，未改）: `PC_RPAsset.asset:47` `m_AdditionalLightsRenderingMode: 1`（逐像素）、`:48` `m_AdditionalLightsPerObjectLimit: 4`、`:49` `m_AdditionalLightShadowsSupported: 1`（开）、`:50` `m_AdditionalLightsShadowmapResolution: 2048`；`PC_Renderer.asset:56` `m_RenderingMode: 2`（Forward+）。附加光阴影本身是开的，不是配置问题。
- 已知: 该文件在 HEAD 即为 `Cull Off`，是工作区未提交改动把它改成了 `Cull [_Cull]`（同一改动还把 `Sprite3D.mat` 的 `_Cull` 由 0 改成 2），才引入回归。主 pass 仍为 `Cull [_Cull]`（`Sprite3D.shader:205`），正面朝向逻辑不受影响。
- 未改动: `IconLit3D.shader` 无需修补（pragma `:262`、`_LightPosition` 分支 `:295`、`ApplyShadowBias` 用切换后方向 `:298`、`Cull Off` `:253` 均已在位）；其工作区存在其他 agent 的并发改动（`_CLUSTER_LIGHT_LOOP`、`UniversalMaterialType`），本次未触碰。材质 / 场景 / 预制体 / `.cs` / URP 资产 / `Assets/Textures/**` 的 `.meta` 全部未改。
- 已知: 场景 `ExpeditionPreview.unity` 里只有两盏灯 —— `WorldLight`（`m_Type: 1` Directional，`m_Shadows.m_Type: 2` Soft）和 `inspector/Spot Light`（`m_Type: 0` Spot，`m_Shadows.m_Type: 0` **无阴影**，父节点 `inspector` 位于 `(2778, 3626, 8)`，属 Icon 预览空间）。场景原本就没有能投阴影的点光 / 聚光，复现需另加灯并显式打开该灯的 `Light.shadows`。
- 已与源码核对（2026-12-03）: 工作区 `Sprite3D.shader` 的 `ShadowCaster` 为 `Cull Off`（`:393`），主 pass `Cull [_Cull]`（`:205`），`Sprite3D.mat` `_Cull: 2`（`:54`），与正文一致；HEAD 的 `Sprite3D.shader` 无 `_Cull` 材质旋钮的该回归版本对比基准（HEAD 本就是 `Cull Off`），正文「HEAD 即 `Cull Off`」成立。
- Blocked: 待 `261128GJ/Assets/Shaders/Sprite3D.shader`、`261128GJ/Assets/Materials/Sprite3D.mat` 提交后归档
- HEAD 状态: shader 侧已落 HEAD（`Sprite3D.shader:420` 为 `Cull Off`）；材质侧仍未提交（`261128GJ/Assets/Materials/Sprite3D.mat` 在工作区被删除）

## 待并入叶子文档的旁支事实（2026-12-03 本轮核对所得）
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef:3` 的 `references` 在 `837982a` 中新增 `Expedition.Editor`；`tests/editmode.md` 的引用列表与「已知约束」尚未同步。
- `261128GJ/Assets/Scripts/UI/World/SpriteFrameAnimator.cs:289` 的 `OnValidate()` 先调 `RepairSettings()`（`:316`），写入路径随后判 `gameObject.scene.IsValid()`；与帧动画评审结论一致，改动时不要只挪一半。
- `IconLit3D.shader`（guid `fbcda26f…`）在 HEAD 的材质、场景与 `Prefabs/UI/*.prefab` 中零引用，所有材质 `m_Shader` 指向 `Expedition/Sprite3D`（`f56a6d9b…`）。
