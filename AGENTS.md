# AGENTS.md

本文件是本仓库的 Agent 工作约定。**优先级最高**，与本文件冲突的默认行为一律以本文件为准。

## 分支策略（重要）

- **只在 `main` 分支上做更改。** 不要新建功能分支，不要切到 `codex/*` 分支开发。
- 唯一例外：用户明确要求创建分支或切换分支时。

## 自主提交与推送（重要）

- **任何小功能实现、bug 修复、文档更新，都不需要事先征求用户同意**，直接实现后自行 `commit` 并 `push` 到 `main`。
- 不需要每改一个小点就问一次「要不要提交」。做完就提交、推送。
- 提交前必须做的最小自检：
  - `git status` 确认改动范围符合预期，没有把临时文件/构建产物带进去。
  - 涉及 C# 代码时，确认 Unity 能编译通过（或说明未验证的原因）。
  - 提交信息使用 Conventional Commits 前缀：`feat:` / `fix:` / `docs:` / `chore:` / `refactor:` / `test:`。
- 只有以下情况才需要先问用户：
  - 破坏性操作（删除远端分支、force push、`reset --hard`、丢弃未提交改动）。
  - 大规模重构或改变项目结构。
  - 涉及金钱、部署到生产、发布安装包。

## 网络与代理

- 本机 git 不走系统代理，直连 GitHub 会 `Connection was reset`。**所有联网 git 操作必须显式带代理**：

```powershell
git -c http.proxy=http://127.0.0.1:7897 -c https.proxy=http://127.0.0.1:7897 pull
git -c http.proxy=http://127.0.0.1:7897 -c https.proxy=http://127.0.0.1:7897 push origin main
```

- 若代理端口变化，先用 `Get-NetTCPConnection -State Listen` 查 7897/7890 等端口确认。

## 仓库结构

- 仓库根目录：`E:\261128GJ`（本文件所在位置）
- Unity 工程实际在**嵌套目录** `261128GJ/` 下，所有 Unity 资源路径都要带这个前缀，例如 `261128GJ/Assets/Game/Scripts/`。
- `.gitignore` 已按嵌套布局重锚定（`261128GJ/[Ll]ibrary/` 等）。

## 技术栈

- Unity 6000.5.11f1，uGUI + Input System。
- 游戏代码：`261128GJ/Assets/Game/Scripts/Expedition/`（核心逻辑）、`261128GJ/Assets/Game/Scripts/UI/`（表现层）。
- 规则数据：`261128GJ/Assets/Game/Data/ExpeditionRules.json`（数值改这里，不要硬编码）。
- 测试：`261128GJ/Assets/Tests/EditMode/`、`261128GJ/Assets/Tests/PlayMode/`。

## 架构文档

- 架构文档在 `docs/architecture/`，每个目录有 `INDEX.md` 路由器。
- **不要直接改 `INDEX.md` 或模块文档**，把简短 delta 追加到 `docs/architecture/UNARCHIVED.md` 末尾，由 archivist 归档。

## Unity 相关注意

- Unity 自动生成的 `.meta` 文件要提交（保持 GUID 稳定），不要加进 `.gitignore`。
- 不要提交 `Library/`、`Temp/`、`Logs/`、`Build/`、`UserSettings/`。
- 修改场景（`.unity`）时避免无意义的大 diff，尽量用 Unity 编辑器保存而不是手改 YAML。
