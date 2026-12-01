# Assembly Definitions

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
记录运行时与测试程序集的名称、引用边与平台限制，用于校验单向依赖。不负责目录路径语义（见 repo/layout.md），不负责第三方程序集（见 repo/third-party.md）。

## 关键路径
- `261128GJ/Assets/Scripts/Core/Expedition.Core.asmdef`
- `261128GJ/Assets/Scripts/Data/Expedition.Data.asmdef`
- `261128GJ/Assets/Scripts/Gameplay/Expedition.Gameplay.asmdef`
- `261128GJ/Assets/Scripts/UI/Expedition.UI.asmdef`
- `261128GJ/Assets/Scripts/Bootstrap/Expedition.Bootstrap.asmdef`
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef`
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef`
- `261128GJ/Assets/ThirdParty/XTween/Runtime/XTween.Runtime.asmdef`
- `261128GJ/Assets/ThirdParty/XTween/Editor/XTween.Editor.asmdef`

## 核心符号
- `Expedition.Core` (`Expedition.Core.asmdef:1`) — `rootNamespace: ExpeditionAnew.Core`，`references: []`；允许 BCL + Newtonsoft（仅序列化）。
- `Expedition.Data` (`Expedition.Data.asmdef:1`) — → `Expedition.Core`；SO 物品定义与目录在此。
- `Expedition.Gameplay` (`Expedition.Gameplay.asmdef:1`) — → Core、Data；`ProfileStore` 是唯一文件 I/O。
- `Expedition.UI` (`Expedition.UI.asmdef:1`) — → Core、Data、Gameplay、Unity.ugui、XTween.Runtime（`.meta` GUID `06d838522c3c72d46a2ce5a308b943c8` 由旧 `Expedition.Navigation` 沿用）。
- `Expedition.Bootstrap` (`Expedition.Bootstrap.asmdef:1`) — → Core、Data、Gameplay、UI、Unity.ugui；已有 `GameBootstrapper.cs`、`SnapshotMapper.cs`。
- 测试程序集 `Expedition.Navigation.EditModeTests` / `Expedition.Navigation.PlayModeTests` — 名称沿用旧值，引用已改为 Core/Data/Gameplay/UI/Unity.ugui；EditMode 为 Editor-only，PlayMode 无平台限制。
- `XTween.Runtime` / `XTween.Editor` — 见 repo/third-party.md。

## 依赖关系
- 上游: repo/layout.md（决定目录与层边界）。
- 下游: core/*、data/*、gameplay/*、ui/*、bootstrap/*、tests/* 的引用合法性。

## 数据与配置
- 五个运行时程序集按 Core → Data → Gameplay → UI → Bootstrap 单向排列；不存在反向边或同层互引。
- 测试程序集可引用所有运行时层，运行时层不得引用测试。

## 已知约束 / 坑
- 七个程序集（五个运行时 + 两个测试）全部编译通过；最终实测 0 error / 0 warning、EditMode 41/41、PlayMode 8/8。
- Core 使用 `Newtonsoft.Json`（`ExpeditionRules.cs:4`、`PlayerProfile.cs:5`）；AGENTS.md 已显式允许，其他外部包仍禁止。
- `Expedition.UI` 对 `XTween.Runtime` 的引用已生效，但只有 `Common/UiTween.cs` 允许直接调用 XTween。
- 新增 `.cs` 必须落在上述 asmdef 目录内，否则编译进默认程序集、绕过层检查。
- 旧程序集名 `Expedition.Navigation` 已作废（测试 asmdef 仅文件名沿用）；不要恢复它，UI 程序集现为 `Expedition.UI`。
- 两个测试 asmdef 均引用 Core/Data/Gameplay/UI；PlayModeTests 另引用 `Expedition.Bootstrap`（直接读 `GameBootstrapper`）。

## Links
- Parent: INDEX.md
