# World Layer

> last-verified: 8be1d2a @ 2026-12-03

## 职责范围
拥有 UI 背后的世界画面：按当前页切换世界根节点（`/Game/P1..P3`）的激活与相机底色。不负责页面内控件，不负责物品图标（见 ui/sheets.md、ui/storage-grid.md）。`GameManager` 只管场景根下的世界层，**不**改写 `Game UI/Pages` 的 CanvasGroup/active（那归 `PagePager`）。

## 关键路径
- `261128GJ/Assets/Scripts/UI/World/WorldSceneState.cs` — 世界状态枚举与页号映射
- `261128GJ/Assets/Scripts/UI/World/GameManager.cs` — 状态 → 世界根激活/相机底色的表现器（权威实现）
- `261128GJ/Assets/Scripts/UI/World/WorldScenePresenter.cs` — 旧表现器，已 `[System.Obsolete]`，文件保留但不再是权威
- `261128GJ/Assets/Scripts/UI/World/SpriteAspectFitter.cs` — 非方形贴图按源图宽高比缩放几何（工作区未跟踪，未纳入 `last-verified`）
- `261128GJ/Assets/Scripts/UI/World/SpriteFrameAnimator.cs`、`SpriteFrameMath.cs`、`SpriteAnimationData.cs` — 世界精灵的 Aseprite 帧动画（详见 ui/world-frame-animation.md）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `GameCamera`、`IconCamera`、`/Game` 下世界节点
- `261128GJ/Assets/Textures/Icon/` — 世界精灵来源（Sprite 导入）

## 核心符号
- `WorldSceneState` (`WorldSceneState.cs:10`) — `Battle=0`（P1）、`Camp=1`（P2）、`Settings=2`（P3），语义命名取代散落的 `SetActive`。
- `WorldSceneStateMap.FromPage(int)` (`WorldSceneState.cs:20`) — 页号 → 世界状态；越界落到 `Battle`，与 pager 钳制一致。
- `GameManager` (`GameManager.cs:26`) — `enum WorldState{P1,P2,P3}` (`:33`)、`[Serializable] WorldEntry{ state; root:GameObject; backgroundCamera; cameraBackground; fadeSeconds }` (`:42`)、`entries[]`/`initialState`/`pager`/`subscribeToPager`；`Current` (`:82`)、`ApplyPage(int)` (`:128`) 经 `WorldSceneStateMap.FromPage` 翻译、`ApplyState(WorldState,bool)` (`:138`) 幂等（同状态不重播、不重写相机），空 `root` 条目跳过。
- `GameManager` 同步：`OnEnable` 订阅 `PagePager.PageChanged` 并用 `CurrentPage` 对齐一次，`OnDisable`/`OnDestroy` 退订（带 `subscribed` 幂等位）。**不做淡入**：硬切 `SetActive`，`fadeSeconds` 仅为迁移字段。
- `WorldScenePresenter` (`WorldScenePresenter.cs:22`，已 `[System.Obsolete]`) — `WorldEntry{ state; root:CanvasGroup; artwork:SpriteRenderer; … }`；`CrossFadeSeconds` (`:46`)、`Current` (`:64`)、`ApplyPage` (`:76`)、`ApplyState` (`:82`)、`HasEntry` (`:160`) 仍在但不应再接线。
- `SpriteAspectFitter` (`SpriteAspectFitter.cs:20`) — `MeshRenderer` 依赖；`Fit()` (`:47`) 只写 `transform.localScale.x/y`，`ComputeScale(float,float,Vector3)` (`:73`) 纯函数；源图宽高比 → 几何宽高比（工作区未提交，见已知约束）。
- `SpriteFrameAnimator` (`SpriteFrameAnimator.cs:18`) — 挂在 `/Game/P1/Player`（`ExpeditionPreview.unity:2874`）与 `/Game/P2/Player`（`:3413`）；`Play`/`PlayOnce`/`Tick(float)` + MPB 写 `_MainTex`/`_MainTex_ST`，`alignGeometry` 可选几何补偿。两处序列化实例均为 `alignGeometry: 1`、`canvasSize: 256×256`、`pixelsPerUnit: 100`（`:2911-2913`、`:3446-3448`）。（详细符号见 ui/world-frame-animation.md）

## 依赖关系
- 上游: UnityEngine（GameObject / Camera / SpriteRenderer，`GameManager` 不再依赖 CanvasGroup）、bootstrap/scene.md。
- 下游: bootstrap/composition-root.md（`GameBootstrapper.world` 类型为 `GameManager`）、ui/navigation.md（`PagePager.PageChanged` 来源）、tests/editmode.md（`GameManagerTests`）。

## 数据与配置
- 世界精灵在 `Assets/Textures/Icon/` 下按 Sprite（Single、PPU 100、无 mipmap）导入。
- 相机底色由 `WorldEntry.backgroundCamera` 的 `clearFlags/backgroundColor` 与 `WorldEntry.cameraBackground` 决定。
- 场景接线：`GameManager` 宿主接 `entries`（P1/P2/P3 → 对应世界根）、`pager` → `PagePager`；`GameBootstrapper.world` 指向该组件。

## 已知约束 / 坑
- 相机若未设 `tag=MainCamera` / `cullingMask=Everything`，世界精灵不可见；改相机会影响所有页。
- P2/P3 页根 `Image` 已 `enabled=false`（组件保留），否则不透明整页底色会挡住世界层。
- 3D 图标/立牌管线（`Assets/Shaders/Sprite3D.shader`、`Assets/Materials/Sprite3D.mat`、`IconLit3D.*`）已成体系；但 `SpriteAspectFitter.cs`、`Assets/Materials/3D.mat` 等仍为工作区未跟踪文件，HEAD 不含它们，读代码前先确认是否已提交。
- `SpriteAspectFitter` 运行期在 `Fit()` 后手改 `localScale` 会被下一次 `Fit()`（`OnValidate` 或显式调用）覆盖；`OnValidate` 只存在于 Editor，先判 `gameObject.scene.IsValid()`，预制体资产/导入阶段跳过。当前材质 `Sprite3D.mat` 的 `_AspectMode: 0`（Stretch），几何宽高比由该组件负责。
- 世界层 `Player` 的贴图是静态单帧 GIF（`gamejamzhujiao_{zoulu,gongji}.gif`），**不是** Aseprite 图集；帧动画靠 `SpriteFrameAnimator` 运行时用 MPB 覆盖 `_MainTex` + `_MainTex_ST`，材质资产本身仍指向 GIF。只想换贴图而不切帧会得到一张静止的 GIF 首帧。
- `Sprite3D.shader` 的 `ShadowCaster` 写死 `Cull Off`（`Sprite3D.shader:420`，不跟材质 `_Cull` 联动），单面 Plane 才会在点光/聚光背面视角仍投影；改回 `Cull [_Cull]` 会让点光/聚光阴影消失。主 pass 仍是 `Cull [_Cull]`（`:232`）。
- `Sprite3D.shader`/`Sprite3D.mat` 仍有工作区未提交改动（HEAD 版与工作区差异大）；在 HEAD 上读到的翻转默认值与材质 `_FlipU`/`_FlipV` 键**不代表运行时状态**，改动前先 `git status`。

## Links
- Parent: INDEX.md