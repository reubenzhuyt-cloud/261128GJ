# Water Reflection

> last-verified: 工作区(未提交) @ 2026-12-04

## 职责范围
拥有湖泊像素风水面倒影的完整管线：把水面以上精灵以顶点镜像方式画进预建反射 RT，再由水面材质采样该 RT 做像素量化与水波扰动。不负责游戏规则、UI、存档；不负责其它水体或折射效果，也不做镜像相机。

## 关键路径
- `261128GJ/Assets/Scripts/Rendering/Expedition.Rendering.asmdef`
- `261128GJ/Assets/Scripts/Rendering/WaterReflectionFeature.cs`
- `261128GJ/Assets/Scripts/Rendering/WaterMirrorSource.cs`
- `261128GJ/Assets/Shaders/Water2D.shader`
- `261128GJ/Assets/Shaders/Sprite3D.shader`
- `261128GJ/Assets/Shaders/Sprite3DOutline.shader`
- `261128GJ/Assets/Textures/WaterReflection.renderTexture`
- `261128GJ/Assets/Materials/WaterLake.mat`
- `261128GJ/Assets/Settings/PC_Renderer.asset`
- `261128GJ/ProjectSettings/TagManager.asset`
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity`

## 核心符号
- `Expedition.Rendering` (`Expedition.Rendering.asmdef:2`) — 运行时程序集，只引用 URP Universal/Core Runtime，`autoReferenced: false`；不引用 Core/Data/Gameplay/UI/Bootstrap。
- `WaterReflectionFeature` (`WaterReflectionFeature.cs:20`) — `ScriptableRendererFeature`，`Create` 强制 `renderPassEvent = BeforeRenderingTransparents`（`:63`），`AddRenderPasses` 过滤相机与 RT（`:73`），`Dispose` 仅在 `disposing` 时释放 RTHandle 包装并调 `base.Dispose`（`:154`–`:161`）。
- `targetCamera` (`WaterReflectionFeature.cs:51`) — 场景注入的目标 Game 相机；`AddRenderPasses` 用 `renderingData.cameraData.camera != targetCamera` 跳过其它相机（`:106`），缺引用只报一次 LogError（`:91`、`:93`），**不回退 `Camera.main`**。
- `WaterReflectionFeature.WaterReflectionPass.RecordRenderGraph` (`WaterReflectionFeature.cs:192`) — `LightMode="ExpeditionMirror"`（`ShaderTagId` 在 `:172`）；`RTHandles.Alloc(rt, false)`（`:206`）→ `ImportTexture`（`:219`）→ transient 深度附件（`:224`–`:234`，显式 `colorFormat = GraphicsFormat.None` 于 `:229`）→ `SetRenderAttachment`/`SetRenderAttachmentDepth`/`SetGlobalTextureAfterPass("_ReflectionTex")`（`:241`–`:244`）→ `UseAllGlobalTextures(true)`（`:259`）→ `AllowPassCulling(false)`（`:274`）+ `ClearRenderTarget(true,true,Color.clear)`（`:279`）。
- `WaterMirrorSource` (`WaterMirrorSource.cs:14`) — `[ExecuteAlways]`（`:12`），`OnEnable`/`OnValidate` 调 `ApplyNow()`（`:30`、`:36`），`LateUpdate`（`:41`）与 `ApplyNow`（`:64`）把 `waterPlane.position.y` 写全局 `_WaterPlaneY`（`:60`、`:72`）；缺引用共用 `m_LoggedMissingPlane` 只报一次并跳过（`:46`–`:57`、`:66`–`:69`）。
- `VertMirror` (`Sprite3D.shader:299`、`Sprite3DOutline.shader:409`) — 先 `BuildVaryings` 按主视图算全部输出，最后只覆盖 `o.positionCS = TransformWorldToHClip(mirrored)`（`Sprite3D.shader:310`），`mirrored.y = 2 * _WaterPlaneY - y`（`:309`）；法线/阴影坐标/UV 链不重算。
- `clipAbove` (`Sprite3D.shader:263`、`Sprite3DOutline.shader:373`) — 主 pass `Vert` 写 `1e4` 恒过（`:295`/`:405`）；镜像 pass 写 `positionWS.y - _WaterPlaneY`（`:311`/`:421`）；`FragCore` 片元开头 `clip`（`:319`/`:430`）。
- `WaterMirror` pass (`Sprite3D.shader:479`、`Sprite3DOutline.shader:612`) — `LightMode="ExpeditionMirror"`（`:482`/`:615`），硬编码 `Cull Off`（`:486`/`:619`），`FragMirror` 复用 `FragCore`（`:434`/`:567`）；关键字集合与主 ForwardLit 一致以保住 MPB 变体（`:498`–`:511`/`:631`–`:644`）。
- `Water2D.shader` 的 `Vert` / `Frag` (`Water2D.shader:95`、`:122`) — 抓屏 UV 按 `UNITY_UV_STARTS_AT_TOP` 校正（`:112`–`:118`），按列正弦扰动（`:138`–`:142`）、`floor(suv*pixelRes)/pixelRes` 量化（`:146`），按本地 uv 纵向插值浅/深水色（`:152`–`:154`），水面线以上 `clip`（`:130`）。

## 依赖关系
- 上游: `repo/asmdefs.md`（程序集边界）、`ui/world.md`（水面以上的世界精灵与层划分）、`bootstrap/composition-root.md`（场景组合）。
- 下游: 无其它模块依赖本管线；水面表现由 `WaterLake.mat` 与场景接线驱动。
- 程序集层: `Expedition.Rendering` 只引用 URP Universal/Core Runtime，不引用 Data/Gameplay/UI/Bootstrap；UI 的 sprite shader 由渲染特性通过 `LightMode` 标签间接调用，不是 C# 引用边。

## 数据与配置
- `261128GJ/Assets/Textures/WaterReflection.renderTexture` — 预建 RT，384×832、ARGB32、`m_DepthStencilFormat: 0`（None，`:19`）、Point、无 mip、无随机写（`:28`）；**不得运行时 new**。
- `261128GJ/Assets/Materials/WaterLake.mat` — shader `Expedition/Water2D`，水位相关数值全在材质属性（`_ShallowColor`/`_DeepColor`/`_ReflectionStrength`/`_ReflectionTint`/`_PixelRes`/`_WaveSpeed`/`_WaveFreq`/`_WaveAmp`/`_RefractionJitter`，`:27`–`:37`）。改水面参数只改此材质，不要在 C# 硬编码。
- `261128GJ/Assets/Settings/PC_Renderer.asset` — `rendererFeatures` 第 2 项，`reflectLayers.m_Bits: 64`（仅 layer 6）、`reflectionTexture` 指向上述 RT、`renderPassEvent: 450`（`:13`–`:21`）。
- `261128GJ/ProjectSettings/TagManager.asset:14` — layer 6 = `WaterReflectable`。
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `/Game/P1/WaterLake` 世界 y=-17.35、layer 4 `Water`、挂 `WaterMirrorSource`（`waterPlane` 自指、`autoUpdate: 1`，`:341`–`:375`），材质引用 guid `693ec264585def64e8d3b0aa473fbc02`（`:401`）；Player 与三个 Enemy 移到 layer 6。

## 已知约束 / 坑
- `_WaterPlaneY` 与 `_ReflectionTex` 都刻意声明在 `UnityPerMaterial` CBUFFER 之外且不进 `Properties`（`Sprite3D.shader:117`–`:121`、`Water2D.shader:52`–`:62`）：放进材质布局会被 SRP Batcher 用材质常量覆盖，`Shader.SetGlobalFloat` / `SetGlobalTextureAfterPass` 即失效；水面采样到静态旧 RT。
- 镜像只覆盖 `positionCS`，偏要把 `Cull Off` 硬编码在镜像 pass：镜像把 y 取反导致绕序反转，读材质级 `_Cull`（`Sprite3D.shader:445` / `Sprite3DOutline.shader:578`，默认 2=Back）会让单面 quad 被整片剔除；`_Cull` 是 MPB 改不了的材质属性。
- Reflection RT 带深度缓冲会被 Render Graph 当作深度贴图、`SetRenderAttachment` 抛异常，故必须 `Depth=None`；镜像体独立深度由 pass 自建 transient 附件，不用主相机深度（否则倒影被原位置地面深度遮挡而消失）。
- pass 固定在 `BeforeRenderingTransparents`，`Create()` 会把 Inspector 误改的值拉回；水面材质在透明队列采样 RT，时序早于此值就采到上一帧。
- 多 Game 相机同帧会共写同一张 RT：`targetCamera` 必须指向 `/Game/GameCamera`，缺引用则整条 pass 跳过（只报一次错）；场景里渲染到 targetTexture 的 IconCamera 也被 `targetTexture != null` 过滤。
- `WaterMirrorSource` 靠 `[ExecuteAlways]` 在编辑态生效：`OnEnable`/`OnValidate` 调 `ApplyNow()`，拖动湖面或改引用后 `_WaterPlaneY` 立刻更新；`LateUpdate` 保留供播放态每帧刷新，关掉 `autoUpdate` 则停止刷新（编辑态仍可 `ApplyNow`）；代码没有默认值兜底，水面节点引用为 null 就 LogError 并跳过。
- `UseAllGlobalTextures(true)` 必须保留：`FragCore` 走 `UniversalFragmentPBR` 全链路，用到的全局贴图随关键字/烘焙变化（阴影、cookie、反射探针、环境立方体、SSAO、lightmap 等），录制期无法确定实际绑定集；逐条声明漏一个就会黑阴影，故保守整 pass 声明。
- transient 深度附件的 `TextureDesc` 显式 `colorFormat = GraphicsFormat.None`，只作深度用；`Dispose` 补 `base.Dispose(disposing)`，且仅在 `disposing` 时释放 RTHandle 包装（RT 资产本身不归本模块所有）。
- 湖面位置/尺寸是场景手摆的（当前 local `(0.4,-0.15,0.6)`、scale `(0.8,1,0.75)` 由相机视口反推），改相机或分辨率后需复调，且 `_PixelRes` 应与游戏视口同宽高比（384×832 竖屏）。
- MPB 帧动画靠同 shader 同属性保住：镜像 pass 的关键字集合必须与 ForwardLit 完全一致，否则 MPB 写的 `_MainTex`/`_MainTex_ST`/`_FlipU`/`_FlipV` 走错变体，倒影取到首帧或静态图。
- `FragCore` 两个入口都先 `clip(clipAbove)`，主视图靠 `1e4` 恒过；不要把 `1e4` 挪到镜像 pass，否则主视图整片消失。
- 资产 guid 与层索引被场景/Renderer 引用：不要重命名 `WaterLake.mat`、`WaterReflection.renderTexture` 或改 layer 6 的名字。

## Links
- Parent: INDEX.md
