# World Layer

> last-verified: f85dd6c(工作区) @ 2026-12-04

## 职责范围
拥有 UI 背后的世界画面：按当前页切换世界根节点（`/Game/P1..P3`）的激活与相机底色，并驱动 P1 战斗表现（3 个怪物槽位、怪物/主角血条、攻击受击动画）。不负责页面内控件，不负责物品图标（见 ui/sheets.md、ui/storage-grid.md）。`GameManager` 只管场景根下的世界层，**不**改写 `Game UI/Pages` 的 CanvasGroup/active（那归 `PagePager`）。战斗表现只写场景里预先摆好的节点，不运行时建对象（见 rules/no-runtime-construction.md）。

## 关键路径
- `261128GJ/Assets/Scripts/UI/World/WorldSceneState.cs` — 世界状态枚举与页号映射
- `261128GJ/Assets/Scripts/UI/World/GameManager.cs` — 状态 → 世界根激活/相机底色的表现器（权威实现）
- `261128GJ/Assets/Scripts/UI/World/WorldScenePresenter.cs` — 旧表现器，已 `[System.Obsolete]`，文件保留但不再是权威
- `261128GJ/Assets/Scripts/UI/World/BattleStageView.cs` — P1 战斗表现（事件消费者 + 快照对齐），工作区未提交
- `261128GJ/Assets/Scripts/UI/World/HpBarMath.cs` — 血条纯函数（颜色分段、trail、数字），工作区未提交
- `261128GJ/Assets/Scripts/UI/World/SpriteAspectFitter.cs` — 非方形贴图按源图宽高比缩放几何（工作区未跟踪）
- `261128GJ/Assets/Scripts/UI/World/SpriteFrameAnimator.cs`、`SpriteFrameMath.cs` — 世界精灵帧动画（详见 ui/world-frame-animation.md）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `GameCamera`、`IconCamera`、`/Game` 下世界节点

