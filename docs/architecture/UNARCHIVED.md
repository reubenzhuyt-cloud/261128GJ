# UNARCHIVED

> 本文件只暂存「待归档」的架构变更 delta。archivist 归档后必须删除对应条目。
> 不要在这里堆积历史记录——历史应已并入 `INDEX.md` / 模块文档。
>
> 追加 delta 的格式见 `AGENTS.md` 的 `## 架构文档维护格式约定`。
> 2026-12-03 归档核对：代码侧可核实的 delta 已并入相应叶子文档（战斗事件流 → gameplay/combat-events.md；分类日志 → data/game-log.md；场景占位战斗表现与血条纯函数 → ui/world.md；关卡进度块与 StageBar 文案 → ui/p1-expedition.md；Library/Clip 帧动画与玩家状态机 → ui/world-frame-animation.md；组合根新序列化字段与事件消费 → bootstrap/composition-root.md；运行时构造禁令与判例 → rules/no-runtime-construction.md；Sum 模型/比率减伤/只读属性 → gameplay/run-simulation.md；expeditionCount/DeleteAll/确定性重播种 → core/domain-types.md 与 gameplay/profile-store.md；测试 asmdef 引用 → tests/editmode.md 与 repo/asmdefs.md）。下列条目仍依赖工作区未提交的场景/材质/Shader/PagePager/SpriteAspectFitter 改动，无法与已提交快照逐行区分，按约定保留。

## Delta: 世界精灵恢复渲染 + 图标批量转为 Sprite + P2/P3 取消整页背景

- Task/source: 交接稿 Part A–D（世界层不可见 / 图标导入类型错误 / 页面整页背景挡住世界）
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`, `261128GJ/Assets/Textures/Icon/**/*.png.meta`
- Change: `ExpeditionPreview` 场景内 `/Background Camera` 改为 cullingMask=Everything、clearFlags=SolidColor、背景 `#F4EFE3`、position `(0,0,-10)`、tag=MainCamera；`/Game` 归零，`/Game/Battle` localPosition `(0,0,0)`、localScale `0.78125`，SpriteRenderer 改用 `Assets/Textures/Icon/4.1_消耗品/生命泉.png`（guid `3be70a7cb5846eb4aaede49207185739`）。`Assets/Textures/Icon` 下 66 张 PNG 的 importer 就地改为 Sprite/Single/PPU100/alphaIsTransparency/Bilinear/Clamp/无 mipmap，GUID 全部保留。P2、P3 页根 `Image` 置 `enabled=false`（组件保留），内容区 alpha 设 0.82。
- Verification: 编辑器读回 camera 设置与 bounds；Play Mode 截图 `docs/evidence/ui/{p1-world-sprite,p2-nobg,p3-nobg}.png` 确认精灵可见、P2/P3 无整页底色；图标 66/66 转为 Sprite。
- 保留原因: 完全落在未提交的 `ExpeditionPreview.unity`，场景侧接线无法与已提交快照区分；代码侧事实（Icon 66 张 Sprite、P2/P3 页根背景）已并入 `ui/visuals.md` 与 `ui/world.md`。
- Blocked: 待 `261128GJ/Assets/Scenes/ExpeditionPreview.unity` 提交后归档（该文件仍为 `M`）。
## Delta: 物品详情「检视」——IconCamera RenderTexture + 拖拽转动

- Task/source: 人类需求「物品详情立绘用专用 IconCamera 渲染到 RenderTexture，并可在立绘区拖动轻微转动」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `ItemDetailSheet.cs`, `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`
- Change: `IconInspector` 实现拖拽接口，旋转序列化 `iconPivot`（不是相机），直接写 `localRotation` 不走 IUiTween；`SoftClamp` 30°/45° 软钳制，跟手非 1:1；`iconPivot` 未接线时自禁用。`ItemDetailSheet` 经 `SetIcon` 交大图给渲染器，有图标启用 `artTexture`。代码侧已并入 `ui/sheets.md`（场景实际 IconCamera 为透视，已按源码修正）。
- Verification: recompile 0 error / 0 warning，IconInspectorTests 9/9；PlayMode 未跑。
- 保留原因: 场景接线依赖未提交改动。
- Blocked: 待 `ExpeditionPreview.unity` 的 IconCamera/IconPivot/ArtImage 接线提交后归档。

