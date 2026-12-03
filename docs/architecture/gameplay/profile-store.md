# Profile Store

> last-verified: 工作区(未提交) @ 2026-12-03

## 职责范围
拥有唯一本地存档文件的读写与备份生命周期，不做规则计算。本层是 Gameplay 中唯一允许文件 I/O 的模块。

## 关键路径
- `261128GJ/Assets/Scripts/Gameplay/ProfileStore.cs` — 整个类

## 核心符号
- `ProfileStore` (`ProfileStore.cs:9`) — 构造 (`:15`) 需目录与 `ExpeditionRules`；`PathName` 为 `<目录>/expedition-v1.json`。
- `Load()` (`:21`) — 文件/目录缺失返回新档；解析或校验失败把原文件复制为 `.corrupt` 后抛用户可见错误。
- `Read(string)` (`:37`) — 反序列化 + 校验的内部路径。
- `Save(PlayerProfile)` (`:47`) — 以 `<path>.bak` 为备份目标调用 `Write`。
- `RestoreBackup()` (`:45`) — 读取并重新校验 `.bak`，写回正式档。
- `Write(PlayerProfile, string)` (`:49`) — UTF-8 序列化，写 GUID 命名 `.tmp`，`File.Replace`/`File.Move`，`finally` 删临时文件。
- `DeleteAll()` (`ProfileStore.cs:50`) — 删主档/`.bak`/`.corrupt` 同目录 `expedition-v1.json.*.tmp` 残留，文件缺失静默跳过、目录保留、权限异常上抛；`DeleteIfExists` (`:61`)。调用方须重建内存 `PlayerProfile`（由 `GameBootstrapper.CmdClearSaveConfirm` 处理）。

## 依赖关系
- 上游: core/domain-types.md（`PlayerProfile.Validate`）、core/rules-model.md。
- 下游: bootstrap/CompositionRoot（初始化、自动存档、检查点、错误恢复）、tests/EditMode、tests/PlayMode。

## 数据与配置
- `expedition-v1.json`（正式）、`.bak`（上次有效）、`.corrupt`（损坏隔离）、`.*.tmp`（写入中）。
- 目录默认 `Application.persistentDataPath/ExpeditionAnew`，测试注入临时目录。

## 已知约束 / 坑
- `.corrupt` 从不自动删除；`.bak` 仅在写入成功时替换。
- `Load` 不会静默恢复；调用方必须捕获 `InvalidDataException`。
- `DeleteAll()` 不更新内存模型；清档后必须重建 `PlayerProfile`（`ResetGame()`）并重新 `Save()`，否则下一帧会把旧档写回。文件占用/权限异常直接上抛，调用方要捕获。
- 类已从 `Assets/Game/Scripts/Expedition/` 迁到 `Assets/Scripts/Gameplay/`；审计确认原子写仍有效、编译 0 error。上述 `file:line` 已按当前源码校正。

## Links
- Parent: INDEX.md
