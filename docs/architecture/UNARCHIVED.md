# UNARCHIVED

> 本文件只暂存「待归档」的架构变更 delta。archivist 归档后必须删除对应条目。
> 不要在这里堆积历史记录——历史应已并入 `INDEX.md` / 模块文档。
>
> 追加 delta 的格式见 `AGENTS.md` 的 `## 架构文档维护格式约定`。

## Delta: 世界精灵恢复渲染 + 图标批量转为 Sprite + P2/P3 取消整页背景
- Task/source: 交接稿 Part A–D（世界层不可见 / 图标导入类型错误 / 页面整页背景挡住世界）
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`, `261128GJ/Assets/Textures/Icon/**/*.png.meta`
- Change: `ExpeditionPreview` 场景内 `/Background Camera` 改为 cullingMask=Everything、clearFlags=SolidColor、背景 `#F4EFE3`、position `(0,0,-10)`、tag=MainCamera；`/Game` 归零，`/Game/Battle` localPosition `(0,0,0)`、localScale `0.78125`（=2 世界单位，因图标 PPU 100 且图幅 256px），SpriteRenderer 改用项目内 `Assets/Textures/Icon/4.1_消耗品/生命泉.png`（guid `3be70a7cb5846eb4aaede49207185739`），不再依赖包内置 Editor-only `Square`。`Assets/Textures/Icon` 下 66 张 PNG 的 importer 就地改为 Sprite/Single/PPU100/alphaIsTransparency/Bilinear/Clamp/无 mipmap，GUID 全部保留。P2、P3 页根 `Image` 置 `enabled=false`（组件保留），内容区 `EquipCard`/`AttributeCard`/`FacilityCard`/`Row0..Row4` 的 alpha 设 0.82 以保留可读性。
- Verification: 编辑器读回 camera cullingMask=-1 / clearFlags=SolidColor / bg RGBA(0.957,0.937,0.89,1) / pos (0,0,-10) / tag MainCamera（`Camera.main` 非空）；Battle 世界 bounds 2.00×2.00，屏幕 554×554px = 43.3%×20.0%（1280×2772）。Play Mode 截图 `docs/evidence/ui/{p1-world-sprite,p2-nobg,p3-nobg}.png`（1280×2772）确认精灵可见、P2/P3 无整页底色且文字可读；Console 0 error 0 warning。图标 66/66 转为 Sprite（7 个分类目录各抽样 `textureType=8 spriteMode=1`，`LoadAssetAtPath<Sprite>` 非空）。
- 保留原因: 该 delta 完全落在 `261128GJ/Assets/Scenes/ExpeditionPreview.unity`，而该文件工作区有未提交改动；场景侧的相机/节点接线无法与已提交快照区分，按约定不归档。仅代码侧事实（`Icon/` 66 张 Sprite、P2/P3 页根背景）已并入 `ui/visuals.md` 与 `ui/world.md`。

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

## Delta: P1 战斗区分支彻底移除（残留预制体）
- Task/source: 战斗区分支已删除后的人工审计——`Assets/Prefabs/UI/` 与 `Assets/Materials/` 中仍有引用已删脚本的残留
- Affected paths: `261128GJ/Assets/Prefabs/UI/FloatingText.prefab`, `261128GJ/Assets/Materials/IconLit3D.mat`（疑似）
- Change: 2026-12-02 只读核对发现 `261128GJ/Assets/Prefabs/UI/FloatingText.prefab` 仍在磁盘与 git 中，但其根组件 `FloatingTextView` 已随战斗区分支删除，属**悬浮脚本预制体**；`HeroUnit.prefab`、`MobUnit.prefab` 已不存在。尚未删除、尚未核实 `IconLit3D.mat` 是否引用被删脚本。
- Verification: 未验证（未在编辑器打开预制体；`git ls-files 261128GJ/Assets/Prefabs/UI` 仍列出 `FloatingText.prefab`）。
- 保留原因: 涉及 `Assets/` 下资源删除与 3D 图标管线未提交改动，需人工决定，archivist 不自行改动源码/资源。

