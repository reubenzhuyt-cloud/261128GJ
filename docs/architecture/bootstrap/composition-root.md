# Composition Root

> last-verified: 工作区 @ 2026-12-04

## 职责范围
唯一组合根：把规则、存档、三个视图、分页器、世界层、战斗表现、关卡进度块、分类日志与三张弹层接起来，驱动推进与自动存档，接收场景按钮命令。不实现游戏规则（在 Gameplay），不实现视图内部（在 UI），不持有可见对象的运行时构造（见 rules/no-runtime-construction.md）。

## 关键路径
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — 组合根
- `261128GJ/Assets/Scripts/Bootstrap/SnapshotMapper.cs` — 纯静态快照映射
- `261128GJ/Assets/Scripts/Data/ExpeditionItemCatalog.cs` — 由 SO 目录 + JSON 合成规则
- `261128GJ/Assets/Scripts/Gameplay/ProfileStore.cs` — 存档生命周期（含 `DeleteAll`）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Game UI` Canvas 下的 Bootstrapper 节点（见 bootstrap/scene.md）

## 核心符号
- `GameBootstrapper` (`GameBootstrapper.cs`) — 序列化引用：`rulesConfiguration` (`:36`) TextAsset、`catalog` (`:37`)、`logSettings` (`:40` `GameLogSettings`)、`p1`/`p2`/`p3` (`:43`–`:45`)、`pager` (`:46`)、`world` (`:49` `GameManager`)、`battleStage` (`:52` `BattleStageView`)、`floatingText` (`:55`)、`monsterAppearancePool` (`:58` `MonsterAppearanceList`，场景已指向 `MonsterAppearanceList.asset`，`ExpeditionPreview.unity:17169`)、`worldCamera` (`:61` `Camera`)、`audio` (`:64` `AudioService`)。引用为 null 时 `Warn` 一次并跳过对应子系统，**不 fallback 建对象**。
- 世界层兜底：`EnsureWorldLayer()` (`GameBootstrapper.cs:393`) 在 `world` 为空时相对定位 `/Game`，复用或新建非可见 `WorldLayer` 宿主并 `AddComponent<GameManager>()` (`:417`)，注入 P1/P2/P3 三条 `WorldEntry` 后 `Configure(entries, pager)` (`:420`)；HEAD 场景 `world: {fileID: 0}` (`ExpeditionPreview.unity:17102`)，不序列化 `GameManager`。
- 生命周期：`Awake()` (`:111`) 调 `GameLog.Apply(logSettings)`；`Start()` (`:143`) 走 `Wire()` (`:184`) 绑定分页/视图/命令，并在其中调 `EnsureWorldLayer()` (`:191`)/`WireBattleStage()` (`:193`)/`WireSceneButtons()` (`:156`)；`Update()` (`:571`) 按 `Time.deltaTime` 调 `ExpeditionGame.Advance`，末段 `ApplyBattleStage(snapshot, force)` (`:703`)。
- 战斗表现接线：`WireBattleStage()` (`:466`) 只注入场景引用（`BindPlayer`/`BindTween`/`ValidateSlots`/`SetHeroMax`），`battleStage` 为空走 `Warn` 跳过；`ApplyBattleStage(...)` (`:703`) 用 `consumedCombatSequence` + `game.CopyCombatEventsAfter` 按序执行 `battleStage.Consume`，快照 `Apply` 只对齐。旧的 `EnsureBattleStage()`（运行时建可见对象）已删除。怪物外观池通过 `monsterAppearancePool` (`:58`) 在 `WireBattleStage` 注入 (`BattleStageView.cs:928`)。
- 存档与刷新：`Change(Func<bool>)` (`:1070`) → `Save()` (`:1089`) → `ProfileStore.Save`；`Capture()` (`:1147`) 的 `Signature` (`:1179`) 含 `expeditionCount`/`enemyCount`/`roomName`/`atGate` 参与相等与哈希；`Refresh(bool force)` (`:691`) 比对签名，无变化不重绘。`Checkpoint()` (`:1122`) 由 OnApplicationPause/Focus/Quit 触发。
- 清档与自动开打：`CmdClearSaveConfirm()` (`:716`) 五步 `store.DeleteAll()` → `ResetGame()` (`:757`) → `ResetUiBaseline()` (`:770`) → `Save()` → `Refresh(true)`；`TryAutoStartRun()` (`:447`) 一次性自动开新趟，结算后 `AfterSettlement()` (`:844`) 复位 `autoStartTried`。
- 命令面（`public void`）：`CmdGoToPage`/`CmdSelectBagTab`/`CmdSelectWarehouseTab`/`CmdNextFloor`/`CmdExtract`/`CmdClearSave`/`CmdClearSaveConfirm` (`:716`)/`CmdSettlementHome`/`CmdSettlementRestart`，由 `WireSceneButtons()` 用 `RemoveListener`+`AddListener` 幂等挂接，`OnDestroy` (`:132`) 解绑。
- `SnapshotMapper` (`SnapshotMapper.cs`) — `BuildP1` 填 `Chapter = run?.depth ?? 1`（与 Floor 同源）、战斗/门/远征计数字段，且 `Gold = profile.coinBalance` (`:31`)、`ContinueProbability`/`PresetIndex` 来自 `game.Evaluate` (`:61`–`:62`)；`Items()`/`Materials()` 用 `IsWalletOnly` (`:97`) 跳过 `coin`；`BuildP2.gold` 同取钱包余额 (`:75`)；`BuildP2` (`:66`) 新增 `equipScore = EquipScore(profile, rules)` (`:74`)，`EquipScore` (`:169`) 只收 5 槽已装备且 `slot` 匹配的物品，交 `EquipScoreMath.Total` 评分；`BuildP2`/`TutorialSettlement`/`DaySettlement`；纯静态，不持平衡数值。
- 王国币钱包接线：`OnGoldPillClicked` (`GameBootstrapper.cs:740`) 订阅 `p1.GoldPill.Clicked`（幂等挂接 `:172`/`:224`），用 `ItemEntry.From("coin", profile.coinBalance, rules)` 打开 `itemSheet`（余额 ≤0 不弹）；`TopInfoBar.SetRunMode` 不再隐藏 `goldPill`，`GoldPill` 只读属性 (`TopInfoBar.cs:35`) 透传到 `P1View`。`Signature` 新增 `coinBalance` (`:1148`/`:1171`) 参与相等与哈希。
- 音频接线：`Start` 调 `ApplyAudioProfile()` (`:1023`) + `RequestBgm(Explore)` (`:149`)；三个偏好回调 `OnMusicChanged` (`:1001`)/`OnSoundEffectsChanged` (`:1008`)/`OnVibrationChanged` (`:1030`) 保存后同步音量，开关/震动切换播 `UiToggle` (`:1017`/`:1019`/`:1034`)；`PlayCombatAudio` (`:530`) 经 `CombatSfxMap.For` (`:537`) 播主/辅音效，并在 Encounter/Descend、Settled 切 Combat/Result BGM (`:545`/`:548`)；`suppressNextPageSfx` (`:98`) 由 `CmdGoToPage` (`:822`) 置位、`OnPageChanged` (`:734`) 消费避免圆点双音（详见 ui/audio.md）。
- 跳字接线：`WireBattleStage` 调 `battleStage.BindFloatingText(spawner, resolveName, resolveRarity)`，解析器用 `rules.catalog` + `UiTheme.RarityOf` 在 Bootstrap 实现（UI 层不持规则目录）。

## 依赖关系
- 上游: core/data/gameplay/ui 四层 + Unity.ugui；data/game-log.md（日志门面）；gameplay/combat-events.md（事件流）。`XTween.Runtime` 仅由 UI 的 `Common/UiTween.cs` 触达。
- 下游: tests/playmode.md（真实场景加载；直接引用 `GameBootstrapper`）。

## 数据与配置
- `rulesConfiguration` TextAsset → `ExpeditionItemCatalog.LoadRules` → `ExpeditionRules`；`logSettings` 资产 → `GameLog.Apply` 一次；存档目录默认 `Application.persistentDataPath/ExpeditionAnew`。
- 视图只读 `SnapshotMapper` 生成的快照，不回写模型；`battleStage`/`world`/进度块均引用场景节点，位置由场景决定。

## 已知约束 / 坑
- 每个序列化引用独立告警并停用对应子系统；接线缺失时不要假设功能可用。战斗/进度块缺引用只 LogError 跳过表现，绝不补建（rules/no-runtime-construction.md）。PlayMode 的 `IsKnownWiringGap` 白名单已删除（7 条引用均已接线，已与源码核对）。
- Gameplay 不暴露变更事件，靠 `Signature` 逐帧比对；新增影响 UI 的字段必须加进 `Capture()` (`:1147`) 的签名（含战斗与远征计数），否则界面不刷新。战斗一次性动画不走签名 diff，而走事件流游标，避免同帧多攻击被压成一次。当前 `Signature` 只含 `equippedCount`、不含装备 id，故 P2 评分/战力在同数量换装且未走 `Change()` 时不会刷新（既有约束，未扩大）。
- 场景按钮的 C# 订阅统一由本类 `Cmd*` 持久监听器转发，不要在视图里重新订阅，否则双触发。
- 本类持有 `File.*` 是合规的（Bootstrap 层允许），UI 层禁止；不要把这些保存逻辑下移到视图脚本。
- v1→v2 存档升级：旧档 `coin` 条目在 `PlayerProfile.Validate` 中直接清零（不折算余额），用户已确认；`ResourcePill.prefab` 现已补 Button 与 `raycastTarget=1`（见 ui/prefabs.md），不要再按「点击不触发」处理。
- `GameBootstrapper.audio` (`:64`) 场景已接线 (`ExpeditionPreview.unity:17171`)，`battleStage` (`:17167`)、`decisionRate`/`strategyPanel` (`:17175`/`:17176`) 与跳字 `dropPrefab`/`dropLayer` (`:16953`/`:16954`) 亦已接线；`IsKnownWiringGap` 方法与调用点已从 `ExpeditionPreviewTests.cs` 删除（已与源码核对）。
- `Bootstrap/AssemblyInfo.cs`（HEAD 已提交，`InternalsVisibleTo("Expedition.Navigation.EditModeTests")`）+ 测试 asmdef 的 `Expedition.Bootstrap` 引用，使 EditMode 可直接断言 `SnapshotMapper`。
- 怪物帧动画接线已提交并核对：`battleStage.slots[0..2].animator` 均非 0 (`ExpeditionPreview.unity:1943`/`:1955`/`:1967`)，`monsterAppearancePool` 指向 `MonsterAppearanceList.asset` (`:17169`)，Player 状态机含 `Drink` → `drink` binding (`:5565`)；`c3cfc57` 已落地（见 ui/world-frame-animation.md）。

## Links
- Parent: INDEX.md
