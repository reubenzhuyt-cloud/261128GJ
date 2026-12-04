# Frame Animation (Sprite3D)

> last-verified: c3cfc57 @ 2026-12-04

## 职责范围
用纯 C# 轮询把逐帧图集播成世界层精灵动画，不依赖 `Animator`/`AnimationClip`/`.controller`。负责：动画 Library/Clip ScriptableObject 资产、帧矩形 → `_MainTex_ST`、玩家状态机与播放解耦。不负责：世界根激活切换（见 ui/world.md）、材质持久化修改（运行时只走 MPB）、`.aseprite`/PNG 导入设置。几何补偿（`alignGeometry`/`CacheGeometry`/`ApplyGeometry` 与 `SpriteFrameMath.ComputeTrimOffset` 等）已随预导出等宽 PNG 删除。

## 关键路径
- `261128GJ/Assets/Scripts/UI/World/SpriteFrameMath.cs` — 纯静态 UV 数学
- `261128GJ/Assets/Scripts/UI/World/SpriteAnimationClip.cs`、`SpriteAnimationLibrary.cs` — 动画数据资产
- `261128GJ/Assets/Scripts/UI/World/SpriteFrameAnimator.cs` — `MonoBehaviour`，`Update` 轮询 + MPB 写 `_MainTex`/`_MainTex_ST`；`OnValidate` 先 `RepairSettings()` 再判 `scene.IsValid()`
- `261128GJ/Assets/Scripts/UI/World/PlayerAnimationState.cs`、`PlayerAnimationStateMachine.cs` — Idle/Walk/Attack/Hit/`Drink` 状态机
- `261128GJ/Assets/Scripts/UI/World/MonsterPoolMath.cs`、`MonsterAppearanceList.cs` — 怪物外观池与库（本轮新增）
- `261128GJ/Assets/Data/Animations/Monsters/MonsterAppearanceList.asset`、`261128GJ/Assets/Editor/MonsterAnimationSetup.cs` — 15 个怪物 clip + 1 个喝药 clip 的生成结果与幂等菜单 `Expedition/Assets/配置怪物与喝药动画` (`MonsterAnimationSetup.cs:73`)
- `261128GJ/Assets/Editor/SpriteFrameAnimatorEditor.cs` — `CustomEditor`，支持按网格/按 Aseprite 填充 Clip 帧
- `261128GJ/Assets/Shaders/Sprite3D.shader` — `ResolveSpriteUV` 帧内局部翻转链（`_FlipU`/`_FlipV`）
- `261128GJ/Assets/Data/Animations/` — 15 个怪物 Clip、1 个喝药 Clip 与 `PlayerAnimationLibrary.asset`（HEAD 已提交）
- `261128GJ/Assets/Tests/EditMode/SpriteFrameAnimatorTests.cs` — 纯函数与资产断言

## 核心符号
- `SpriteFrameMath` (`SpriteFrameMath.cs:19`) — 全 `public static` 无副作用；`ComputeUvRect(Rect, Vector2)` (`:36`) 产 `(tilingX,tilingY,offsetX,offsetY)` 直接喂 `_MainTex_ST`；`TryParseFrameIndex` (`:52`)/`SortCompare` (`:79`) 帧号解析排序。几何补偿函数已删除。
- `SpriteAnimationClip` (`SpriteAnimationClip.cs:15`) — `id`/`frames`/`fps=10`/`loop`/`frameDurations` (`:18`–`:30`)；`FrameCount` (`:33`)、`DurationOf` (`:36`)、`TotalDuration` (`:51`)、`FallbackFrameDuration` (`:67`)、`Validate()` (`:84`) 自愈。
- `SpriteAnimationLibrary` (`SpriteAnimationLibrary.cs:11`) — `clips`/`defaultClipId` (`:14`/`:17`)、`ClipIds` (`:20`)、`Find(string)` (`:58`)、`RemoveNullEntries()` (`:83`)，`OnValidate` (`:77`) 剔 null。
- `SpriteFrameAnimator` (`SpriteFrameAnimator.cs:28`) — 序列化字段 `library` (`:39`)/`defaultClipId`；`SetLibrary(SpriteAnimationLibrary)` (`:107`) 只换库并重置播放，不动 transform，不建对象；`Play(string,bool)` (`:144`)、`PlayOnce` (`:156`)、`Tick(float)` (`:202`)、`CurrentClipId` (`:88`)、`Library` (`:97`)、`RepairSettings()` (`:322`)、`OnValidate` (`:320`，先 `RepairSettings()` 再判 `scene.IsValid()`)。同名正在播则幂等。
- `PlayerAnimationState` — `Idle`/`Walk`/`Attack`/`Hit`/`Drink` (`PlayerAnimationState.cs:15`)；`PlayerAnimationStateMachine` (`PlayerAnimationStateMachine.cs:23`) — `StateBinding{state,clipId,loop,nextWhenFinished}` (`:26`)、`Request` (`:69`)/`Force` (`:82`)、`Current` (`:61`)、`StateChanged` (`:58`)；只调 `animator.Play(clipId)`，不碰材质。场景状态机已含 5 条 binding，`Drink` → `drink` 已接 (`ExpeditionPreview.unity:5565`，已与源码核对)。
- `MonsterPoolMath.Pick(typeCount, slots, seed)` (`MonsterPoolMath.cs:29`) — 部分 Fisher-Yates + xorshift32，同种子可复现、下标不重复，非法参数返回空；`MonsterAppearanceList.TryGetLibrary` (`:62`)/`IdAt` (`:91`) 按压缩后下标取值，id 与 `ExpeditionRules.json` 的 `enemyPools` 对齐。`BattleStageView.BindMonsterPool` (`BattleStageView.cs:207`) 在 `RunStarted` 抽 3 个外观并记 `GameLog.Combat`；`PlayDrink()` (`BattleStageView.cs:870`) 挂 `PotionUsed`。
- `ResolveSpriteUV(float2)` (`Sprite3D.shader`) — 唯一 UV 链，四个 pass 共用：`_MainTex_ST` 定位 → 帧内局部 `1-x`/`1-y` → `ApplyAspect`；`_FlipU`/`_FlipV` 是帧内局部翻转，不是整 UV 空间镜像。

