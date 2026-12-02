# Composition Root

> last-verified: 5dbaf0c @ 2026-12-02

## 职责范围
唯一组合根：把规则、存档、三个视图、分页器、世界层与三张弹层接起来，驱动推进与自动存档，并接收场景按钮的命令回调。不实现游戏规则（在 Gameplay），也不实现视图内部（在 UI）。

## 关键路径
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — 组合根
- `261128GJ/Assets/Scripts/Bootstrap/SnapshotMapper.cs` — 纯静态快照映射
- `261128GJ/Assets/Scripts/Data/ExpeditionItemCatalog.cs` — 由 SO 目录 + JSON 合成规则
- `261128GJ/Assets/Scripts/Gameplay/ProfileStore.cs` — 存档生命周期
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Game UI` Canvas 下的 Bootstrapper 节点（见 bootstrap/scene.md）

## 核心符号
- `GameBootstrapper` (`GameBootstrapper.cs`) — 序列化引用：`rulesConfiguration` (`:25`) TextAsset、`catalog` (`:26`)、`p1`/`p2`/`p3` (`:29`–`:31`)、`pager` (`:32`)、`itemSheet`/`compareSheet`/`settlementSheet` (`:35`–`:37`)、`rootGroup` (`:40` CanvasGroup)。`LocalClock` (`:58`) 可注入，便于测试。
- `Awake()` (`:62`) 初始化、`Start()` (`:85`) 走 `Wire()` (`:128`) 绑定分页与视图事件；缺失的序列化引用逐个 `Warn` (`:552`) 并 `DisableInput()` (`:558`)。
- `Update()` (`:173`) → `TickFormal()` (`:196`) / 教程按 `Time.deltaTime` 调 `ExpeditionGame.Advance`：正式模式每秒 `TryAdvanceDaily`。
- `Change(Func<bool>)` (`:486`) — 统一「改模型→保存→刷新」；`Save()` (`:505`) 走 ProfileStore，`Checkpoint()` (`:538`) 由 `OnApplicationPause/Focus/Quit` (`:526`、`:531`、`:536`) 触发。
- `Refresh(bool force)` (`:236`) — 用 `Capture()` (`:563`) 的 `Signature` (`:589`) 与上一帧比对；无变化不重绘。`CheckSettlements()` (`:215`) 根据 `RunResult` / `ExpeditionDay.returned` 弹结算表。
- **命令面**（`public void`，空安全，依赖缺失只 `Warn` 一次）：`CmdGoToPage(int)` (`:339`)、`CmdSelectBagTab` (`:351`)、`CmdSelectWarehouseTab` (`:363`)、`CmdNextFloor` (`:378`)、`CmdExtract` (`:390`)、`CmdClearSave` (`:407`)、`CmdClearSaveConfirm` (`:419`)、`CmdSettlementHome` (`:433`)、`CmdSettlementRestart` (`:440`)。`CmdClearSave` 只置确认标志；`CmdClearSaveConfirm` 因 `ProfileStore` 无 `DeleteAll()` 而不执行破坏性动作（只告警）。
- 事件路由：`OnPageChanged` (`:276`)、`OnItemSelected` (`:281`)、`OnGearClicked` (`:287`)、`OnSlotClicked` (`:299`)、`OnAttributeClicked` (`:324`)、`OnFacilityClicked` (`:326`)、三个偏好回调 (`:454`、`:460`、`:466`)、结算回调 (`:472`、`:479`)。
- `SnapshotMapper` (`SnapshotMapper.cs:16`) — `BuildP1` (`:16`)、`BuildP2` (`:53`)、`Items` (`:70`)、`TutorialSettlement` (`:83`)、`DaySettlement` (`:90`)；纯静态，不持平衡数值，无 `Mobs` 输出。

## 依赖关系
- 上游: core/data/gameplay/ui 四层 + Unity.ugui；`XTween.Runtime` 仅由 UI 的 `Common/UiTween.cs` 触达。
- 下游: tests/playmode.md（真实场景加载；直接引用 `GameBootstrapper`）。

## 数据与配置
- `rulesConfiguration` TextAsset → `ExpeditionItemCatalog.LoadRules` → `ExpeditionRules`；存档目录默认 `Application.persistentDataPath/ExpeditionAnew`。
- 视图只读 `SnapshotMapper` 生成的快照，不回写模型。

## 已知约束 / 坑
- Gameplay 不暴露变更事件，因此靠 `Signature` 逐帧比对检测变化；新增会影响 UI 的字段必须加进 `Capture()` (`:563`) 的签名，否则界面不刷新。
- 每个序列化引用独立告警并停用对应子系统；接线缺失时不要假设功能可用。
- 场景按钮的 C# 订阅已从 `PagePager`/`P1View`/`StageStatusBar`/`P3View` 删除，统一改由本类的 `Cmd*` 持久监听器转发；不要在视图里重新订阅，否则双触发。
- 本类持有 `File.*` 是合规的（Bootstrap 层允许），UI 层禁止；不要把这些保存逻辑下移到视图脚本。
- PlayMode 8/8 通过，已覆盖启动装配、分页、弹层、设置与战斗推进；最终状态 0 error / 0 warning。

## Links
- Parent: INDEX.md