## Delta: P1 战斗区分支彻底移除（残留预制体）

- Task/source: 战斗区分支已删除后的人工审计
- Affected paths: `261128GJ/Assets/Prefabs/UI/FloatingText.prefab`, `261128GJ/Assets/Materials/IconLit3D.mat`（疑似）
- Change: `FloatingText.prefab` 仍在磁盘与 git 中，但其根组件 `FloatingTextView` 已随战斗区分支删除，属悬浮脚本预制体；`HeroUnit.prefab`/`MobUnit.prefab` 已不存在。尚未删除、尚未核实 `IconLit3D.mat`。
- Verification: 未验证；`git ls-files` 仍列出 `FloatingText.prefab`。
- 保留原因: 涉及资源删除，需人工决定；`ui/prefabs.md` 已写清单为 11 个。
- Blocked: 待人工决定删除 `FloatingText.prefab` 并提交后归档。

## Delta: IconInspector 松手归正改为 0.5s 弹性缓动

- Task/source: 交接稿「RT 检视视图松手回正从硬切改为弹性回正（0.5s 内到位）」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `261128GJ/Assets/Tests/EditMode/IconInspectorTests.cs`
- Change: `OnEndDrag` 改为 `BeginReturn()`；`Tick(float)` 在 `returning` 时走 `TickReturn`，按 `EaseOutBack`（过冲系数 0.85）插值，取 `Mathf.LerpUnclamped` 保留过冲，绕开 `SoftClamp`；累加时间到 `returnDuration` 时精确赋回 rest。新增 `returnDuration`（默认 0.5f，clamp `[0.01,0.5]`）、只读 `IsReturning`/`ReturnDuration`，`OnBeginDrag`/`OnDrag`/`DragBy` 调 `CancelReturn()`。
- Verification: 镜像工程 EditMode 16/16、全量 98/98 通过。
- 保留原因: 原文与已提交版本无法逐行区分；正文 0.5s `EaseOutBack` 已并入 `ui/sheets.md`，`returnDuration`/`IsReturning` 已在 HEAD。
- Blocked: 仅因原文无法与已提交版本逐行区分而保留（代码侧事实已归档）。

## Delta: 3D 图标光照管线（IconLit3D）场景接线

- Task/source: 交接稿「物品图标用 3D 光照渲染，而不是平面 Sprite」
- Affected paths: `261128GJ/Assets/Materials/IconLit3D.mat`, `261128GJ/Assets/Shaders/IconLit3D.shader`, `261128GJ/Assets/Meshes/IconQuad.asset`, `261128GJ/Assets/Textures/Utility/MaskWhite.png`, `261128GJ/Assets/Scenes/ExpeditionPreview.unity`
- Change: 新增 lit 3D 图标着色器、四边形网格与遮罩贴图（提交 `8de0b93`）；场景侧接线与旋转主体仍在并行编辑（工作区未提交）。
- Verification: 截图 `docs/evidence/ui/icon3d-*.png`；无测试结论。
- 保留原因: 全部依赖工作区未提交的场景改动，属在途工作。
- Blocked: 待 `ExpeditionPreview.unity` 的场景接线提交后归档（shader/网格/材质已在 `8de0b93`）。

## Delta: 3D 检视换图走 MPB + 展示底板稀有度着色 + 新增 Expedition/SpriteLit2D

