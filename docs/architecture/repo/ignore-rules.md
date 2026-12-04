# Ignore Rules

> last-verified: 工作区 @ 2026-12-04

## 职责范围
维护仓库根 `.gitignore` 的嵌套工程重锚定，以及哪些 Unity 产物必须提交。不负责资产语义或目录布局（见 repo/layout.md）。

## 关键路径
- `.gitignore` — 唯一忽略文件（`docs/.gitignore` 已删除）
- `261128GJ/ProjectSettings/` — 已跟踪
- `261128GJ/Library/`、`261128GJ/Temp/`、`261128GJ/Logs/`、`261128GJ/Build/`、`261128GJ/UserSettings/` — 忽略

## 核心符号
- 锚定规则 — 21 条 Unity 工程根规则加了 `261128GJ/` 前缀，避免误匹配 git 根同名目录。
- 扩展名规则 — `*.log`、`*.blend1`、`*.apk`、`*.unitypackage` 等保持全局生效。
- `*.slnx` — 与 `*.csproj`、`*.sln`、`*.user` 一并忽略。

## 依赖关系
- 上游: 无。
- 下游: 每次提交；错误规则要么提交构建垃圾，要么漏掉 Unity 资产。

## 数据与配置
- `.meta` 文件**不被忽略且必须提交**：承载场景/预制体引用的 GUID。
- `_audio_backup/` 已跟踪，含源 FLAC，删除会显示为普通工作树改动。
- `261128GJ/Assets/ThirdParty/XTween/` 内置源码与 LICENSE 必须完整提交，不得忽略。

## 已知约束 / 坑
- 新增锚定规则必须带 `261128GJ/` 前缀；裸 `/Library/` 指向 git 根而失效。
- 不要将 `*.meta` 加入忽略列表——Unity 会重新生成 GUID，打断所有序列化引用。
- 目录下移后检查旧锚定规则是否覆盖新目录（如 `Assets/Prefabs`、`Assets/ThirdParty`）。
- 镜像同步流程已废弃（旧镜像工程已删除）：不要再 `robocopy /MIR` 造测试工程，也不要反向覆盖主工作区。
- 验证入口：编译 / EditMode / PlayMode / 截图全部在主工作区 `261128GJ/` 实机进行，由 unitymaster 通过 Unity Editor MCP 在打开的工程上执行；主工程 Editor 打开时不跑 batchmode。

## Links
- Parent: INDEX.md
