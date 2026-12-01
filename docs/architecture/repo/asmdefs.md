# Assembly Definitions

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
记录运行时与测试程序集的名称、引用边与平台限制，用于校验单向依赖。不负责目录路径语义（见 repo/layout.md），不负责第三方程序集（见 repo/third-party.md）。

## 关键路径
- `261128GJ/Assets/Scripts/Core/Expedition.Core.asmdef`
- `261128GJ/Assets/Scripts/UI/Expedition.Navigation.asmdef`
- `261128GJ/Assets/Tests/EditMode/Expedition.Navigation.EditModeTests.asmdef`
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef`
- `261128GJ/Assets/ThirdParty/XTween/Runtime/XTween.Runtime.asmdef`
- `261128GJ/Assets/ThirdParty/XTween/Editor/XTween.Editor.asmdef`

## 核心符号
- `Expedition.Core` (`Expedition.Core.asmdef:1`) — 当前 `rootNamespace: ExpeditionAnew`，`references: []`。
- `Expedition.Navigation` (`Expedition.Navigation.asmdef:2`) — 当前引用 `Unity.ugui`、`Expedition.Core`；UI 与导航尚未分离。
- `Expedition.Navigation.EditModeTests` (`Expedition.Navigation.EditModeTests.asmdef:2`) — `includePlatforms: ["Editor"]`，`optionalUnityReferences: ["TestAssemblies"]`。
- `Expedition.Navigation.PlayModeTests` (`Expedition.Navigation.PlayModeTests.asmdef:2`) — 无平台限制，`optionalUnityReferences: ["TestAssemblies"]`。
- `XTween.Runtime` (`XTween.Runtime.asmdef:2`) — 根命名空间 `SevenStrikeModules.XTween`，引用 UnityEngine.UI、Unity.TextMeshPro、URP Runtime/Core。
- `XTween.Editor` (`XTween.Editor.asmdef:2`) — 引用 `XTween.Runtime`、`UnityEditor.UI`、TextMeshPro，仅 Editor 平台。

## 依赖关系
- 上游: repo/layout.md（决定目录与层边界）。
- 下游: core/*、data/*、gameplay/*、ui/*、bootstrap/*、tests/* 的引用合法性。

## 数据与配置
- 目标程序集：`Expedition.Core`（BCL only）、`Expedition.Data`（→Core）、`Expedition.Gameplay`（→Core,Data）、`Expedition.UI`（→Core,Data,Gameplay,Unity.ugui，动画落地后再加 XTween.Runtime）、`Expedition.Bootstrap`（→全部），外加两个测试程序集。

## 已知约束 / 坑
- 目标 5 程序集拆分**尚未完成**，由另一 agent 在飞行中；当前磁盘仅有 2 个运行时 asmdef，命名空间仍共用 `ExpeditionAnew`。
- 本页列出的目标引用边尚未编译验证；不得在文档中断言拆分已生效。
- 拆分落定后必须重跑仓库级编译与测试，并更新本页 `last-verified`。
- `Expedition.UI` 对 `XTween.Runtime` 的引用须等动画实现落地后再加入，不要提前写入 asmdef。

## Links
- Parent: INDEX.md