- Task/source: 人类需求「修复 3D 检视贴图不切换 / 展示底板按稀有度着色 / 新增同款受光 2D Sprite shader」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/IconInspector.cs`, `ItemDetailSheet.cs`, `IconInspectorTests.cs`, `261128GJ/Assets/Shaders/SpriteLit2D.shader`, `261128GJ/Assets/Materials/SpriteLit2D.mat`
- Change: `iconRenderer` 放宽为 `Renderer`；解析顺序 SpriteRenderer → MeshRenderer；`SetIcon` 对 MeshRenderer 用 MPB 写 `_MainTex`（禁 `renderer.material`），null 写透明纹理。`ItemDetailSheet.ShowPlaneColorFor` 经 MPB 写 `_BaseColor`。新增 `SpriteLit2D.shader`。代码侧已并入 `ui/sheets.md`。
- Verification: 镜像 EditMode 101/101，两个 shader 无错误、两 pass 均出图。
- 保留原因: 场景 `/inspector/ShowPlane` 接线未提交。
- Blocked: 待 `ExpeditionPreview.unity` 接线提交后归档。

## Delta: 世界层改用 GameManager（enum 状态机 + entry 表），WorldScenePresenter 废弃

- Task/source: 交接要求「新建 GameManager 用纯 enum 状态机 + entry 表管理世界层渲染内容激活切换」
- Affected paths: `261128GJ/Assets/Scripts/UI/World/GameManager.cs`（新增）, `WorldScenePresenter.cs`（加 `[Obsolete]`）, `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs`, `261128GJ/Assets/Tests/EditMode/GameManagerTests.cs`（新增）
- Change: 新增 `GameManager`：`WorldState{P1,P2,P3}`、`WorldEntry`、`ApplyPage` 经 `WorldSceneStateMap.FromPage` 翻译、`ApplyState` 幂等、空 root 跳过；`OnEnable` 订阅 `PagePager.PageChanged`；不做淡入（IUiTween 入口不接受世界根 Transform，§5 禁止绕过门面调 XTween）。`WorldScenePresenter` 加 `[Obsolete]`；`GameBootstrapper.world` 类型改为 `GameManager`。
- Verification: 镜像工程 EditMode 107/107，单跑 GameManagerTests 6/6。
- 保留原因: 场景 `GameManager` 宿主接线依赖未提交的 `ExpeditionPreview.unity`；代码侧已并入 `ui/world.md`。
- Blocked: 待场景 `GameManager` 宿主接线提交后归档。

## Delta: IconLit3D 背面 UV 镜像修复 + 新建 Expedition/Sprite3D + 材质重命名

- Task/source: 交接需求「修 IconLit3D 贴图左右镜像 / 新建 3D 立牌 shader / 预留金属度粗糙度贴图槽位」
- Affected paths: `261128GJ/Assets/Shaders/IconLit3D.shader`, `Sprite3D.shader`, `261128GJ/Assets/Materials/Sprite3D.mat`, `docs/evidence/ui/sprite3d-*.png`
- Change: `IconLit3D` 新增 `_BackfaceFlip`/`IS_FRONT_VFACE` UV 翻转；`Sprite3D` 新建 URP PBR 立牌，逐光累加拆开直接/间接光，切线缺失用导数重建 TBN；`IconLit3D 1.mat` → `Sprite3D.mat`（GUID 保留），`_ReliefStrength` 改 0。
- Verification: shader 无错误；镜像渲染镜像修复 PASS、光照 EFFECTIVE；EditMode 107/107。
- 保留原因: 工作区 shader/材质已被后续改动覆盖，无法按原文归档。
- Blocked: 待 `IconLit3D.shader`/`Sprite3D.mat` 提交后归档。

## Delta: PagePager 手势改每帧轮询 + 轴分流（横向翻页 / 纵向让 ScrollRect）

- Task/source: 用户要求「整块屏幕任意位置都能左右翻页」，修正「命中 ScrollRect 就无条件让路」缺陷
- Affected paths: `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`, `261128GJ/Assets/Tests/EditMode/ExpeditionPagerGestureTests.cs`
- Change: 手势入口由事件改为 `Update` 每帧轮询（`PollPointer` → Touchscreen/Mouse），状态机 `GesturePhase{Idle,Pending,LockedHorizontal,LockedVertical}`；判归属/判轴/决策拆成纯函数 `ResolveOwner`/`LockAxis`/`DecideGesture`；`ApplyTransitionVisuals` 加不变式守卫；保留 `GoTo`/`CurrentPage` 等语义；`ResetGesture` 刻意不清按下边沿标志以避免每帧重新起手。
- Verification: Roslyn 类型检查 EXIT=0；测试由 12 条增至 25 条（工作区现为 35 条），未跑 Test Runner。
- 保留原因: `PollPointer` 等只在工作区，HEAD 仍是事件式；原文「25 条」已被后续 delta 覆盖。
- Blocked: 待 `PagePager.cs` 与 `ExpeditionPagerGestureTests.cs` 提交后归档（两者均为 `M`）。

## Delta: Sprite3D 删除背面翻转 + 默认 Cull Back + 新增 _FlipV

- Task/source: 用户要求「只从法线方向看，不需要背面支持」；反馈 `Sprite3D` 贴图上下反
- Affected paths: `261128GJ/Assets/Shaders/Sprite3D.shader`, `261128GJ/Assets/Materials/Sprite3D.mat`
- Change: 删除 `_BackfaceFlip`/`FragInput`/`ApplyBackfaceFlipUV`/双面光照补偿；`_Cull` 默认 0 → 2；新增 `[Toggle] _FlipV`（默认 1），UV 链 `TRANSFORM_TEX` → 翻 V → `ApplyAspect`。材质补 `_FlipV: 1`。
- Verification: 镜像工程实测 shader 无错误、toggle 生效、Cull Back 生效；相邻像素差 0.0198 高于 0.01 目标（基线同样偏高，属图集内容）。
- 保留原因: 工作区 `Sprite3D.mat` 当前 `_FlipV: 0`、`_Cull: 2`，与原文默认值不一致；HEAD shader 仍是带 `_BackfaceFlip` 的旧版。
- Blocked: 待 `Sprite3D.shader`/`Sprite3D.mat` 提交后归档。

## Delta: PagePager 修竖直让路阻断 P2/P3 滚动 + 判轴门槛上调到 12px

- Task/source: 用户实测「改造后 P2 上下滑动被莫名阻断」
- Affected paths: `261128GJ/Assets/Scripts/UI/Navigation/PagePager.cs`, `ExpeditionPagerGestureTests.cs`
- Change: 根因是判轴门槛等于起手阈值（8px）；新增 `Tuning.AxisLockDistance = 12f`；竖直让路改零侵入 `HandOff()`（只退 phase 到 Idle 并抑制重武装）；`ApplyTransitionVisuals` 加 `appliedVisuals` 缓存，值一致时不写任何 CanvasGroup 属性；修 `settled` 判据为 `!inFlight && t <= 0f`。
- Verification: 镜像工程 EditMode 126/126；新增两条手势用例；场景 ScrollRect 配置实测正常。
- 保留原因: `AxisLockDistance` 只在工作区，HEAD 无。
- Blocked: 待 `PagePager.cs` 与测试提交后归档。

## Delta: 非方形贴图改走几何缩放（新增 SpriteAspectFitter），Sprite3D 默认 Stretch

- Task/source: 用户要求「将 sprite3D 的几何宽高比改为几何宽高比缩放，按源图为 1」
- Affected paths: `261128GJ/Assets/Scripts/UI/World/SpriteAspectFitter.cs`（新增）, `SpriteAspectFitterTests.cs`（新增）, `261128GJ/Assets/Shaders/Sprite3D.shader`, `261128GJ/Assets/Materials/Sprite3D.mat`
- Change: 新增 `SpriteAspectFitter`：源图高度归一化，宽度取 `texAspect * normalizedHeight`，只写 `localScale.x/y`；贴图来源优先 `texture` 字段，为空取 `sharedMaterial.GetTexture`；`applyToLocalScale == false` 直接跳过。`Sprite3D.shader` 的 `_AspectMode` 默认 1→0（Stretch）。
- Verification: Roslyn 类型检查 EXIT=0；新增 5 条 EditMode 用例；未跑 Test Runner。
- 保留原因: `SpriteAspectFitter.cs`/测试在工作区为未跟踪文件，HEAD 完全没有。
- Blocked: 待这些文件与 shader/材质提交后归档。

## Delta: Sprite3D 抽公共 UV 链（ShadowCaster 等辅助 pass 与主 pass 一致）

- Task/source: 用户反馈「_FlipV 翻转后图片翻了、阴影轮廓没翻」
- Affected paths: `261128GJ/Assets/Shaders/Sprite3D.shader`
- Change: `ResolveSpriteUV` 统一 `_MainTex_ST` → `_FlipV` 翻 V → `ApplyAspect`；四 pass 共用；alpha clip 统一含 `_BaseColor.a`/mask；`_ShadowCutoff` 标 `[Deprecated]`。
- Verification: 静态自检 + CPU 数学推演（非渲染实测）。
- 保留原因: 技术内容已落 HEAD（`837982a`），事实已并入 `ui/world-frame-animation.md`，留待人工确认删除。
- Blocked: 仅因原文标注「留待人工确认」而保留；代码侧事实已归档。

## Delta: 弹层打开时 PagePager 完全屏蔽手势（SheetBase.OpenChanged + 计数式屏蔽）

- Task/source: 用户原话「layout 出来时屏蔽手势」
- Affected paths: `261128GJ/Assets/Scripts/UI/Sheets/SheetBase.cs`, `PagePager.cs`, `ExpeditionPagerGestureTests.cs`
- Change: `SheetBase` 新增 `OpenChanged` 事件，Show/Hide 四处统一经 `NotifyClosed()` 发 false。`PagePager` 新增 `blockingSheets` 序列化字段，`SetGestureBlocked` 计数式屏蔽，`Update`/`StepPointer`/`OnBeginDrag` 屏蔽守卫。
- Verification: 离线 csproj 编译 0 警告 0 错误；新增 4 条 EditMode 用例；未跑 Unity。
- 保留原因: `OpenChanged`/`blockingSheets` 只在工作区，HEAD 无；场景接线亦未提交。
- Blocked: 待相关文件提交且场景接线完成后归档。

## Delta: Sprite3D 的 ShadowCaster 恢复 Cull Off（点光 / 聚光重新可投影）

- Task/source: 用户报「点光 / 聚光不投射阴影，只有方向光能投」
- Affected paths: `261128GJ/Assets/Shaders/Sprite3D.shader`
- Change: `ShadowCaster` 的 `Cull [_Cull]` 改回 `Cull Off`。材质 `_Cull: 2` 会让单面 Plane 在光源位于背面时被剔除。主 pass 仍 `Cull [_Cull]`。
- Verification: 未跑 Unity（避免抢锁）；静态自检 + `dxc` 编译顶点数学 EXITCODE=0。
- 保留原因: 材质侧 `Sprite3D.mat` 在工作区被删除；shader 侧 HEAD 本就是 `Cull Off`，原文「HEAD 即 Cull Off」成立，事实已并入 `ui/world.md`。
- Blocked: 待 `Sprite3D.shader`/`Sprite3D.mat` 提交后归档。

## Delta: Sprite3DOutline 独立描边 shader + PlayerOutline 材质（向内 1px 黑边）

- Task/source: 用户任务 — Sprite3D 被 7 个材质共用，复制专用副本做描边
- Affected paths: `261128GJ/Assets/Shaders/Sprite3DOutline.shader`, `261128GJ/Assets/Materials/PlayerOutline.mat`, `docs/evidence/ui/sprite3d-outline-*.png`
- Change: `Sprite3D.shader` 复制为 `Sprite3DOutline.shader`，新增描边属性/函数，共用 `_Cutoff`，抬 `drawAlpha` 在 clip 前；辅助 pass 未加描边。`Sprite3D.shader` 已回退 HEAD。
- Verification: 未跑 Unity；`fxc` 编译通过、离线复刻 shader 数学白边 963 → 0。
- 保留原因: `PlayerOutline.mat` 未接到场景（改动未提交）；待场景接线与材质提交后归档。

## Delta: 战斗表现改为《歧路旅人》式（单目标 / 无受击动画 / 脚下怪物条 / 固定 HUD 主角条）+ P0 怪物不可见定性

- Task/source: 用户任务「不要受击动画了 / 角色血条不见了 / 右侧怪物奇怪 / 每次只击打一只，参考歧路旅人」+ unitymaster 运行时实测（主角条被 P1 背包面板遮挡、三只怪运行时不存在、Enemy.mat 是物品图标、三只怪 z 不共线）
- Affected paths: `261128GJ/Assets/Scripts/UI/World/BattleStageView.cs`、`261128GJ/Assets/Scripts/UI/World/HpBarMath.cs`、`261128GJ/Assets/Scripts/UI/P1/StageProgressState.cs`、`261128GJ/Assets/Scripts/UI/P1/StageProgressView.cs`、`261128GJ/Assets/Scripts/UI/Common/UiTheme.cs`、`261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs`、`261128GJ/Assets/Editor/UiScreenshotRunner.cs`、`261128GJ/Assets/Tests/EditMode/{CombatEventStreamTests,HpBarMathTests,StageProgressViewTests}.cs`
- Change:
  - **P0 定性（非 bug）**：`Apply()` 隐藏槽位的唯一判定是 `running = snapshot.Running && !snapshot.AtGate`（`BattleStageView.cs:233`）。实测日志 `APPLY atGate=True running=True enemyCount=1 enemyIndex=0 heroHp=974/1040 room=4/5 → visibleCount=0 (在首领门后，本层怪物已清空)` 证明截图时刻首领已击败、停在门后等选择（同帧 `p1.png` 可见「继续深入」「撤离」按钮与 `SnapshotMapper.cs:57-58` 的条件 `run.atGate && !IsFormal` 完全吻合）。三个槽位隐藏是**正确行为**。新增 `ApplyReason(...)` / `HideReason(...)` 与逐槽位 `APPLY hide slot=N reason=...` 日志，使「为什么看不到怪」可直接从 Console 读出，不再需要靠截图推断。
  - **删受击动画**：移除怪物闪白（`FlashSlot`/`slotFlashUntil`/`flashColor`/`flashSeconds`）、主角 `PlayHit`/`Force(Hit)` 调用、`EnemyKilled` 的闪白等待。死亡流程改为「血条归零 + trail 残影停 `deathHoldSeconds`(0.5s) → `SetActive(false)`」。保留 `PlayAttack`（唯一角色动画）与血条 trail 残影（唯一受击反馈）。`PlayerAnimationStateMachine` 的 Hit clip 资产不删，只是不再被战斗驱动。
  - **删怪物变色**：`WriteBodyColor`/`ReadBodyColor`/`slotBaseColors`/`MaterialPropertyBlock` 对怪物 body 的写入全部删除；`MonsterSlot.body` 退化为纯引用（只用于缺引用校验）。因此不存在「MPB 改 _BaseColor 导致整体变暗」与「三只共用同一 sharedMaterial 互相影响」这两条风险。
  - **单目标严格化**：`ApplyEnemyHp(targetIndex, ...)` 只更新事件 `TargetIndex` 那一槽，其余槽位不动；`targetIndex` 恒等于快照/事件的 `EnemyIndex`。新增测试 `OneAttackProducesExactlyOneHeroAttackedEvent`、`FiveConsecutiveHitsOnlyAffectTheCurrentTargetSlot`、`NoHitAnimationEventsAfterRemovingHitPlayback`。
  - **怪物条 Octopath 化**：`BarView` 去掉 `flash`/`showLabel` 字段，`label` 保留但怪物侧强制 `SetActive(false)`（`BattleStageView.cs:358`），只留 `Background + Fill + Trail`；新增 `barBelowBody`（负值=脚下）替换原 `barAboveBody` 语义。
  - **主角条改固定 HUD**：代码侧已**零世界坐标写入**（grep `localPosition|position=|worldPosition|anchoredPosition|localScale|localRotation|.position` 全无匹配），宽度只由 `anchorMax.x`/`SetGapFill` 驱动；新增 `EnsureHeroBarVisible(bool)`：每次 `Apply` 显式 `SetActive(true)` + `CanvasGroup.alpha=1`，并在「代码要求可见但 `activeInHierarchy==false`」时打一次 `WarnAlways(Combat)`（防御「血条不见了」）。trail 改为 `SetGapFill`（只覆盖 `[fill,1]` 缺口区），因此与场景兄弟顺序无关、不会盖住绿色填充。
  - **结构化自检日志**：`LogState(...)` 每次有变化输出 `[Combat] state heroHp=… heroFill=… enemyIdx=… alive=… slots=[a,b,c] barFill=[x,y,z]`（同帧由 GameLog 节流合并）。
  - **进度块三态修正**：`StageProgressState.ColorRgba` 原实现对首领格无条件返回 `palette.boss`，把 `Active` 吞掉（截图里 `1-5` 呈琥珀）。改为按状态分派：`Active` 恒为绿、`Done` 才用金。新增 `UiTheme.StageActive/StageDone/StagePending` 令牌（`#3fd05a`/`#d8b866`/`#6b6154`），`StageProgressView` 默认色改引用令牌而不是硬编码；`LabelColorFor` 同步（末格进行中也绿）。`fontStyle` 加粗改为跟随 `activeIndex` 而不是固定末格。
  - **截图管线修复**：`UiScreenshotRunner.Capture` 原来用 `Find<Canvas>()`，场景新增 WorldSpace 的 `HeroBar` Canvas 后可能选错目标（曾把血条整条拍成整页 UI）。新增 `FindUiCanvas()` 只取非 WorldSpace 的根 Canvas；`CaptureWorld` 保持复制 `Camera.main` 参数 + `cullingMask=~0`。同时 `Capture` 期间临时关闭 `/Game` 世界根，避免 3D 物件混进 UI 截图（这正是 `p1.png` 孤立杂点的来源，实测杂点像素数已归零）。
