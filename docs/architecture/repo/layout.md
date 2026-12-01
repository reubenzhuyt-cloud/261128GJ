# Nested Layout

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
维护 git 根与 Unity 工程根的路径差异，以及 `Assets/` 顶层布局与层间依赖方向。不负责具体程序集引用清单（见 repo/asmdefs.md），不负责忽略规则（见 repo/ignore-rules.md）。

## 关键路径
- `261128GJ/` — Unity 工程根（git 根为其上一级）
- `261128GJ/Assets/Scenes/` — 场景；`ExpeditionPreview.unity`、`SampleScene.unity`
- `261128GJ/Assets/Scripts/` — 运行时代码，按 `Core/`、`Gameplay/`、`UI/` 分层
- `261128GJ/Assets/Data/` — `Rules/ExpeditionRules.json`、`Items/*.asset`
- `261128GJ/Assets/Prefabs/UI/` — UI 预制体目录（当前为空）
- `261128GJ/Assets/Textures/UI/` — UI 贴图目录（当前为空）
- `261128GJ/Assets/ThirdParty/XTween/` — 内置第三方（见 repo/third-party.md）
- `261128GJ/Assets/Tests/EditMode/`、`261128GJ/Assets/Tests/PlayMode/` — 测试

## 核心符号
- `Expedition.Core.asmdef` (`261128GJ/Assets/Scripts/Core/Expedition.Core.asmdef:1`) — 当前仍为 `rootNamespace: ExpeditionAnew`、`references: []`。
- `Expedition.Navigation.asmdef` (`261128GJ/Assets/Scripts/UI/Expedition.Navigation.asmdef:2`) — 当前引用 `Unity.ugui`、`Expedition.Core`；拆层未完成。
- `EditorBuildSettings.asset` (`261128GJ/ProjectSettings/EditorBuildSettings.asset:8`) — `Assets/Scenes/ExpeditionPreview.unity` 为 index 0，`SampleScene.unity` 为 index 1。

## 依赖关系
- 上游: 无。
- 下游: 全部架构文档与跨仓库命令；本页决定每个路径如何书写。

## 数据与配置
- 无配置文件；布局由 Unity 目录约定与 asmdef 位置决定。

## 已知约束 / 坑
- `261128GJ/Assets/Game/` 已从磁盘删除；旧路径不得再出现在任何新文档或命令中。
- 新目录布局已落到磁盘但尚未提交、也尚未完成首次编译；本页按「未提交迁移」标记，后续编译通过后需重新校验所有引用。
- asmdef 拆分由另一 agent 进行中：目标为 `Expedition.Core` / `.Data` / `.Gameplay` / `.UI` / `.Bootstrap`，命名空间分离为 `ExpeditionAnew.Core/.Data/.Gameplay/.UI`。**当前磁盘上尚未完成**，下方契约描述的是目标态。
- 新增运行时文件必须落在某个 asmdef 目录内，否则会编译进默认程序集。
- `Expedition.Bootstrap` 目前是空程序集（`Assets/Scripts/Bootstrap/` 暂无脚本），Unity 可能给出空程序集警告；这是预期的，等 Bootstrap 脚本落地后自然消失，不要为此删 asmdef。
- 目录与程序集刚迁移，尚未完成首次编译验证；下方命令是结构变更后的强制自检。

### 边界与依赖方向契约

唯一允许方向：**Core → Data → Gameplay → UI → Bootstrap**。箭头不可反向，
同层之间不可互相引用；测试可被任意层观察，但绝不能被运行时层引用。

| 层 | 物理位置 | asmdef | 允许引用 | 硬性禁止 |
|----|----------|--------|----------|----------|
| Core | 261128GJ/Assets/Scripts/Core | Expedition.Core | 仅 BCL | 任何 `UnityEngine.*` / `UnityEditor.*`；任何文件 I/O |
| Data | 261128GJ/Assets/Scripts/Data + 261128GJ/Assets/Data | Expedition.Data | Core、外部包（Newtonsoft） | Gameplay / UI / Bootstrap；`UnityEngine.UI` / TextMeshPro |
| Gameplay | 261128GJ/Assets/Scripts/Gameplay | Expedition.Gameplay | Core、Data、外部包 | UI / Bootstrap；`UnityEngine.UI`；除 profile-store 外的文件 I/O |
| UI | 261128GJ/Assets/Scripts/UI + 261128GJ/Assets/Prefabs + 261128GJ/Assets/Textures | Expedition.UI | Core、Data、Gameplay、Unity.ugui、Unity.TextMeshPro、XTween.Runtime | Bootstrap；直接 `File.*` / 直接改存档 |
| Bootstrap | 261128GJ/Assets/Scripts/Bootstrap + 261128GJ/Assets/Scenes | Expedition.Bootstrap | 以上全部 + Input System + XTween.Runtime | 持有游戏规则（只能组装与转发） |

机器可检（每次结构变更后必须全部通过）：
1. 各 `.asmdef` 的 `references` 必须是上表「允许引用」的子集；外部包单列白名单。
2. `rg -n "UnityEngine|UnityEditor" 261128GJ/Assets/Scripts/Core` → 空。
3. `rg -n "ExpeditionAnew\.(Gameplay|UI|Bootstrap)" 261128GJ/Assets/Scripts/Data` → 空。
4. `rg -n "ExpeditionAnew\.(UI|Bootstrap)" 261128GJ/Assets/Scripts/Gameplay` → 空。
5. `rg -n "ExpeditionAnew\.Bootstrap|System\.IO\.(File|Directory)" 261128GJ/Assets/Scripts/UI` → 空。

已知前提：命名空间已分离为 `ExpeditionAnew.Core/.Data/.Gameplay/.UI`，Bootstrap 暂无脚本；
空程序集警告属预期（见上）。新增运行时文件必须落在某个 asmdef 目录内，否则编译进默认程序集、引用校验失效。

每次结构变更后执行（全部必须通过，命令在仓库根运行）：
1. `git diff -- '*.asmdef'` — 逐条核对 `references` 是上表「允许引用」的子集。
2. `rg -n "UnityEngine|UnityEditor" 261128GJ/Assets/Scripts/Core` — 必须为空。
3. `rg -n "ExpeditionAnew\.(Gameplay|UI|Bootstrap)" 261128GJ/Assets/Scripts/Data` — 必须为空。
4. `rg -n "ExpeditionAnew\.(UI|Bootstrap)" 261128GJ/Assets/Scripts/Gameplay` — 必须为空。
5. `rg -n "ExpeditionAnew\.Bootstrap|System\.IO\.(File|Directory)" 261128GJ/Assets/Scripts/UI` — 必须为空。
6. Unity 批处理编译 + EditMode / PlayMode 测试 — 0 error、测试全通过；本页尚未记录一次迁移后的实测结果。

## Links
- Parent: INDEX.md
