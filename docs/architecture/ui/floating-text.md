# Floating Text & Drops

> last-verified: c3cfc57 @ 2026-12-04

## 职责范围
拥有 P1 伤害/掉落跳字与掉落物 3D Plane 表现：文本时间轴、2D 避让偏置、池化与抛射积分。只消费战斗事件，不产生规则；不负责怪物血条（见 ui/world.md），不做运行时新建可见对象（仅 `Instantiate` 已有预制体，见 rules/no-runtime-construction.md）。

## 关键路径
- `261128GJ/Assets/Scripts/UI/Common/FloatingTextView.cs` — 单个跳字实例
- `261128GJ/Assets/Scripts/UI/Common/FloatingTextCurve.cs` — 缩放/透明度/颜色与确定性偏置纯函数
- `261128GJ/Assets/Scripts/UI/Common/FloatingTextMath.cs` — 颜色、字号、掉落串解析与 2D 偏置
- `261128GJ/Assets/Scripts/UI/Common/FloatingTextSpawner.cs` — 跳字与掉落池、世界→UI 坐标、避让
- `261128GJ/Assets/Scripts/UI/Common/DropDownView.cs`、`DropDownMath.cs` — 掉落物抛射与落地表现
- `261128GJ/Assets/Prefabs/UI/FloatingText.prefab`、`DropDown.prefab` — 预制体真源
- `261128GJ/Assets/Scripts/UI/World/BattleStageView.cs` — `BindFloatingText` / `ShowDamageFloat` / `ShowDropFloat` 接入点

## 核心符号
- `FloatingTextView` (`FloatingTextView.cs`) — `Setup(string,Color,int,Vector2,int seed=0)` / `Play()` / `HideNow()`；`flashWhiteSeconds`/`growStartSeconds`/`growToMaxSeconds`/`fadeSeconds`/`startScale`/`peakScale`/`spawnRegionRadius` 序列化；`Update` 每帧按曲线写色/alpha/localScale，不再上浮位置，不依赖 `IUiTween`。
- `FloatingTextCurve` (`FloatingTextCurve.cs:10`) — `ScaleAt`/`AlphaAt`/`ColorAt`/`RandomOffset(seed,radius)`；同 seed 可复现。
- `FloatingTextMath` (`FloatingTextMath.cs`) — `OffsetFor(int)` (`:78`) 返回 `Vector2`（左右交替逐层升高，`MaxStackLayers=6` 封顶）；`IsSeparated` (`:98`，水平 ≥`MinHorizontalGap=16` 或垂直 ≥`MinVerticalGap=12`)；`StackSlots=5`；`DamageColor`(`:46`)/`DamageFontSize`/`DropColor`/`SplitDropParts`(`:113`)/`TryParseDropPart`(`:143`)/`FormatDrop`(`:166`)/`IsCoin`(`:173`)。id→名字翻译由调用方注入。
- `FloatingTextSpawner` (`FloatingTextSpawner.cs:15`) — `poolSize=12`/`maxPoolSize=48`、`dropPool`、`damageWorldOffset.y=0.45`、`stackLift`、`avoidWindowSeconds=0.3`、`recent`(上限 24)；`ShowDamage`(`:179`)/`ShowDrop`(`:203` 逐件排队 `dropStaggerSeconds=0.08`)/`ShowHeal`(`:279`)/`ResolveSlot`(`:308`)/`IsCrowded`(`:323`)/`RecordOccupancy`(`:341`)/`FlushPendingDrops`(`:384`)/`IsOnScreen`(`:478`)。Overlay Canvas 的 UI 相机传 `null`；缺引用 `GameLog.Error` 后跳过。
- `DropDownView` (`DropDownView.cs:14`) / `DropDownMath` (`DropDownMath.cs:10`) — 自写重力积分（45–60°、速度 2.0–3.5、gravity 9.8），无 Rigidbody/Collider/物理查询；按 id 从 `ItemIconIndex` 取图标用 MPB 写 `_MainTex`；缺图标 `ClearIcon()` (`DropDownView.cs:123`) 回落占位图并告警；落地自转后淡出回收。`NextUnit` 为 xorshift。
- `BattleStageView.BindFloatingText` (`BattleStageView.cs:191`) — Bootstrap 注入解析器；`HeroAttacked`→`ShowDamageFloat`(`:446`)、`EnemyKilled`→`ShowDropFloat`(`:462`)，日志 `FloatDamage`/`FloatDrop`。

## 依赖关系
- 上游: gameplay/combat-events.md（`CombatEvent`）、data/item-catalog.md（图标）、ui/visuals.md（`UiTheme`）、data/game-log.md。
- 下游: bootstrap/composition-root.md（注入解析器）、ui/world.md（事件消费分支）、tests/editmode.md、tests/playmode.md。

## 数据与配置
- 所有时间/尺寸/速度均为序列化字段；坐标换算 `worldCamera.WorldToScreenPoint` → `RectTransformUtility.ScreenPointToLocalPointInRectangle`。
- 掉落串格式兼容空格/半角逗号/全角逗号/顿号/`·`，数量符号 `×`/`x`/`X`/`*`，缺省 1。

## 已知约束 / 坑
- `dropPrefab`/`dropLayer` 已在场景接线（`ExpeditionPreview.unity:16953`/`:16954`，已与源码核对），PlayMode 的 `IsKnownWiringGap` 白名单已删除（见 tests/playmode.md），不要据此认为仍未接线。
- `DropDownView.ApplyIcon` (`DropDownView.cs:97`) 对缺图标（如 g1–g9，`ItemIconIndex.Get` 回 null）先 `ClearIcon()` 再 `GameLog.Warn`，回落材质自带占位图，不崩；`ClearIcon` (`DropDownView.cs:123`) 也用于 `HideNow` (`:190`) 回收复位。`MaterialPropertyBlock.SetTexture(id, null)` 会抛 `ArgumentNullException`，**复位覆盖必须 `block.Clear()`** (`DropDownView.cs:130`)，不要改成写 null 贴图。已知坑见 data/item-catalog.md。
- `dropLayer` 必须是**世界空间**节点：`DropDownView` 写 `transform.position`，不能用 UI Canvas 下的 RectTransform 层。
- 延迟掉落依赖 `FloatingTextSpawner.Update`；整层 `SetActive(false)` 会让未到期条目在恢复后按 `DueAt` 一次性补播。
- `FloatingTextView` 用 `Invoke(nameof(HideNow), duration)` 兜底回收（`IUiTween` 未暴露完成回调），误差约一帧。
- `Setup` 的 `seed` 参数已新增；`OffsetFor` 返回类型由 `float` 改为 `Vector2`，旧调用点必须同步。

## Links
- Parent: INDEX.md