## Delta: IconInspector 松手归正改为 0.5s 弹性缓动
- Task/source: 交接稿「RT 检视视图松手回正从硬切改为弹性回正（0.5s 内到位）」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`
- Change: `OnEndDrag` 不再调 `RestoreRestPose` 硬切，改为 `BeginReturn()`：快照 `returnFromYaw/returnFromPitch` + 清零 `returnElapsed` + 置 `returning=true`，本帧不写任何角度。`Tick(float)` 分两路：`returning` 时走新增 `TickReturn`，按 `EaseOutBack`（纯静态函数，过冲系数 `ReturnOvershoot=0.85`，峰值 1.02658 @ t≈0.694，即 2.66% 过冲）插值，取 `Mathf.LerpUnclamped` 以保留过冲负角、**绕开 `SoftClamp`**；累加时间 >= `returnDuration-1e-6` 时精确赋 0 并精确写 `(RestPitch,0,RestRoll)`。新增序列化 `returnDuration`（默认 0.5f，`OnValidate` clamp 到 `[MinReturnDuration=0.01f, MaxReturnDuration=0.5f]`），新增只读 `IsReturning`/`ReturnDuration`。`OnBeginDrag`/`OnDrag`/`DragBy` 调 `CancelReturn()` 立刻打断缓动。
- Verification: 镜像工程 `Unity.exe -batchmode -runTests -testPlatform EditMode` 实跑 `IconInspectorTests` 16/16 passed、全量 EditMode 98/98 passed。
- 保留原因: 同一工作流里存在未提交的 `IconInspector.cs` / `IconInspectorTests.cs`（3D 图标管线），代码与测试原文与已提交版本无法逐行区分；正文已并入 `ui/sheets.md`，整条在未提交改动落地后再删。

## Delta: 3D 图标光照管线（IconLit3D）场景接线
- Task/source: 交接稿「物品图标用 3D 光照渲染，而不是平面 Sprite」
- Affected paths: `261128GJ/Assets/Materials/IconLit3D.mat`, `261128GJ/Assets/Shaders/IconLit3D.shader`, `261128GJ/Assets/Meshes/IconQuad.asset`, `261128GJ/Assets/Textures/Utility/MaskWhite.png`, `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Change: 新增 lit 3D 图标着色器、四边形网格与遮罩贴图（提交 `8de0b93`）；场景侧接线与 `IconInspector` 旋转主体/测试仍在并行编辑（工作区未提交）。
- Verification: 截图 `docs/evidence/ui/icon3d-*.png`（front / lit-yaw0 / lit-yaw35 / lit-yawm35 / shadow-proof）；无测试结论。
- 保留原因: 全部依赖工作区未提交的 3D 图标管线文件与场景改动，属在途工作，不能作为已归档事实。

## Delta: 3D 检视换图走 MaterialPropertyBlock + 展示底板稀有度着色 + 新增 Expedition/SpriteLit2D
- Task/source: 人类需求「修复 3D 检视贴图不切换 / 展示底板按稀有度着色 / 新增同款受光 2D Sprite shader」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `261128GJ/Assets/Scripts/UI/Sheets/ItemDetailSheet.cs`, `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`, `261128GJ/Assets/Shaders/SpriteLit2D.shader`（新增）, `261128GJ/Assets/Materials/SpriteLit2D.mat`（新增）
- Change: `IconInspector.iconRenderer`（`IconInspector.cs:91`）类型从 `SpriteRenderer` 放宽为基类 `Renderer`；解析顺序改为 `IconInspector.ResolveRenderer`（`IconInspector.cs:220`）`GetComponentInChildren<SpriteRenderer>` → 未命中再 `GetComponentInChildren<MeshRenderer>`。`IconInspector.SetIcon`（`IconInspector.cs:249`）对 `SpriteRenderer` 保留老的 `.sprite` 路径，对 `MeshRenderer` 改用 `MaterialPropertyBlock` 写 `_MainTex`（**禁止 `renderer.material`**）；`sprite == null` 时写入缓存的 1×1 全透明 `Texture2D`（`IconInspector.TransparentTexture`，`IconInspector.cs:285`）而非 `null`。`ItemDetailSheet` 新增序列化字段 `showPlaneRenderer` / `showPlaneRarityStrength` / `showPlaneNeutralColor`，`ItemDetailSheet.Apply` 用纯函数 `ItemDetailSheet.ShowPlaneColorFor(int, Color, float)`（`UiTheme.RarityBadge` 结果按 strength 与 neutral 做 `Color.Lerp`，rarity clamp 到 [1,5]）经 `MaterialPropertyBlock` 写 `_BaseColor`；`Apply(null)` 与 `Hide()` 复原 neutral。新增 `Assets/Shaders/SpriteLit2D.shader`（`Expedition/SpriteLit2D`）：`Universal2D` + `UniversalForward` 两个主 pass 共用同一份 HLSL 光照数学（`_DiffuseWrap` / `_LightBoost` / `_AmbientBoost` / `_SpecStrength` / `_Gloss` / `_EdgeDarken` / `_ShadowStrength` 的属性名与默认值逐项对齐 `IconLit3D`），伪法线用 UV 穹顶 + 3 次贴图亮度梯度（`_MainTex_TexelSize`）按 `_ReliefStrength` 插值；遮罩不做 clip，改为乘进亮度并再乘一次 alpha。`Open(ItemEntry)` 签名未变。
- Verification: 镜像到 `E:\TempUnityCheck\proj` 后 `Unity.exe -batchmode -runTests -testPlatform EditMode` 输出 `EXITCODE=0`，`total=101 passed=101 failed=0`（`IconInspectorTests` 19/19，含新增 `MeshRendererReceivesIconTextureViaPropertyBlock` / `NullIconClearsToTransparentTexture` / `ShowPlaneColorForMapsRarity`）；日志 `Shader error` 0 处、`error CS` 0 处。`-executeMethod` 探针 `ShaderUtil.ShaderHasError` → `Expedition/IconLit3D hasError=False supported=True`、`Expedition/SpriteLit2D hasError=False supported=True`。实际渲染探针：Forward 与临时 Renderer2D 两种 pipeline 下用 `SpriteLit2D.mat` 渲染 64×64 RenderTexture，中心像素 (0.471,0.416,0.216) 为非背景亮色、角落为背景色，两个 pass 均真实出图。
- 待场景接线（本次未改场景/预制体）: `/inspector/ShowPlane` 的 `MeshRenderer` 需绑到 `ItemDetailSheet.showPlaneRenderer`；`/inspector/IconPivot/Icon3D` 保持留空，由代码自动解析。
- 保留原因: 场景（`ExpeditionPreview.unity`）与预制体有并行 agent 的未提交改动，本次按要求一律未触碰，接线由场景侧完成。

