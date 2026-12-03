# Composition Root

> last-verified: abaced3 @ 2026-12-04（工作区仍有未提交改动；音频代码侧已按工作区核对）

## 职责范围
唯一组合根：把规则、存档、三个视图、分页器、世界层、战斗表现、关卡进度块、分类日志与三张弹层接起来，驱动推进与自动存档，接收场景按钮命令。不实现游戏规则（在 Gameplay），不实现视图内部（在 UI），不持有可见对象的运行时构造（见 rules/no-runtime-construction.md）。

## 关键路径
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — 组合根
- `261128GJ/Assets/Scripts/Bootstrap/SnapshotMapper.cs` — 纯静态快照映射
- `261128GJ/Assets/Scripts/Data/ExpeditionItemCatalog.cs` — 由 SO 目录 + JSON 合成规则
- `261128GJ/Assets/Scripts/Gameplay/ProfileStore.cs` — 存档生命周期（含 `DeleteAll`）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Game UI` Canvas 下的 Bootstrapper 节点（见 bootstrap/scene.md）

## 核心符号
- `GameBootstrapper` (`GameBootstrapper.cs`) — 序列化引用：`rulesConfiguration` (`:35`) TextAsset、`catalog` (`:36`)、`logSettings` (`:39` `GameLogSettings`)、`p1`/`p2`/`p3` (`:42`–`:44`)、`pager` (`:45`)、`world` (`:48` `GameManager`)、`battleStage` (`:51` `BattleStageView`)、`worldCamera` (`:54` `Camera`)、`itemSheet`/`compareSheet`/`settlementSheet` (`:57`–`:59`)、`rootGroup` (`:62` CanvasGroup)、`audio` (`:61` `AudioService`)。引用为 null 时 `Warn` 一次并跳过对应子系统，**不 fallback 建对象**。
- 生命周期：`Awake()` (`:91`) 调 `GameLog.Apply(logSettings)` (`:93`)；`Start()` (`:123`) 走 `Wire()` (`:158`) 绑定分页/视图/命令，并在其中调 `EnsureWorldLayer()` (`:165`)/`WireBattleStage()` (`:167`)/`WireSceneButtons()` (`:214`)；`Update()` (`:411`) 按 `Time.deltaTime` 调 `ExpeditionGame.Advance`，正式模式每秒 `TryAdvanceDaily`，末段 `ApplyBattleStage(snapshot, force)` (`:543`)。
- 战斗表现接线：`WireBattleStage()` (`:367`) 只注入场景引用（`BindPlayer`/`BindTween`/`ValidateSlots`/`SetHeroMax`），`battleStage` 为空走 `Warn` 跳过；`ApplyBattleStage(...)` (`:395`) 用 `consumedCombatSequence` (`:84`) + `game.CopyCombatEventsAfter` 按序执行 `battleStage.Consume`，快照 `Apply` 只对齐。旧的 `EnsureBattleStage()`（运行时建对象）已删除；`EnsureWorldLayer()` (`:294`) 仅建非可见 `GameManager` 宿主。
- 存档与刷新：`Change(Func<bool>)` (`:850`) → `Save()` (`:869`) → `ProfileStore.Save`；`Capture()` (`:927`) 的 `Signature` (`:957`) 含 `expeditionCount`/`enemyCount`/`roomName`/`atGate` 参与相等与哈希；`Refresh(bool force)` 比对签名，无变化不重绘。`Checkpoint()` (`:902`) 由 OnApplicationPause/Focus/Quit 触发。
- 清档与自动开打：`CmdClearSaveConfirm()` (`:716`) 五步 `store.DeleteAll()` → `ResetGame()` (`:757`) → `ResetUiBaseline()` (`:770`) → `Save()` → `Refresh(true)`；`TryAutoStartRun()` (`:447`) 一次性自动开新趟，结算后 `AfterSettlement()` (`:844`) 复位 `autoStartTried`。
- 命令面（`public void`）：`CmdGoToPage`/`CmdSelectBagTab`/`CmdSelectWarehouseTab`/`CmdNextFloor`/`CmdExtract`/`CmdClearSave`/`CmdClearSaveConfirm` (`:716`)/`CmdSettlementHome`/`CmdSettlementRestart`，由 `WireSceneButtons()` 用 `RemoveListener`+`AddListener` 幂等挂接，`OnDestroy` (`:132`) 解绑。
- `SnapshotMapper` (`SnapshotMapper.cs`) — `BuildP1` 填 `Chapter = run?.depth ?? 1`（与 Floor 同源）、战斗/门/远征计数字段，且 `Gold = profile.coinBalance` (`:31`)、`ContinueProbability`/`PresetIndex` 来自 `game.Evaluate` (`:61`–`:62`)；`Items()`/`Materials()` 用 `IsWalletOnly` (`:97`) 跳过 `coin`；`BuildP2.gold` 同取钱包余额 (`:74`)；`BuildP2`/`TutorialSettlement`/`DaySettlement`；纯静态，不持平衡数值。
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
- 每个序列化引用独立告警并停用对应子系统；接线缺失时不要假设功能可用。战斗/进度块缺引用只 LogError 跳过表现，绝不补建（rules/no-runtime-construction.md）。PlayMode 的 `IsKnownWiringGap` 白名单放行这些缺口，场景接好后应删除。
- Gameplay 不暴露变更事件，靠 `Signature` 逐帧比对；新增影响 UI 的字段必须加进 `Capture()` (`:927`) 的签名（含战斗与远征计数），否则界面不刷新。战斗一次性动画不走签名 diff，而走事件流游标，避免同帧多攻击被压成一次。
- 场景按钮的 C# 订阅统一由本类 `Cmd*` 持久监听器转发，不要在视图里重新订阅，否则双触发。
- 本类持有 `File.*` 是合规的（Bootstrap 层允许），UI 层禁止；不要把这些保存逻辑下移到视图脚本。
- v1→v2 存档升级：旧档 `coin` 条目在 `PlayerProfile.Validate` 中直接清零（不折算余额），用户已确认；清档后 `ResourcePill.prefab` 尚无 Button/`raycastTarget`，`Clicked` 不触发（仅 `Warn`），需 unitymaster 补接线。
- `GameBootstrapper.audio` (`:61`) 已在提交 `abaced3` 的场景接线（指向 `/Game UI/Pages/Track/P2/Bootstrapper/Audio` 的 `AudioService`，场景 `audio: {fileID: 1926291009}` at `ExpeditionPreview.unity:16994`），旧 `IsKnownWiringGap` 的「audio」白名单应删除；跳字 `dropPrefab`/`dropLayer` 仍未接线，保留放行。
- `Bootstrap/AssemblyInfo.cs`（工作区新增，`InternalsVisibleTo("Expedition.Navigation.EditModeTests")`）+ 测试 asmdef 增加 `Expedition.Bootstrap` 引用，使 EditMode 可直接断言 `SnapshotMapper`。
- 工作区改动未提交，未做本仓库 Unity 全量验证；镜像工程各轮实测见各 delta 原始验证（最新一轮 EditMode 513/513、PlayMode 10/10）。

## Links
- Parent: INDEX.md