- Verification: 镜像 `E:\TempUnityCheck\proj` + `tools/ui-check.ps1 -ProjectPath`（`Start-Process -PassThru` 轮询）：`compile` → `UI-CHECK COMPILE PASS` exit 0；`tests-editmode` → `UI-CHECK TESTS PASS passed=271 failed=0`（基线 197 / 上一轮 254，本轮新增单目标与 trail 可见性等断言）；`tests-playmode` → `UI-CHECK TESTS PASS passed=8 failed=0`；`capture` → `UI-CHECK PASS`，五张 PNG 全 ok。`p1.png` 孤立杂点：改动前该区域非背景像素 40+ 个（bbox x375..384 y792..798），改动后 `count=0`。主角条实测像素：`1000/1040`（96%）时 Fill 到 x≈236 为绿 `(111,148,93)`、其后 x238..246 为 trail 暖白 `(208,201,188)`，缺口可见。
- 已知约束 / 坑:
  - **主角条仍被 UI 遮挡**：unitymaster 实测它挂在 WorldSpace Canvas（sortingOrder 20），而 `/Game UI` 是 ScreenSpaceOverlay（`Loot` 覆盖 viewport 0→0.429，屏幕 y 0→1190），Overlay 永远画在 3D 之上，血条屏幕 y=956 被完全盖住。**代码侧无解**，必须把 HeroBar 迁到 UI Canvas；迁移清单见下。
  - `Enemy.mat._MainTex` 是 `史莱姆凝固脑块`（斜躺的物品图标），三只共用同一材质实例；这不是代码能修的内容，需 unitymaster 换 sprite 并拆材质。
  - 三只怪 z 值不共线（1.920 / 3.212 / 1.920）且 `Enemy1 (1)` y 差 0.105，成不了整齐一排，归场景侧。
  - 已下线的 `flash`/`showLabel` 字段在场景 YAML 里可能仍有残留键，Unity 会静默忽略，不影响运行。

