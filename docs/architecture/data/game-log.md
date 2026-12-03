# Game Log

> last-verified: 工作区(未提交) @ 2026-12-03

## 职责范围
全项目唯一的运行期日志门面：分类开关、格式 `[分类][#0042]`、同帧同 key 节流。业务代码禁止直接 `Debug.Log*`，一律走本模块。不做文件日志、不做持久化，也不参与规则计算。

## 关键路径
- `261128GJ/Assets/Scripts/Data/GameLog.cs` — 静态门面与分类枚举
- `261128GJ/Assets/Scripts/Data/GameLogSettings.cs` — 开关资产类型
- `261128GJ/Assets/Data/Settings/GameLogSettings.asset` — 默认开关资产（工作区未提交）
- `261128GJ/Assets/Tests/EditMode/GameLogTests.cs` — 节流/开关断言（工作区未提交）

## 核心符号
- `LogCategory` (`GameLog.cs:12`) — `[Flags]`，`None`/`Combat`/`Run`/`Save`/`UI`/`World`/`Animation`/`All` (`:14`–`:21`)；新增分类必须补进 `All`，否则默认值算不到。
- `GameLog` (`GameLog.cs:35`) — 默认 `DefaultCategories = Combat` (`:38`)、`MaxTrackedKeys = 512` (`:40`)、`MasterEnabled`/`EnabledCategories` (`:52`/`:55`)。
- `Configure(bool, LogCategory)` (`GameLog.cs:58`) / `Apply(GameLogSettings)` (`:66`) / `Reset()` (`:77`) — 开关入口，资产为空回落出厂默认；`IsEnabled` (`:79`)。
- `Log`/`Warn`/`WarnAlways`/`Error` (`GameLog.cs:84`–`:101`) — 四个写入口：`Warn` 受分类开关约束；`WarnAlways`/`Error` 只受总闸约束（接线缺失/存档失败用 `WarnAlways`）。
- `Combat`/`Run`/`Save`/`Ui`/`World`/`Animation` (`GameLog.cs:105`–`:117`) — 分类快捷方式；带序号重载用于战斗事件的 `#0042` 序号。
- `GameLog.Write` (`GameLog.cs:121`) — 同帧同 key 合并附 `(×N)` (`:143`)，输出格式 `"[{category}][#{seq:0000}] {text}"` (`:148`)；节流表超过 512 键整体清空 (`:132`)。
- `GameLogSettings` (`GameLogSettings.cs:12`) — `masterEnabled = true`、`categories = Combat` (`:15`/`:18`)，只读属性 (`:20`/`:22`)。

## 依赖关系
- 上游: `UnityEngine.Debug`/`Time.frameCount`；由 bootstrap/composition-root.md 在 `Awake` 注入开关资产并 `Apply` 一次。
- 下游: gameplay/combat-events.md（战斗流水账）、ui/world.md、ui/p1-expedition.md、bootstrap/composition-root.md 与 UI 其余视图；tests/editmode.md。

## 数据与配置
- 开关资产 `261128GJ/Assets/Data/Settings/GameLogSettings.asset`：默认 `MasterEnabled=true`、`EnabledCategories=Combat`，由 `GameBootstrapper.logSettings` 序列化注入。改分类开关只改资产，不改代码。
- 输出只写 Unity Console，不落盘；序号为进程内自增 `long`。

## 已知约束 / 坑
- **放在 Data 层而非 Core**：Core 禁 `UnityEngine.*`，而 UI/Gameplay/Bootstrap 三层都要用日志（依赖 `Debug` 与 `Time.frameCount`）；Data 已引用 Core 且允许 UnityEngine，是可被三层共用的最底层位置。
- **强制约定**：业务代码禁止直接 `Debug.Log*`；`scripts` 下仅 `GameLog.cs` 内部保留 3 处 `Debug.*` 例外。`LogWarning` 仅在真正需要人看见的接线/存档/异常处用 `WarnAlways`，其余统一 `GameLog.Warn`。
- `MasterEnabled=false` 会连 `WarnAlways`/`Error` 一起静音——排查线上问题时先确认总闸。
- 同帧同 key 节流跨分类独立（key 含分类与 `LogType`）；超过 512 个不同 key 会整体清空，导致同帧重复再次刷屏。
- `Configure` 会清空节流表；运行时改开关会丢失当前帧的合并计数。
- 分类快捷方式名 `Ui`（不是 `UI`），与枚举值 `LogCategory.UI` 不同，调用时注意大小写。

## Links
- Parent: INDEX.md
