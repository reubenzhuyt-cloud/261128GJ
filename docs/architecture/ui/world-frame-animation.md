# Frame Animation (Sprite3D)

> last-verified: 8be1d2a @ 2026-12-03

## 职责范围
用纯 C# 轮询把 Aseprite 逐帧图集播成世界层精灵动画，不依赖 `Animator` / `AnimationClip` / `.controller`。负责：帧矩形 → `_MainTex_ST`、裁切帧的轴心/几何补偿、动画数据自愈。**不负责**：世界根的激活切换（见 ui/world.md `GameManager`）、材质资产的持久化修改（运行时只走 MPB）、`.aseprite` 导入设置。

## 关键路径
- `261128GJ/Assets/Scripts/UI/World/SpriteFrameMath.cs` — 纯静态数学：UV 矩形、裁切偏移、几何缩放/位移、帧号解析与排序
- `261128GJ/Assets/Scripts/UI/World/SpriteAnimationData.cs` — `[Serializable]` 动画数据（一动画 = 一张图集贴图 + N 个裁切 Sprite）
- `261128GJ/Assets/Scripts/UI/World/SpriteFrameAnimator.cs` — `MonoBehaviour`，`Update` 轮询 + MPB 写 `_MainTex` / `_MainTex_ST`
- `261128GJ/Assets/Editor/SpriteFrameAnimatorEditor.cs` — `CustomEditor`，内置「从 Aseprite 资产填充帧」按钮 + `SpriteFrameImportUtility`
- `261128GJ/Assets/Shaders/Sprite3D.shader` — `ResolveSpriteUV` 帧内局部翻转链（`_FlipU` / `_FlipV`）
- `261128GJ/Assets/Tests/EditMode/SpriteFrameAnimatorTests.cs` — 纯函数与真实 `.aseprite` 资产断言（asmdef 为 `Expedition.Navigation.EditModeTests`，已引用 `Expedition.Editor`）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `/Game/P1/Player`、`/Game/P2/Player` 各挂一个 `SpriteFrameAnimator`

## 核心符号
- `SpriteFrameMath` (`SpriteFrameMath.cs:21`) — 全 `public static` 无副作用；`ComputeUvRect` (`:37`) 产 `(tilingX,tilingY,offsetX,offsetY)` 直接喂 `_MainTex_ST`；`ComputeTrimOffset` (`:67`)、`ComputeLocalScale` (`:84`)、`ComputeLocalPosition` (`:105`)、`TryParseFrameIndex` (`:127`)、`SortCompare` (`:154`)。
- `ComputeTrimOffset` (`SpriteFrameMath.cs:67`) — 由 Aseprite pivot 反解：`offsetX = canvasW/2 - pivotPx.x`、`offsetY = -pivotPx.y`（注释 `:56-65`）；四个动画 34 帧已对源像素逐帧核对。
- `SpriteAnimationData` (`SpriteAnimationData.cs:13`) — 字段 `name`/`frames`/`fps`(默认 10)/`loop`/`frameDurations`；`DurationOf(int)` (`:34`)、`TotalDuration` (`:49`)、`Validate()` (`:82`) 自愈：剔空帧、`frameDurations` 长度不符整组丢弃、非法 `fps` 回落。
- `SpriteFrameAnimator` (`SpriteFrameAnimator.cs:18`) — `Play(string,restart=false)` (`:119`)、`PlayOnce(string,restart=true,onComplete)` (`:134`)、`Stop` (`:146`)、`Pause` (`:156`)、`Resume` (`:165`)、`Tick(float)` (`:177`)、`ClearMaterialOverrides` (`:238`)、`RepairSettings` (`:316`)；事件 `FrameChanged` (`:74`)、`AnimationCompleted` (`:77`)。
- 序列化默认值：`DefaultCanvasSize = 256×256` (`SpriteFrameAnimator.cs:22`)、`DefaultPixelsPerUnit = 100` (`:23`)、`alignGeometry` (`:41`)。
- `SpriteFrameImportUtility` (`SpriteFrameAnimatorEditor.cs:134`) — `LoadFramesInOrder` (`:140`)、`FrameIndicesInOrder` (`:162`)、`ReadCanvasSize` (`:178`)；`SpriteFrameAnimatorEditor` (`:19`)。
- `ResolveSpriteUV(float2)` (`Sprite3D.shader:193`) — 唯一 UV 链，四个 pass 共用：`_MainTex_ST` 定位 → 帧内局部 `1-x`/`1-y` → 映射回图集 → `ApplyAspect`；零 tiling 直接返回 `st.zw`（`:200-203`）。`_FlipU`/`_FlipV` 在 HEAD 中**已声明**（Properties `:38`/`:35`，`UnityPerMaterial` `:122-123`，默认均 1）；但 HEAD 的 `Sprite3D.mat` 材质仍是旧版、未写这两个键，实际取值由工作区未提交材质决定。

