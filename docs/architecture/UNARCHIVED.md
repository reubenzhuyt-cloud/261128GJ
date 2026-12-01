# UNARCHIVED

> 本文件只暂存「待归档」的架构变更 delta。archivist 归档后必须删除对应条目。
> 不要在这里堆积历史记录——历史应已并入 `INDEX.md` / 模块文档。
>
> 追加 delta 的格式见 `AGENTS.md` 的 `## 架构文档维护格式约定`。

## Delta: asmdef 拆分与 Bootstrap 目录落地（仍在飞行中）
- Task/source: 迁移交接；另一 agent 正在执行，尚未完成。
- Affected paths: 261128GJ/Assets/Scripts/Core, 261128GJ/Assets/Scripts/Data, 261128GJ/Assets/Scripts/Gameplay, 261128GJ/Assets/Scripts/UI, 261128GJ/Assets/Scripts/Bootstrap, 261128GJ/Assets/Tests/EditMode, 261128GJ/Assets/Tests/PlayMode
- Change: 目标程序集为 Expedition.Core / .Data / .Gameplay / .UI / .Bootstrap，命名空间分离为 ExpeditionAnew.Core/.Data/.Gameplay/.UI；ExpeditionSession 迁入 Bootstrap。当前磁盘上仅有 Expedition.Core 与 Expedition.Navigation 两个运行时 asmdef，根命名空间仍共用 ExpeditionAnew，ExpeditionItemAsset/ExpeditionItemCatalog 仍在 UI 目录。
- Verification: 未验证——拆分层未完成、未提交、未首次编译；待编译通过并核对 asmdef references 后再归档到 repo/asmdefs.md、repo/layout.md、bootstrap/composition-root.md 与各叶子文档。