## 核心符号
- `WorldSceneState` (`WorldSceneState.cs:10`) — `Battle=0`（P1）、`Camp=1`（P2）、`Settings=2`（P3），语义命名取代散落的 `SetActive`。
- `WorldSceneStateMap.FromPage(int)` (`WorldSceneState.cs:20`) — 页号 → 世界状态；越界落到 `Battle`，与 pager 钳制一致。
- `GameManager` (`GameManager.cs:26`) — `enum WorldState{P1,P2,P3}` (`:33`)、`[Serializable] WorldEntry{ state; root:GameObject; backgroundCamera; cameraBackground; fadeSeconds }` (`:42`)、`entries[]`/`initialState`/`pager`/`subscribeToPager`；`Current` (`:82`)、`ApplyPage(int)` (`:128`)、`ApplyState(WorldState,bool)` (`:138`) 幂等，空 `root` 跳过；`Configure(IReadOnlyList<WorldEntry>, PagePager)` 只写条目与 pager、清 `applied`（工作区未提交）。`OnEnable` 订阅 `PagePager.PageChanged` 对齐一次，`OnDisable`/`OnDestroy` 退订；不做淡入，`fadeSeconds` 仅为迁移字段。
- `WorldScenePresenter` (`WorldScenePresenter.cs:22`，已 `[System.Obsolete]`) — 旧表现器，不应再接线。
- `SpriteAspectFitter` (`SpriteAspectFitter.cs:20`) — `MeshRenderer` 依赖；`Fit()` (`:47`) 只写 `transform.localScale.x/y`，`ComputeScale(float,float,Vector3)` (`:73`) 纯函数（工作区未提交）。
- `BattleStageView` (`BattleStageView.cs:29`) — `MaxSlots = 3` (`:32`)；`MonsterSlot` 槽位 i == 房间内下标 i (`:78`)，`BarView` 五层引用 (`:43`)；`Consume(IReadOnlyList<CombatEvent>)` (`:211`) 是一次性动画唯一来源：`HeroAttacked` 分支 `ShowDamageFloat`(`:446`)、`EnemyKilled` 分支 `ShowDropFloat`(`:462`)（经 `BindFloatingText` 注入跳字，见 ui/floating-text.md）；`Apply(in P1View.P1Snapshot)` (`:261`) 只做首帧/重连对齐，`ValidateSlots()` 缺引用 LogError 跳过。`autoLayout` 默认 false (`:101`)，场景摆放决定位置；`barBelowBody` (`:103`，默认 -0.28，负值=脚下) 在 `autoLayout==true` 时排布，默认不写任何 Transform。
- 战斗表现口径（Octopath 式）：单目标严格化——`Apply` 中 `ratio = i == targetIndex ? targetRatio : 1f` (`:295`)，非目标存活怪恒满血；已删受击闪白/怪物变色（`PlayHit`/`FlashSlot`/`WriteBodyColor`/`MaterialPropertyBlock` 对 body 的写入全无），只留 `PlayAttack` (`:805`) 与血条 trail 残影；死亡为「血条归零 + trail 停 `deathHoldSeconds=0.5` → `SetActive(false)`」。怪物条只留 Background/Fill/Trail（label 强制隐藏），主角条走固定 HUD、零世界坐标写入，宽度由 `anchorMax.x`/`SetGapFill` 驱动 (`:779`)，`EnsureHeroBarVisible` (`:581`) 每次 `Apply` 显式显示并在 `activeInHierarchy==false` 时 `WarnAlways`，`SelfCheckHeroFill` (`:622`) 比对 fill 与 ratio（偏差 >0.01 告警），`LogState` (`:726`) 输出结构化自检日志；`ApplyReason`/`HideReason` (`:313`/`:304`) 可从 Console 读出隐藏原因（门后清空怪物是正确行为，非 bug）。
- `HpBarMath` (`HpBarMath.cs:17`) — 纯函数，`Ratio(int,int)` (`:32`)、`ColorForRatio(float,Color,Color,Color)` (`:41`) 两断点（`HealthyThreshold=0.50` `:20` / `CriticalThreshold=0.25` `:23`：>0.5 绿 / 0.25–0.5 黄 / ≤0.25 红）、`ShouldPulse(float)` (`:49`)、`TrailStep(float,float,float,ref float)` (`:66`)（`TrailHoldSeconds=0.5` `:26` 冻结后指数追平 `TrailCatchUpSpeed=6` `:29`；`trail<=target` 回血立即跟随、连续受击不重置 `holdElapsed`）、`ShouldShowTrail(float,float)` (`:88`，满血隐藏)、`Text(int,int)` (`:91`，`cur/max`，钳到 0..max)。
- `SpriteFrameAnimator` (`SpriteFrameAnimator.cs:28`) — `library`/`defaultClipId` 按 clipId 查表（详见 ui/world-frame-animation.md）。

## 依赖关系
- 上游: UnityEngine（GameObject / Camera / SpriteRenderer）、bootstrap/scene.md、gameplay/combat-events.md（`CombatEvent` 事件流）、ui/p1-expedition.md（`P1Snapshot`）。
- 下游: bootstrap/composition-root.md（`GameBootstrapper.world`/`battleStage`）、ui/navigation.md（`PagePager.PageChanged`）、tests/editmode.md、tests/playmode.md。

## 数据与配置
- 世界精灵在 `Assets/Textures/Icon/` 下按 Sprite（Single、PPU 100、无 mipmap）导入。
- 相机底色由 `WorldEntry.backgroundCamera` 的 `clearFlags/backgroundColor` 与 `WorldEntry.cameraBackground` 决定。
- 场景接线：`GameManager` 宿主接 `entries`/`pager`；`BattleStageView.slots[0..2]` 必须引用 `/Game/P1/Enemy1`、`Enemy1 (1)`、`Enemy1 (2)`，`heroBar` 引用 `/Game/P1/WorldCanvas/HeroBar` 的 Background/Trail/Fill/Flash/Text 五层；均缺引用则 LogError 跳过表现。
- 血条数学为 `HpBarMath` 纯函数（见「核心符号」）；场景节点缺失时只跳过对应层，不补建。

