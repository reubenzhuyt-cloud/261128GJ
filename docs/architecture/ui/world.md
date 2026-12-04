# World Layer

> last-verified: c3cfc57 @ 2026-12-04

## 职责范围
拥有 UI 背后的世界画面：按当前页切换世界根节点（`/Game/P1..P3`）的激活与相机底色，并驱动 P1 战斗表现（3 个怪物槽位、怪物/主角血条、攻击受击动画）。不负责页面内控件，不负责物品图标（见 ui/sheets.md、ui/storage-grid.md）。`GameManager` 只管场景根下的世界层，**不**改写 `Game UI/Pages` 的 CanvasGroup/active（那归 `PagePager`）。战斗表现只写场景里预先摆好的节点，不运行时建对象（见 rules/no-runtime-construction.md）。

## 关键路径
- `261128GJ/Assets/Scripts/UI/World/WorldSceneState.cs` — 世界状态枚举与页号映射
- `261128GJ/Assets/Scripts/UI/World/GameManager.cs` — 状态 → 世界根激活/相机底色的表现器（权威实现）
- `261128GJ/Assets/Scripts/UI/World/WorldScenePresenter.cs` — 旧表现器，已 `[System.Obsolete]`，文件保留但不再是权威
- `261128GJ/Assets/Scripts/UI/World/BattleStageView.cs` — P1 战斗表现（事件消费者 + 快照对齐）
- `261128GJ/Assets/Scripts/UI/World/HpBarMath.cs` — 血条纯函数（颜色分段、trail、数字）
- `261128GJ/Assets/Scripts/UI/World/SpriteAspectFitter.cs` — 非方形贴图按源图宽高比缩放几何（HEAD 已有源码；场景未挂该组件）
- `261128GJ/Assets/Scripts/UI/World/MonsterPoolMath.cs`、`MonsterAppearanceList.cs` — 怪物池抽样与外观库（见 ui/world-frame-animation.md）
- `261128GJ/Assets/Materials/PlayerOutline.mat`、`Enemy1.mat`/`Enemy2.mat`/`Enemy3.mat` — 均指向 `Expedition/Sprite3DOutline`；`BattlePlaceholder.mat` 已由 `3a96ffe` 删除（零引用资产；其 shader GUID 指向 URP 包内 `Unlit.shader`，属正常包内引用而非悬挂）。
- `261128GJ/ProjectSettings/TagManager.asset` — layer 4 `Water`、layer 6 `WaterReflectable`（水面以上精灵所在层）
- `261128GJ/Assets/Scripts/UI/World/SpriteFrameAnimator.cs`、`SpriteFrameMath.cs` — 世界精灵帧动画（详见 ui/world-frame-animation.md）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `GameCamera`、`IconCamera`、`/Game` 下世界节点

