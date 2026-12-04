# Water Reflection

> last-verified: 36ae86e @ 2026-12-04

## 职责范围
拥有湖泊像素风水面倒影的完整管线：把水面以上精灵以顶点镜像方式画进预建反射 RT，再由水面材质采样该 RT 做像素量化与水波扰动。不负责游戏规则、UI、存档，也不做镜像相机；相机门控由场景侧 `WaterMirrorSource` 提供，渲染特性只读静态量。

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
- `WaterReflectionFeature` (`WaterReflectionFeature.cs:20`) — `ScriptableRendererFeature`；`Create` (`:52`) 强制 `renderPassEvent = BeforeRenderingTransparents` (`:55`)，`AddRenderPasses` (`:65`) 依次过滤 `cameraType != Game` (`:69`)、`targetTexture != null` (`:74`)、`isSceneViewCamera` (`:78`)，再读静态相机门控；`Dispose` (`:139`) 仅在 `disposing` 时释放 RTHandle 并调 `base.Dispose` (`:145`)。
- 相机门控 (`WaterReflectionFeature.cs:85`) — `Camera gate = WaterMirrorSource.ActiveCamera`；`gate == null` 静默 return（场景没有水面不算错误），`cameraData.camera != gate` 再 return (`:91`)；不再有资产侧相机字段，也不回退 `Camera.main`。
- `WaterReflectionPass.RecordRenderGraph` (`WaterReflectionFeature.cs:177`) — `ShaderTagId("ExpeditionMirror")` (`:157`)；`RTHandles.Alloc(rt, false)` (`:191`) → `ImportTexture` (`:204`) → transient 深度附件 (`:209`–`:219`，`colorFormat = GraphicsFormat.None` 于 `:214`) → `SetRenderAttachment` / `SetRenderAttachmentDepth` / `SetGlobalTextureAfterPass("_ReflectionTex")` (`:226`–`:229`) → `UseAllGlobalTextures(true)` (`:244`) → `AllowPassCulling(false)` (`:259`) → `ClearRenderTarget(true,true,Color.clear)` (`:264`)。
- `WaterMirrorSource` (`WaterMirrorSource.cs:14`) — `[ExecuteAlways]` (`:12`)；`waterPlane` (`:18`)、`mirrorCamera` (`:31`)、`public static Camera ActiveCamera { get; private set; }` (`:36`)；`OnEnable` (`:49`) 写 `ActiveCamera = mirrorCamera` (`:68`) 并 `ApplyNow()` (`:69`)，`OnDisable` (`:72`) 只在 `ActiveCamera == mirrorCamera` 时清空 (`:75`)；缺相机 / 缺水面分别用 `m_LoggedMissingCamera`/`m_LoggedMissingPlane` (`:46`/`:45`) 去重报错。
- `_WaterPlaneY` 写入 — `LateUpdate` (`:85`) 与 `ApplyNow` (`:110`) 用 `Shader.SetGlobalFloat` 写 `waterPlane.position.y` (`:104`/`:126`)；`OnValidate` (`:80`) 调 `ApplyNow()` 让编辑态拖动即时生效。
- `VertMirror` (`Sprite3D.shader:299`、`Sprite3DOutline.shader:409`) — 先 `BuildVaryings` 按主视图算全部输出，最后只覆盖 `o.positionCS = TransformWorldToHClip(mirrored)` (`Sprite3D.shader:310`)，`mirrored.y = 2 * _WaterPlaneY - y` (`:309`)；法线 / 阴影坐标 / UV 链不重算。
- `clipAbove` (`Sprite3D.shader:263`、`Sprite3DOutline.shader:373`) — 主 pass `Vert` 写 `1e4` 恒过 (`:295`/`:405`)，镜像 pass 写 `positionWS.y - _WaterPlaneY` (`:311`/`:421`)，`FragCore` 片元开头 `clip` (`:319`/`:430`)。
- `WaterMirror` pass (`Sprite3D.shader:479`、`Sprite3DOutline.shader:612`) — `LightMode="ExpeditionMirror"` (`:482`/`:615`)，硬编码 `Cull Off` (`:486`/`:619`)，`FragMirror` 复用 `FragCore` (`:434`/`:567`)，关键字集合与主 ForwardLit 一致以保住 MPB 帧动画变体 (`:498`–`:511`/`:631`–`:644`)。
- `Water2D.shader` 的 `Vert` / `Frag` (`:95`/`:122`) — 抓屏 UV 按 `UNITY_UV_STARTS_AT_TOP` 校正 (`:112`–`:118`)、按列正弦扰动 (`:138`–`:142`)、`floor(suv*pixelRes)/pixelRes` 量化 (`:146`)、按本地 uv 纵向插值浅/深水色 (`:152`–`:154`)、水面线以上 `clip` (`:130`)。

## 依赖关系
- 上游: `repo/asmdefs.md`（程序集边界）、`bootstrap/scene.md`（场景接线与层）、`ui/world.md`（水面以上世界精灵）。
- 下游: 无其它模块依赖本管线；表现由 `WaterLake.mat` 与场景接线驱动。
- 程序集层: `Expedition.Rendering` 只引用 URP Universal/Core Runtime；sprite shader 由渲染特性按 `LightMode` 间接调用，不是 C# 引用边。