## 已知约束 / 坑
- 相机若未设 `tag=MainCamera` / `cullingMask=Everything`，世界精灵不可见；改相机会影响所有页。
- P2/P3 页根 `Image` 已 `enabled=false`（组件保留），否则不透明整页底色会挡住世界层。
- **槽位语义是硬约束**：槽位 i 恒为房间内绝对下标 i（每房最多 3 只，与 3 个场景占位 1:1），`HeroAttacked.TargetIndex` 直接就是槽位号；改房间怪物数上限必须同步 `BattleStageView.MaxSlots` 与场景占位。
- 一次性表现（Attack/Hit/闪白/死亡移除/血条变化）只来自 `Consume(events)`；`Apply(snapshot)` 只做对齐，不可混用为 diff 猜事件（历史缺陷：Hit 打在新目标上）。
- 引用缺失时 LogError 并跳过，绝不运行时建对象（rules/no-runtime-construction.md）；曾存在的 `EnsureBattleStage()` 已删除。
- `SpriteAspectFitter` 运行期在 `Fit()` 后手改 `localScale` 会被下一次 `Fit()` 覆盖；`OnValidate` 只存在于 Editor，先判 `gameObject.scene.IsValid()`。
- 世界层 `Player` 的贴图是静态单帧 GIF，帧动画靠 `SpriteFrameAnimator` 运行时用 MPB 覆盖 `_MainTex` + `_MainTex_ST`，材质资产本身仍指向 GIF。
- `Sprite3D.shader` 的 `ShadowCaster` 写死 `Cull Off`，单面 Plane 才会在点光/聚光背面视角投影；改回 `Cull [_Cull]` 会让点光/聚光阴影消失。主 pass 仍是 `Cull [_Cull]`。
- `IconLit3D.shader`（guid `fbcda26f…`）在 HEAD 的材质、场景与 `Prefabs/UI/*.prefab` 中零引用，所有材质 `m_Shader` 已指向 `Expedition/Sprite3D`（guid `f56a6d9b…`）；不要以为它还在运行。
- `Sprite3D.shader`/`Sprite3D.mat` 仍有工作区未提交改动；在 HEAD 上读到的翻转默认值与材质 `_FlipU`/`_FlipV` 键不代表运行时状态，改动前先 `git status`。
- 场景节点实际名是 `Enemy1` / `Enemy1 (1)` / `Enemy1 (2)`（不是 `Enemy2`/`Enemy3`）；三只怪的 `sharedMaterial` 已拆为 `Enemy1.mat`/`Enemy2.mat`/`Enemy3.mat`（工作区未跟踪，guid 保留），接线顺序为 Enemy1→Enemy1.mat、Enemy1 (1)→Enemy2.mat、Enemy1 (2)→Enemy3.mat；`Enemy.mat` 保留但全库已无引用。材质 shader 为 `Expedition/Sprite3DOutline`（alpha clip），怪物血条的半透明底/淡出需另建材质或改用 UI `Image`。
- 怪物条兄弟顺序 `Bg, Fill, Trail` 是硬约束：`SetGapFill`(`:779`) 让 Trail 只覆盖 `[fill,1]` 缺口，要求 Trail 渲染在 Fill 之后；若移到 Fill 之前会被盖住「消失」。
- 新增双面掉落 shader `Expedition/IconLit3DDoubleSided`（工作区未跟踪）复制 `IconLit3D`，四个 Pass 全 `Cull Off`、`frontSign` 取代 `dot(normal,view)` 的 flip；`DropDownDoubleSided.mat` 的 `_MainTex` 只是占位图，运行时由 MPB 覆盖，必须换掉 Plane 原本的 `DropDown.mat` 才是双面。
- `Sprite3D.shader`（工作区）已删 `_BackfaceFlip`、默认 `_Cull=2`(Cull Back)、`_FlipV` 默认 1、四 pass 共用 `ResolveSpriteUV`；`ShadowCaster` 写死 `Cull Off` 让点光/聚光可投影。`Sprite3D.mat` 当前 `_FlipV: 0` 与 shader 默认不一致，改材质前先 `git status`。

## Links
- Parent: INDEX.md