## 依赖关系
- 上游: UnityEngine（`MonoBehaviour`/`MaterialPropertyBlock`/`Sprite`）、`Expedition.Editor`（编辑器工具与测试）、ui/world.md（挂在世界层 `Player` 上）。
- 下游: ui/world.md（`BattleStageView` 经 `SpriteFrameAnimator.PlayOnce` 播被击动画）、tests/editmode.md。

## 数据与配置
- 动画数据改为 Library/Clip `.asset`（`261128GJ/Assets/Data/Animations/`），不再序列化在 `SpriteFrameAnimator.animations[]`；`SpriteAnimationData.cs` 已删除。
- 场景 `SpriteFrameAnimator` 需绑定 `library`/`defaultClipId`；`PlayerAnimationStateMachine` 的 binding 已为 5 条（idle/walk/attack/hit/`Drink` → `drink`，`ExpeditionPreview.unity:5565`）；三个怪物槽位的 `animator` 字段均非 0 (`ExpeditionPreview.unity:1943`/`:1955`/`:1967`)，`GameBootstrapper.monsterAppearancePool` 指向 `MonsterAppearanceList.asset` (`:17169`，guid `9fe2df12…`)。以上均已与源码核对，`c3cfc57` 已提交。
- 三个图集在 `261128GJ/Assets/Textures/主角动作/` 下；帧源已换成预导出 256×256 等宽 PNG，几何补偿成为恒等变换故删除。

## 已知约束 / 坑
- **一个动画 = 一张图集贴图 + N 个裁切 Sprite 子资产**，只换 `_MainTex` 不会切帧，必须同时写 `_MainTex_ST`；帧矩形逐帧变化，靠 `ComputeUvRect` 归一化。
- `_FlipU`/`_FlipV` 必须是帧内局部镜像，否则配合 `_MainTex_ST` 会取到对称的另一帧；它们是 float 属性不是 keyword，材质里残留的 `_FLIPV_ON`/`_BACKFACEFLIP_ON` 是脏数据。
- 帧动画材质必须 `_AspectMode = 0`（Stretch）：`ApplyAspect` 在翻转之后执行且用整图 TexelSize 做 Fit/Cover 重映射，会与图集帧定位冲突。
- MPB 写 `_MainTex_ST` 依赖「MPB 让该 renderer 退出 SRP Batcher」；若将来 URP 把它挪进 instancing buffer，动画会静默失效（只剩第 0 帧），代码无运行时探测。
- `RepairSettings` 只在值非法时改写，合法非默认值不会被 `OnValidate` 冲回；`OnValidate` 先 `RepairSettings()` 再判 `scene.IsValid()`，改动时不要只挪一半。
- 材质资产本身仍指向静态 GIF（`Player_p1.mat`/`Player.mat`），运行时由 MPB 覆盖成图集帧；只想换贴图不切帧会得到静止 GIF 首帧。
- `Sprite3D.mat` 已在 HEAD 删除；材质基准见 `Player.mat`/`PlayerOutline.mat`，shader 默认 `_AspectMode=0`(Stretch, `Sprite3D.shader:29`)、`_FlipV=1`。镜像 pass 的关键字必须与 ForwardLit 一致，否则 MPB 帧动画在倒影里失效。
- `SpriteFrameAnimator` 的旧 `animations`/`defaultAnimation` 字段已不存在，场景里旧绑定会丢；改动前确认场景已重绑 `library`。

## Links
- Parent: INDEX.md