## Delta: 世界层改用 GameManager（enum 状态机 + entry 表），WorldScenePresenter 废弃
- Task/source: 交接要求「新建 GameManager 用纯 enum 状态机 + entry 表管理世界层渲染内容激活切换，替代 WorldScenePresenter」
- Affected paths: `261128GJ/Assets/Scripts/UI/World/GameManager.cs`（新增，+ `.meta`）, `261128GJ/Assets/Scripts/UI/World/WorldScenePresenter.cs`（`WorldScenePresenter` 类加 `[System.Obsolete]`）, `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs`（字段 `world` 类型）, `261128GJ/Assets/Tests/EditMode/GameManagerTests.cs`（新增，+ `.meta`）
- Change: 新增 `ExpeditionAnew.UI.GameManager`（`Expedition.UI` asmdef 内）：`enum WorldState{P1,P2,P3}`、`[Serializable] class WorldEntry{state,root:GameObject,backgroundCamera,cameraBackground,fadeSeconds}`、`entries[]`/`initialState`/`pager`/`subscribeToPager`。`ApplyPage(int)` 经 `WorldSceneStateMap.FromPage` 的钳制规则再加显式翻译（越界→P1，不抛）；`ApplyState(WorldState,bool)` 幂等（`applied && state==current` 直接返回，不重写相机）；空 `root` 条目静默跳过；`OnEnable` 订阅 `PagePager.PageChanged` 并用 `CurrentPage` 对齐一次，`OnDisable`/`OnDestroy` 退订（带 `subscribed` 幂等位）。**不做淡入**：世界根只有 Transform + `SpriteRenderer`，`IUiTween` 入口只接受 `CanvasGroup`/`RectTransform`，且 AGENTS.md §5 禁止绕过门面调 XTween，故硬切 `SetActive`，`fadeSeconds` 仅保留为迁移字段。`WorldScenePresenter` 加 `[System.Obsolete]`（文件未删）；`GameBootstrapper.world` 字段类型改为 `GameManager`（字段名与 `OnPageChanged` 转发不变）。`WorldSceneState`/`WorldSceneStateMap` 未改。
- Verification: 镜像 `E:\TempUnityCheck\proj` 跑 `Unity.exe -batchmode -runTests -testPlatform EditMode`：全量 `total=107 passed=107 failed=0`、`EXITCODE=0`；单跑 `-testFilter GameManagerTests` 为 `total=6 passed=6 failed=0`。日志 `error CS` / `warning CS` / `Shader error` 均为 0 处。
- 待场景接线（未改场景）: 场景根需新建 `GameManager` 宿主（建议挂 `/Game`，其下已有 P1/P2/P3 子节点）并接 `entries`（P1→`/Game/P1`、P2→`/Game/P2`、P3→`/Game/P3`）、`pager`→`Game UI/Pages` 上的 `PagePager`；`GameBootstrapper.world` 指向该 `GameManager`；`/Game/P3` 占位子树尚不存在（代码已允许空 root）。