## 数据与配置
- `261128GJ/Assets/Textures/WaterReflection.renderTexture` — 384×832、ARGB32、`m_DepthStencilFormat: 0` (None, `:19`)、Point、无 mip、无随机写 (`:28`)；**不得运行时 new**。
- `261128GJ/Assets/Materials/WaterLake.mat` — shader `Expedition/Water2D` (`:11`)，全部表现数值在材质属性 (`:27`–`:37`)。改水面参数只改此材质，不要在 C# 硬编码。
- `261128GJ/Assets/Settings/PC_Renderer.asset` — feature 在 `rendererFeatures` index 1，`reflectLayers.m_Bits: 64`（仅 layer 6，`m_Bits` 位于 `:18`）、`reflectionTexture` 指向上述 RT (`:19`)、`renderPassEvent: 450` (`:20`)、`disableInSceneView: 1` (`:21`)。
- `261128GJ/ProjectSettings/TagManager.asset` — layer 4 = `Water` (`:12`)、layer 6 = `WaterReflectable` (`:14`)。
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `/Game/P1/WaterLake` 在 layer 4 (`:340`–`:341`)，localPos `(-0.59,-0.102,1.086)` (`:356`)、scale `(0.8,1,0.75)` (`:357`)，挂在 `/Game/P1`(local y `2.8`)→`/Game`(local y `-20`) 之下，世界 y ≈ **-17.302**；组件 `waterPlane` 自指 (`:374`)、`mirrorCamera: {fileID: 378369661}` 指向 `/Game/GameCamera` 的 Camera (`:375`，相机节点 `:3843–3844`)、`autoUpdate: 1` (`:376`)、材质 guid `693ec264585def64e8d3b0aa473fbc02` (`:402`)；Player 与三只 Enemy 在 layer 6。

## 已知约束 / 坑
- `_WaterPlaneY` 与 `_ReflectionTex` 都刻意声明在 `UnityPerMaterial` CBUFFER 之外、不进 `Properties`（`Sprite3D.shader:117`–`:121`、`Water2D.shader:52`–`:62`）：放进材质布局会被 SRP Batcher 用材质常量覆盖，全局写入失效，水面会采样到静态旧 RT。
- 镜像只覆盖 `positionCS`；必须硬编码 `Cull Off`：镜像把 y 取反导致绕序反转，读材质级 `_Cull`（`Sprite3D.shader:445`）会让单面 quad 被整片剔除，`_Cull` 是 MPB 改不了的材质属性。
- 反射 RT 带深度缓冲会被 Render Graph 当作深度贴图、`SetRenderAttachment` 抛异常，故必须 `Depth=None`；镜像体深度由 pass 自建 transient 附件（显式 `colorFormat=None`），不用主相机深度，否则倒影被原位置地面深度遮挡。
- pass 固定在 `BeforeRenderingTransparents`，`Create()` 会把 Inspector 误改值拉回；水面材质在透明队列采样 RT，时序更早就采到上一帧。
- 多个 Game 相机同帧会共写同一张 RT：`mirrorCamera` 必须指向 `/Game/GameCamera`，由 `[ExecuteAlways]` 的 `OnEnable` 写入 `ActiveCamera`，feature 按静态量精确匹配；`ActiveCamera == null` 时静默跳过，不报错、也不回退 `Camera.main`。
- **不能把相机引用挂在 `PC_Renderer.asset` 的 feature 上**：renderer sub-asset 无法序列化「资产 → 场景对象」引用（落盘恒为 `fileID: 0`），因此相机引用留在场景侧 `WaterMirrorSource.mirrorCamera`；改回资产侧字段会静默失去门控。
- `UseAllGlobalTextures(true)` 必须保留：`FragCore` 走 `UniversalFragmentPBR` 全链路，阴影 / cookie / GI / AO / lightmap 全局绑定随关键字变化，录制期无法确定，漏声明会黑阴影，故保守整 pass 声明。
- MPB 帧动画靠同 shader 同属性保住：镜像 pass 关键字必须与 ForwardLit 完全一致，否则倒影取到首帧或静态图；`FragCore` 的两个入口都先 `clip(clipAbove)`，不要把 `1e4` 挪到镜像 pass。
- 湖面位置/尺寸是场景手摆的（HEAD localPos `(-0.59,-0.102,1.086)` / scale `(0.8,1,0.75)`，由 `GameCamera` 视口反推），改相机或分辨率后需复调；`_PixelRes` 应与游戏视口同宽高比（384×832 竖屏）。delta 中记录的旧值 `(0.4,-0.15,0.6)` 与世界 y `-17.35` 已不是 HEAD 事实。
- 资产 guid 与层索引被场景 / Renderer 引用：不要重命名 `WaterLake.mat`、`WaterReflection.renderTexture` 或改 layer 6 的名字。

## Links
- Parent: INDEX.md
