# Sheets

> last-verified: 36ae86e @ 2026-12-04

## 职责范围
拥有物品详情检视、对比与结算三类弹层。不负责背包/仓库格（见 ui/storage-grid.md），不写存档，不自行计算规则数值。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Sheets/SheetBase.cs` — 弹层基类（开/关与可见性）
- `261128GJ/Assets/Scripts/UI/Sheets/ItemDetailSheet.cs` — 物品详情（RenderTexture 立绘 + 检视）
- `261128GJ/Assets/Scripts/UI/Sheets/CompareSheet.cs` — 穿戴对比
- `261128GJ/Assets/Scripts/UI/Sheets/SettlementSheet.cs` — 结算表
- `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs` — 立绘转台检视（`Expedition.UI` 内）
- `261128GJ/Assets/Textures/IconInspect.renderTexture` — 立绘渲染目标（`IconCamera.m_TargetTexture` 指向它）
- 稀有度底板 `/inspector/ShowPlane` — 场景内嵌材质 `Lit (Instance)`（`ExpeditionPreview.unity` 的 `Material &195166339`，`m_Shader: guid 933532a4…` = URP `Lit`）；不落 `.mat` 资产，改色由 `ItemDetailSheet` 经 `MaterialPropertyBlock` 写 `_BaseColor`

## 核心符号
- `ItemDetailSheet.Open(ItemEntry)` / `Close()` — 签名稳定，`GameBootstrapper` 调用点依赖它；`Open` 在 `Apply` 后调 `inspector.ResetInspection()`，`Apply` 通过 `inspector.SetIcon(sprite)` 把大图交给主体渲染器；有图标时启用 `artTexture`（RawImage 显示序列化 `iconTexture`），无图标时回退稀有度色块 + 字形。
- `IconInspector` (`IconInspector.cs:26`) — 实现 `IBeginDragHandler/IDragHandler/IEndDragHandler`，只旋转 `iconPivot`（不是相机）。**相机朝向由场景决定**：`ExpeditionPreview.unity:3301` 的 `IconCamera` 为透视 + 斜置构图，`targetTexture` 指向 `IconInspect.renderTexture`（`:3392`）；`/IconPivot` (`:5301`) 与 `IconInspector.iconPivot` 绑定 (场景 `:14998`)。厚度感来自「斜置 + 偏航耦合」。`pitch = RestPitch*(faceCameraBias?1:0)+俯仰+yaw*PitchCoupling`、`roll = RestRoll*(faceCameraBias?1:0)+yaw*RollCoupling`。
- `IconInspector.SoftClamp(x,soft,hard)` (`IconInspector.cs:185`) — `|x| ≤ soft` 线性，超出 `soft+(hard-soft)*(1-e^(-over/(hard-soft)))`，单调渐近永不超过 `hard`；偏航 `SoftLimit=30` (`:45`)/`HardLimit=45` (`:48`)，俯仰 `14` (`:51`)/`20` (`:54`)。
- `IconInspector.iconRenderer` / `ResolveRenderer()` (`:221`) — 放宽为基类 `Renderer`；解析顺序 `iconPivot` 下 `GetComponentInChildren<SpriteRenderer>` → 未命中再 `GetComponentInChildren<MeshRenderer>`。
- `IconInspector.SetIcon(Sprite)` (`:250`) — 对 `SpriteRenderer` 写 `.sprite`；对 `MeshRenderer` 用 `MaterialPropertyBlock` 写 `_MainTex`（**禁止 `renderer.material`**）；`null` 时写入缓存的 1×1 全透明 `Texture2D`（`TransparentTexture`，`:119`）。
- `IconInspector.Tick(float)` (`IconInspector.cs:465`) — 两路：`returning` 时按 `EaseOutBack` 在 `returnDuration`（默认 0.5s，clamp `[0.01,0.5]`）内插值并精确收尾到 `(RestPitch,0,RestRoll)`；否则按 `1-e^(-Smoothing*dt)` 逼近已钳制目标。`OnEndDrag` (`:362`) 调 `BeginReturn()` (`:389`)，拖拽调 `CancelReturn()` (`:342`) 打断缓动；只读 `IsReturning` (`:160`)/`ReturnDuration` (`:72`)。
- `ItemDetailSheet.ShowPlaneColorFor(int,Color,float)` — 用 `UiTheme.RarityBadge` 结果按 strength 与 neutral 做 `Color.Lerp`（rarity clamp 到 [1,5]）算展示底板 `_BaseColor`，经 `MaterialPropertyBlock` 写 `showPlaneRenderer`（场景内嵌 `Lit (Instance)` 材质，见关键路径）；`Apply(null)`/`Hide()` 复原 neutral `(0.5,0.5,0.5,1)`。
- `CompareSheet` / `SettlementSheet` — 根组件由 `CompareSheet.prefab`/`SettlementSheet.prefab` 提供（见 ui/prefabs.md）。

## 依赖关系
- 上游: core/domain-types.md、data/item-catalog.md（`Icon`/`IconThumb`）、ui/prefabs.md、ui/visuals.md。
- 下游: bootstrap/composition-root.md（`OnItemSelected`、`OnSlotClicked`、结算回调）、tests/editmode.md（`IconInspectorTests`）、tests/playmode.md。

## 数据与配置
- 大图 `Icon`（256²）供详情/对比；小尺寸格子走 `IconThumb`（64²，见 data/item-catalog.md）。
- `IconInspector` 的序列化项：`iconPivot`、`iconRenderer`、`iconTexture`、`degreesPerUnit`、`followFactor`、`returnToRest`、`faceCameraBias`、`returnDuration`。

## 已知约束 / 坑
- 转台角度由 `Tick` 直接写 `localRotation`，**不走** `IUiTween`：`IUiTween` 没有「任意 Transform 旋转 + 自定义缓动 + 可取消」入口，并发补间会互相打架（与 Pager 拖拽 alpha 同一约定）。
- 松手归正是按 `EaseOutBack` 的 0.5s 弹性缓动（`ReturnOvershoot=0.85`，峰值约 2.66% 过冲），`Mathf.LerpUnclamped` 绕开 `SoftClamp`；`returnToRest=false` 时停在松手姿态。
- `iconPivot` 未接线时 `Awake` 告警一次并自我禁用，不抛异常；回正途中 `iconPivot` 丢失也会 `CancelReturn()` 收尾，不允许状态卡死。
- 渲染管线：`IconCamera` 透视 + `targetTexture` 指向 `IconInspect.renderTexture`、`clearFlags=2`、背景 RGBA `(0,0,0,0)`；`/Icon` 挂到 `IconPivot` 之下并用专用 cullingMask bit3。HEAD 材质 `IconLit3D.mat:11` 指向 `Expedition/Sprite3D`（guid `f56a6d9b…`）；`IconLit3D.shader` 的 `_BackfaceFlip` 仍存在但无材质引用；`Sprite3D.mat` 已删除，`SpriteLit2D.mat` 已删除（`SpriteLit2D.shader` 仍在，未被材质引用）。稀有度底板是场景内嵌 `Lit (Instance)`，改色走 `ItemDetailSheet.ShowPlaneColorFor` (`:100`) 的 MPB `_BaseColor` (`:55`)。
- `SheetBase.OpenChanged` 事件 (`SheetBase.cs:61`) 与 `PagePager.blockingSheets` (`PagePager.cs:373`) 已随 `36ae86e` 入 HEAD；改相关接线前仍以场景实际序列化为准。

## Links
- Parent: INDEX.md