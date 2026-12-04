# Assembly Definitions

> last-verified: 工作区(未提交) @ 2026-12-04

## 职责范围
记录运行时、编辑器与测试程序集的名称、引用边与平台限制，用于校验单向依赖。不负责目录路径语义（见 repo/layout.md），不负责第三方程序集（见 repo/third-party.md）。

## 关键路径
- `261128GJ/Assets/Scripts/Core/Expedition.Core.asmdef`
- `261128GJ/Assets/Scripts/Data/Expedition.Data.asmdef`
- `261128GJ/Assets/Scripts/Rendering/Expedition.Rendering.asmdef`
- `261128GJ/Assets/Scripts/Gameplay/Expedition.Gameplay.asmdef`
- `261128GJ/Assets/Scripts/UI/Expedition.UI.asmdef`
- `261128GJ/Assets/Scripts/Bootstrap/Expedition.Bootstrap.asmdef`
- `261128GJ/Assets/Editor/Expedition.Editor.asmdef`
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef`
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef`
- `261128GJ/Assets/ThirdParty/XTween/Runtime/XTween.Runtime.asmdef`
- `261128GJ/Assets/ThirdParty/XTween/Editor/XTween.Editor.asmdef`

## 核心符号
- `Expedition.Core` (`Expedition.Core.asmdef`) — `rootNamespace: ExpeditionAnew.Core`，`references: []`；允许 BCL + Newtonsoft（仅序列化）。
- `Expedition.Data` (`Expedition.Data.asmdef`) — → `Expedition.Core`；SO 物品定义与目录在此。
- `Expedition.Rendering` (`Expedition.Rendering.asmdef:2`) — `rootNamespace: ExpeditionAnew.Rendering`，`references: [Unity.RenderPipelines.Universal.Runtime, Unity.RenderPipelines.Core.Runtime]`，`autoReferenced: false`；水倒影管线，见 `rendering/water-reflection.md`。不引用 Core/Data/Gameplay/UI/Bootstrap。
- `Expedition.Gameplay` (`Expedition.Gameplay.asmdef`) — → Core、Data；`ProfileStore` 是唯一文件 I/O。
- `Expedition.UI` (`Expedition.UI.asmdef`) — → Core、Data、Gameplay、Unity.ugui、XTween.Runtime、**Unity.InputSystem**（`.meta` GUID `06d838522c3c72d46a2ce5a308b943c8` 由旧 `Expedition.Navigation` 沿用）；`Scripts/UI/Audio/*.cs` 在此程序集内，使用 `UnityEngine.Audio` 不需要新增引用边。
- `Expedition.Bootstrap` (`Expedition.Bootstrap.asmdef`) — → Core、Data、Gameplay、UI、Unity.ugui；含 `GameBootstrapper.cs`、`SnapshotMapper.cs`。
- `Expedition.Editor` (`Expedition.Editor.asmdef`) — `rootNamespace: ExpeditionAnew.EditorTools`，`includePlatforms: ["Editor"]`，`optionalUnityReferences: ["TestAssemblies"]`；→ Core/Data/Gameplay/UI/Bootstrap、Unity.ugui、XTween.Runtime。入口：`CompileProbe`、`PlayModeSuiteRunner`、`UiScreenshotRunner`（`-executeMethod`）。
- 测试程序集 `Expedition.Navigation.EditModeTests` / `Expedition.Navigation.PlayModeTests` — 名称沿用旧值，引用 Core/Data/Gameplay/UI/Unity.ugui；EditMode 另含 `Expedition.Editor` 与 **`Expedition.Bootstrap`**（`Expedition.Navigation.EditModeTests.asmdef:3`，为直接断言 `SnapshotMapper` 而加，配 `Bootstrap/AssemblyInfo.cs` 的 `InternalsVisibleTo("Expedition.Navigation.EditModeTests")`）；EditMode 为 Editor-only，PlayMode 无平台限制。
- `XTween.Runtime` / `XTween.Editor` — 见 repo/third-party.md。

## 依赖关系
- 上游: repo/layout.md（决定目录与层边界）。
- 下游: core/*、data/*、rendering/*、gameplay/*、ui/*、bootstrap/*、tests/* 的引用合法性。

## 数据与配置
- 六个运行时程序集按 Core → Data → Rendering → Gameplay → UI → Bootstrap 排列；Rendering 与 Gameplay 同为 Data 下游、彼此不互引；不存在反向边或同层互引。
- 测试程序集可引用所有运行时层，运行时层不得引用测试；`Expedition.Editor` 为 Editor-only 工具程序集，不进入 Player。

## 已知约束 / 坑
- 程序集全部编译通过；最新提交 `abaced3` 的音频系统未新增 asmdef、未改任何 `references` 边：`Assets/Editor/AudioSetup.cs` 属 `Expedition.Editor`，音频 EditMode 用例（`AudioMathTests`/`BgmDirectorTests`/`CombatSfxMapTests`/`AudioLibraryTests`/`SfxThrottleTests`）沿用已有的 Editor/Bootstrap 引用。历史实测基线 0 error / 0 warning；各轮测试数见 tests/editmode.md / tests/playmode.md。
- Core 使用 `Newtonsoft.Json`（`ExpeditionRules.cs:4`、`PlayerProfile.cs:5`）；AGENTS.md 已显式允许，其他外部包仍禁止。
- `Expedition.UI` 对 `XTween.Runtime` 的引用已生效，但只有 `Common/UiTween.cs` 允许直接调用 XTween。
- `Expedition.UI` 对 `Unity.InputSystem` 的引用是 AGENTS.md §1 显式允许的；legacy `UnityEngine.Input.*` 仍禁止。
- 新增 `.cs` 必须落在上述 asmdef 目录内，否则编译进默认程序集、绕过层检查。
- 旧程序集名 `Expedition.Navigation` 已作废（测试 asmdef 仅文件名沿用）；不要恢复它，UI 程序集现为 `Expedition.UI`。
- `Assets/Editor/` 下的工具脚本必须留在 `Expedition.Editor` 里；不要放进运行时层。

## Links
- Parent: INDEX.md