## 依赖关系
- 上游: UnityEngine（`MonoBehaviour`/`MaterialPropertyBlock`/`Sprite`）、`Expedition.Editor`（仅编辑器工具与测试）、ui/world.md（挂在世界层 `Player` 上）。
- 下游: tests/editmode.md（`SpriteFrameAnimatorTests`）。

## 数据与配置
- 动画数据全部序列化在 `SpriteFrameAnimator.animations` 里，**不是**独立 `.asset`；帧 `Sprite` 子资产来自 `.aseprite`（`LoadAllAssetsAtPath`）。
- 场景接线（HEAD `8be1d2a`）：`/Game/P1/Player`（`ExpeditionPreview.unity:2874`）待机=`zhanli`(8 帧,循环)+走路=`zoulu`(8 帧,循环)，材质 `Player_p1.mat`（guid `632a5854…`）；`/Game/P2/Player`（`:3413`）待机=同 `zhanli` + 攻击=`gongji`(12 帧,`loop: 0`)，材质 `Player.mat`（guid `a488fa9a…`）。两者 `defaultAnimation=待机`、`playOnEnable=1`、`alignGeometry=1`、`canvasSize=256×256`、`pixelsPerUnit=100`。
- 三个 `.aseprite` 图集：zhanli `9ab52193…`、gongji `4cbec95d…`、zoulu `6e82a7dc…`，均在 `261128GJ/Assets/Textures/主角动作/` 下。

## 已知约束 / 坑
- **一个动画 = 一张图集贴图 + N 个裁切 Sprite 子资产**，只换 `_MainTex` 不会切帧，必须同时写 `_MainTex_ST`；帧矩形被裁切且轴心逐帧变化（gongji 12 帧有 10 种尺寸），靠 `ComputeTrimOffset` 反解。
- `_FlipU`/`_FlipV` 必须是**帧内局部镜像**，不能整 UV 空间镜像——后者配合 `_MainTex_ST` 会取到水平对称的另一帧（k → 11-k）。`_MainTex_ST=(1,1,0,0)` 时退化为旧的 `1-v`，单图使用方行为不变。
- `_FlipU`/`_FlipV` 是 float 属性**不是 keyword**；材质里残留的 `_FLIPV_ON` / `_BACKFACEFLIP_ON` 是脏数据，不参与逻辑，不要据此判断翻转状态。
- 帧动画材质必须 `_AspectMode = 0`（Stretch）：`ApplyAspect`（`Sprite3D.shader:161`）在翻转**之后**执行且用整张贴图的 TexelSize + `uv=0.5` 中心做 Fit/Cover 重映射，会与图集帧定位冲突（帧漂移、`IsFitPadding` 误判）。
- MPB 写 `_MainTex_ST`（`UnityPerMaterial` CBUFFER 成员）依赖「MPB 让该 renderer 退出 SRP Batcher」；若将来 URP 把它挪进 per-instance instancing buffer，动画会**静默**失效（只剩共享材质的第 0 帧），代码无运行时探测。
- `RepairSettings` 只在值非法（`<=0` / `NaN` / `Infinity`）时改写，合法非默认值（如 320×320）不会被 `OnValidate` 冲回默认。
- `Play(name,restart:false)` 语义：同名正在推进 → 幂等；同名已播完/暂停/停止 → 从第 0 帧重播。
- `Player.mat` 的 `_MainTex` 仍是 `gamejamzhujiao_gongji.gif`、`Player_p1.mat` 仍是 `gamejamzhujiao_zoulu.gif`；GIF 导入为静态单帧纹理（`textureType: 0`、`spriteMode: 0`），**材质资产本身没改**，运行时由 MPB 覆盖成 `.aseprite` 图集帧。
- HEAD 的 `Sprite3D.mat` 是旧版（`_BackfaceFlip`、`_Cull: 0`、无 `_FlipU`/`_FlipV`），材质上的翻转开关与 `_AspectMode` 全部只存在于工作区未提交改动；读 HEAD 材质判断运行时朝向会得到相反结论。
- `alignGeometry` 只写 localPosition 的 X/Y；`Player` 父节点带旋转（`P1`/`P2` 下 `Player` localRotation 为 ±90°X），「上」方向由父层决定，几何匹配出问题时先查父节点旋转。

## Links
- Parent: INDEX.md