## 核心符号
- `WorldSceneState` (`WorldSceneState.cs:10`) — `Battle=0`（P1）、`Camp=1`（P2）、`Settings=2`（P3），语义命名取代散落的 `SetActive`。
- `WorldSceneStateMap.FromPage(int)` (`WorldSceneState.cs:20`) — 页号 → 世界状态；越界落到 `Battle`，与 pager 钳制一致。
- `GameManager` (`GameManager.cs:27`) — `enum WorldState{P1,P2,P3}` (`:34`)、`[Serializable] WorldEntry{ state; root:GameObject; backgroundCamera; cameraBackground; fadeSeconds }` (`:43`)、`entries[]`/`initialState`/`pager`/`subscribeToPager`；`Current` (`:83`)、`ApplyPage(int)` (`:129`)、`ApplyState(WorldState,bool)` (`:139`) 幂等，空 `root` 跳过；`Configure(IReadOnlyList<WorldEntry>, PagePager)` (`:176`) 只写条目与 pager、清 `applied`。`OnEnable` 订阅 `PagePager.PageChanged` 对齐一次，`OnDisable`/`OnDestroy` 退订；不做淡入，`fadeSeconds` 仅为迁移字段。HEAD 场景**未**序列化 `GameManager`，`GameBootstrapper.EnsureWorldLayer()` (`GameBootstrapper.cs:393`) 在 `world` 为空时建非可见 `WorldLayer` 宿主并 `AddComponent<GameManager>()` (`:417`) 后注入三条 `WorldEntry`。
- `WorldScenePresenter` (`WorldScenePresenter.cs:22`，已 `[System.Obsolete]`) — 旧表现器，不应再接线。
- `SpriteAspectFitter` (`SpriteAspectFitter.cs:21`) — `MeshRenderer` 依赖；`Fit()` (`:48`) 只写 `transform.localScale.x/y`，`ComputeScale(float,float,Vector3)` (`:74`) 纯函数。HEAD 有源码，但 HEAD 场景没有该组件的接线；`Sprite3D.shader` 的 `_AspectMode` 默认 `0`（Stretch，`Sprite3D.shader:29`），非方形贴图靠几何缩放而不是 UV 拉伸。
- `BattleStageView` (`BattleStageView.cs:31`) — `MaxSlots = 3` (`:34`)；`MonsterSlot` 槽位 i == 房间内下标 i，`BarView` 五层引用；`Consume(IReadOnlyList<CombatEvent>)` (`:252`) 是一次性动画唯一来源：`HeroAttacked` 分支 `ShowDamageFloat` (`:501`)、`EnemyKilled` 分支 `ShowDropFloat` (`:517`)（经 `BindFloatingText` (`:232`) 注入跳字，见 ui/floating-text.md）；`Apply(in P1View.P1Snapshot)` (`:314`) 只做首帧/重连对齐，`ValidateSlots()` (`:316`) 缺引用 LogError 跳过。`autoLayout` 默认 false (`:100`)，场景摆放决定位置；`barBelowBody` (`:101`，负值=脚下) 仅在 `autoLayout==true` 时排布。怪物外观/帧动画由 `monsterAppearances`/`monsterSeed` (`:131`/`:134`) 与 `BindMonsterPool` (`:207`)、`BindSlotAppearance` (`:428`) 驱动；`PlayDrink()` (`:870`) 由 `PotionUsed` 事件触发。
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
- 三个槽位与 `heroBar` 已在场景接线（`ExpeditionPreview.unity:1940`–`:1991`，root/body/animator 与 fill/fillRect 均非 0，已与源码核对）；PlayMode 的 `IsKnownWiringGap` 白名单已删除，不要再按「未接线」处理。
- `BattlePlaceholder.mat` 已删除（`3a96ffe`）：零引用（文本 GUID、`GetDependencies` 反查、资产名三重扫描均为 0 使用者），不要按旧审计结论恢复它；其 shader GUID 是 URP 包内 `Unlit.shader`，不是悬挂引用。
- **槽位语义是硬约束**：槽位 i 恒为房间内绝对下标 i（每房最多 3 只，与 3 个场景占位 1:1），`HeroAttacked.TargetIndex` 直接就是槽位号；改房间怪物数上限必须同步 `BattleStageView.MaxSlots` 与场景占位。
- 一次性表现（Attack/Hit/闪白/死亡移除/血条变化）只来自 `Consume(events)`；`Apply(snapshot)` 只做对齐，不可混用为 diff 猜事件（历史缺陷：Hit 打在新目标上）。
- 引用缺失时 LogError 并跳过，绝不运行时建对象（rules/no-runtime-construction.md）；曾存在的 `EnsureBattleStage()` 已删除。
- `SpriteAspectFitter` 运行期在 `Fit()` 后手改 `localScale` 会被下一次 `Fit()` 覆盖；`OnValidate` 只存在于 Editor，先判 `gameObject.scene.IsValid()`。
- 世界层 `Player` 的贴图是静态单帧 GIF，帧动画靠 `SpriteFrameAnimator` 运行时用 MPB 覆盖 `_MainTex` + `_MainTex_ST`，材质资产本身仍指向 GIF。
- `Sprite3D.shader` 的 `ShadowCaster` 写死 `Cull Off`，单面 Plane 才会在点光/聚光背面视角投影；改回 `Cull [_Cull]` 会让点光/聚光阴影消失。主 pass 仍是 `Cull [_Cull]`。
- `IconLit3D.shader`（保留 `_BackfaceFlip` / `IS_FRONT_VFACE`，`IconLit3D.shader:30`/`:192`）在 HEAD 的场景与预制体中零引用；`IconLit3D.mat` 的 `m_Shader` 已指向 `Expedition/Sprite3D`（`IconLit3D.mat:11`，guid `f56a6d9b…`）。世界精灵实际用的是 `Expedition/Sprite3DOutline`（guid `69508d3d…`），不是 `Sprite3D`。
- `Sprite3D.shader` 的 `_AspectMode` 默认 `0`（Stretch，`:29`）、`_Cull` 默认 2（`:77`）、`_FlipV` 默认 1（`:35`）；HEAD 的 `Sprite3D.mat` 已删除，不要按旧材质键推断运行时值。
- 场景节点实际名是 `Enemy1` / `Enemy1 (1)` / `Enemy1 (2)`（不是 `Enemy2`/`Enemy3`）；三只怪的材质在 HEAD 已拆为 `Enemy1.mat`/`Enemy2.mat`/`Enemy3.mat`（均已提交，shader 均 `Expedition/Sprite3DOutline`，`Enemy1.mat:24`），`Enemy.mat` 已在本次提交中删除。Player 用 `PlayerOutline.mat`（同 shader，`PlayerOutline.mat:24`），均位于 layer 6 `WaterReflectable`。怪物血条的半透明底/淡出需另建材质或改用 UI `Image`。
- 怪物条兄弟顺序 `Bg, Fill, Trail` 是硬约束：`SetGapFill`(`:779`) 让 Trail 只覆盖 `[fill,1]` 缺口，要求 Trail 渲染在 Fill 之后；若移到 Fill 之前会被盖住「消失」。
- 双面掉落 shader `Expedition/IconLit3DDoubleSided`（HEAD 已提交，4 个 Pass 全 `Cull Off`：`IconLit3DDoubleSided.shader:91,279,353,402`；`frontSign` 在 `:189`）配套 `DropDownDoubleSided.mat`（guid `b7a84b7…`）。但 `DropDown.prefab:69` 仍用 `DropDown.mat`（guid `777e4f39…`），未换成双面材质；`_MainTex` 运行时靠 MPB 覆盖。
- `Sprite3D.shader` / `Sprite3DOutline.shader` 已删 `_BackfaceFlip`，默认 `_Cull=2`(Cull Back)、`_FlipV=1`，各 pass 共用 `ResolveSpriteUV`；`ShadowCaster` 写死 `Cull Off` 让点光/聚光可投影。两个 shader 另有 `WaterMirror` pass（`ExpeditionMirror`，硬编码 `Cull Off`，见 rendering/water-reflection.md）。

## Links
- Parent: INDEX.md
