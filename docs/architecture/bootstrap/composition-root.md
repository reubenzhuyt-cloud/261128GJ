# Composition Root

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
唯一组合根：把规则、存档、三个视图、分页器与三张弹层接起来，驱动推进与自动存档。不实现游戏规则（在 Gameplay）也不实现视图内部（在 UI）。

## 关键路径
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — 组合根
- `261128GJ/Assets/Scripts/Bootstrap/SnapshotMapper.cs` — 纯静态快照映射
- `261128GJ/Assets/Scripts/Data/ExpeditionItemCatalog.cs` — 由 SO 目录 + JSON 合成规则
- `261128GJ/Assets/Scripts/Gameplay/ProfileStore.cs` — 存档生命周期
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — `Game UI` Canvas 下的 Bootstrapper 节点（见 bootstrap/scene.md）

## 核心符号
- `GameBootstrapper` (`GameBootstrapper.cs`) — 序列化引用：`rulesConfiguration` (`:25`) TextAsset、`catalog` (`:26`)、`p1`/`p2`/`p3` (`:29`–`:31`)、`pager` (`:32`)、`itemSheet`/`compareSheet`/`settlementSheet` (`:35`–`:37`)、`rootGroup` (`:40` CanvasGroup)。`LocalClock` (`:58`) 可注入，便于测试。
- `Awake()` (`:62`) 初始化，`Start()` (`:85`) 走 `Wire()` (`:120`) 绑定分页与点击；缺失的序列化引用逐个 `Warn` (`:413`) 并 `DisableInput()` (`:419`)。
- `Update()` (`:159`) → `TickFormal()` (`:182`) / `TickTutorial()` (`:189`)：正式模式每秒 `TryAdvanceDaily` (`:195`)，教程模式按 `Time.deltaTime` 调 `ExpeditionGame.Advance`。
- `Change(Func<bool>)` (`:347`) — 统一「改模型→保存→刷新」；`Save()` (`:366`) 走 ProfileStore，`Checkpoint()` (`:399`) 由 `OnApplicationPause/Focus/Quit` (`:387`、`:392`、`:397`) 触发。
- `Refresh(bool force)` (`:222`) — 用 `Capture()` (`:424`) 的 17 字段 `Signature` 与上一帧比对；无变化不重绘。`CheckSettlements()` (`:201`) 根据 `RunResult` / `ExpeditionDay.returned` 弹结算表。
- 事件路由：`OnPageChanged` (`:261`)、`OnItemSelected` (`:268`)、`OnGearClicked` (`:274`)、`OnSlotClicked` (`:286`)、`OnAttributeClicked` (`:311`)、`OnFacilityClicked` (`:313`)、三个偏好回调 (`:315`、`:321`、`:327`)、结算回调 (`:333`、`:340`)。
- `SnapshotMapper` (`SnapshotMapper.cs:13`) — `BuildP1` (`:15`)、`BuildP2` (`:56`)、`Items` (`:73`)、`Mobs` (`:86`)、`TutorialSettlement` (`:101`)、`DaySettlement` (`:108`)；纯静态，不持平衡数值。

## 依赖关系
- 上游: core/data/gameplay/ui 四层 + Unity.ugui；`XTween.Runtime` 仅由 UI 的 `Common/UiTween.cs` 触达。
- 下游: tests/PlayMode（真实场景加载，8/8 通过；直接引用 `GameBootstrapper`）。

## 数据与配置
- `rulesConfiguration` TextAsset → `ExpeditionItemCatalog.LoadRules` → `ExpeditionRules`；存档目录默认 `Application.persistentDataPath/ExpeditionAnew`。
- 视图只读 `SnapshotMapper` 生成的快照，不回写模型。

## 已知约束 / 坑
- Gameplay 不暴露变更事件，因此靠 `Signature` 逐帧比对检测变化；新增会影响 UI 的字段必须加进 `Capture()` (`:424`) 的签名，否则界面不刷新。
- 每个序列化引用独立告警并停用对应子系统；接线缺失时不要假设功能可用。
- Legacy UI（`ExpeditionSession` 等）已全部删除，场景 `missingScripts = 0`；组合根是唯一的启动入口。
- 本类持有 `File.*` 是合规的（Bootstrap 层允许），UI 层禁止；不要把这些保存逻辑下移到视图脚本。
- PlayMode 8/8 通过，已覆盖启动装配、分页、弹层、设置与战斗推进；最终状态 0 error / 0 warning。

## Links
- Parent: INDEX.md
