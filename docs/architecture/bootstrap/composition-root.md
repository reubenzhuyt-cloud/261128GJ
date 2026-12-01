# Composition Root

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
把场景引用、规则、存档与各层对象组装起来，驱动启动、更新与自动存档。不实现游戏规则或 UI 控件细节。

## 关键路径
- `261128GJ/Assets/Scripts/UI/ExpeditionSession.cs` — 当前事实上的组合根（待迁入 `Assets/Scripts/Bootstrap/`）
- `261128GJ/Assets/Scripts/UI/ExpeditionItemCatalog.cs` — 规则合成入口
- `261128GJ/Assets/Scripts/Gameplay/ProfileStore.cs` — 存档生命周期
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — 序列化引用（见 bootstrap/Scene）

## 核心符号
- `ExpeditionSession` (`ExpeditionSession.cs:10`) — 顶层 `MonoBehaviour`；`Initialize(string)` (`:60`) 加载规则/存档、构造 `ExpeditionGame`、绑定按钮与肖像、装配件与设施、附加 UI 控制器。
- `Start()` (`ExpeditionSession.cs:54`) — 默认目录 `Application.persistentDataPath/ExpeditionAnew`。
- `Change(Func<bool>)` (`:157`) — 唯一的「改模型→保存→刷新」路径；`Apply(Func<bool>)` (`:32`) 供 UI 调用。
- `Update()` (`:167`)、`AdvanceDailyView()` (`:180`) — 暂停/失焦感知的推进；`Checkpoint()` (`:208`) 与 `OnApplicationPause/Focus/Quit/OnDisable` (`:196`、`:201`、`:206`、`:207`)。
- `Save()` (`:217`)、`ShowError(Exception)` (`:223`) — 自动存档与阻塞态错误恢复（重试保存 / 恢复备份）。
- `Refresh()` (`:237`) — 面板切换、进度、仪表、可负担性，再调用 UI 绘制。
- `ExpeditionItemCatalog.LoadRules(TextAsset)` (`ExpeditionItemCatalog.cs:13`) — 由 SO 目录 + JSON 合成规则。
- `bootstrap/` 独立程序集与 `Assets/Scripts/Bootstrap/` 目录：**未实现**（目标态见 repo/asmdefs.md）。

## 依赖关系
- 上游: 全部运行时层（core/data/gameplay/ui）+ repo/ThirdParty（XTween.Runtime）。
- 下游: tests/PlayMode（真实场景加载）。

## 数据与配置
- `configuration` TextAsset → `ExpeditionRules.json`；存档目录可由测试注入临时路径。
- 场景序列化引用清单见 bootstrap/scene.md。

## 已知约束 / 坑
- `blocked` 状态在存档失败后阻断所有输入，直到用户重试或恢复备份。
- `Refresh` 依赖场景已填充 `statValues`、`upgradeButtons`、`upgradeLabels` 等序列化数组。
- `ExpeditionSession` 目前待在 `Assets/Scripts/UI/` 且属于 `Expedition.Navigation` 程序集；拆出 Bootstrap 层前，Core/Data/Gameplay 的命名空间分离检查不成立。
- 本页列出的 `Bootstrap` 目录与 asmdef **未实现**，不得当作已存在代码引用。

## Links
- Parent: INDEX.md