## Delta: 修主角血条满格假象 + 单目标血条互不污染 + 自动排布恢复

- Task/source: unitymaster 迁移 HeroBar 到 UI Canvas 后报「Text=974/1040 但 Fill.anchorMax.x=1.0」，推测主角条走了「非目标满血」分支
- Affected paths: `261128GJ/Assets/Scripts/UI/World/BattleStageView.cs`、`261128GJ/Assets/Tests/EditMode/BattleStageViewTests.cs`（新增）
- Symbols: `BattleStageView.Apply`、`ApplySlotBar`、`ApplySlot`、`LayoutSlot`、`WriteHero`、`SelfCheckHeroFill`、`barBelowBody`
- Change:
  - **真正的缺陷不在主角条，在怪物槽位**：`Apply()` 原来把「当前目标的 `EnemyHp/EnemyMaxHp`」算出的 `ratio` 传给了**所有可见槽位**（`for` 循环里 `ratio` 循环外求值），于是三只怪一起按目标的血量画，看起来像多目标。改为 `float ratio = i == targetIndex ? targetRatio : 1f`：只有目标用快照比例，其余存活怪按满血显示（单目标可视化契约）。
  - 主角条本身路径无误，但补了**自检**：`SelfCheckHeroFill` 每次写完后比对 `fillRect.anchorMax.x` 与 `heroHp/heroMaxHp`，偏差 > 0.01 时打一次 `WarnAlways(Combat, "heroBar fill 与 ratio 不一致…")`；同时输出 `heroBar fill=… text=… ratio=…`。镜像实测：`heroBar fill=0.937 text=974/1040 ratio=0.937`，无 mismatch 告警。
  - `barBelowBody` 此前是**死字段**（重写时 `LayoutSlot` 被删掉）。恢复 `autoLayout == true` 时的自动排布：槽位横排 + 血条挂到 body 下方 `barBelowBody`（默认 `-0.28`，负值 = 脚下）；`autoLayout == false`（默认）时完全读取但不写任何 Transform。
  - 新增 `BattleStageViewTests`（11 项）：`HeroFillMatchesHpRatioAndText`（974/1040 → 0.9365 ±0.001 且 Text 一致）、`HeroFillStaysInSyncAcrossValues`（4 组参数化）、`HeroFillNotOverwrittenByMonsterSlots`（怪物满血分支不得污染主角条）、`OnlyTargetSlotDropsOthersKeepFull`、`NonTargetSlotsNeverInheritTargetRatio`、`TargetSwitchKeepsOtherSlotsAtFull`、`ApplyIsIdempotent`（连续 3 次无副作用）、`MonsterBarLabelIsAlwaysHidden`。
- Verification: 镜像 `E:\TempUnityCheck\proj` + `tools/ui-check.ps1 -ProjectPath`：`compile` → `UI-CHECK COMPILE PASS` exit 0；`tests-editmode` → `UI-CHECK TESTS PASS passed=282 failed=0`（上一轮 271，新增 11）；`tests-playmode` → `UI-CHECK TESTS PASS passed=8 failed=0`；`capture` → `UI-CHECK PASS`，五张 PNG 全 ok。`p1.png` 实测：`974/1040` 与条形同源，绿色在约 96% 处截止，右侧留有浅色残影；`p1-world.png` 血条亦在 UI 层可见。
- 已知约束 / 坑:
  - **怪物条兄弟顺序**：场景现为 `Bg, Fill, Trail`（`ExpeditionPreview.unity:2417-2419`）。代码 `SetGapFill` 让 Trail 的 `anchorMin.x = fillRatio`、`anchorMax.x = 1`，即只覆盖缺口；此语义**要求 Trail 渲染在 Fill 之后**，当前顺序正确，无需调整。若将来把 Trail 移到 Fill 之前，它会整段被 Fill 盖住而「消失」。
  - 主角条 `Fill` 的 `m_Script` 指向 `UnityEngine.UI::Image`（`ExpeditionPreview.unity:3439-3445`）、`fillRect` 与 `fill` 同属 GameObject `Fill`（`:3421` / `:399808177`），引用链无误。
  - `Enemy.mat` 仍是物品图标（`史莱姆凝固脑块`）、三只 z 不共线（1.920/3.212/1.920），属素材与场景问题，未在本轮改动。
