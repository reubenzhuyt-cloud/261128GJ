# Nested Layout

> last-verified: 工作区 @ 2026-12-04

## 职责范围
维护 git 根与 Unity 工程根的路径差异，以及 `Assets/` 顶层布局与层间依赖方向。不负责具体程序集引用清单（见 repo/asmdefs.md），不负责忽略规则（见 repo/ignore-rules.md）。

## 关键路径
- `261128GJ/` — Unity 工程根（git 根为其上一级）
- `261128GJ/Assets/Scenes/` — `ExpeditionPreview.unity`（4 场景根，见 bootstrap/scene.md）、`SampleScene.unity`
- `261128GJ/Assets/Scripts/` — 六个运行时层目录：`Core/`、`Data/`、`Rendering/`、`Gameplay/`、`UI/`、`Bootstrap/`；`UI/` 根目录无 `.cs`，脚本都在子目录
- `261128GJ/Assets/Data/` — `Rules/ExpeditionRules.json`（含 `daily` 五分组）、`Items/*.asset`（76 = 75 物品 SO + 目录）
- `261128GJ/Assets/Prefabs/UI/` — 11 个 UI 预制体（清单见 ui/prefabs.md）
- `261128GJ/Assets/Editor/` — `Expedition.Editor` 工具程序集（编译探针/测试套件/截图入口）
- `261128GJ/Assets/ThirdParty/XTween/` — 内置第三方；配置文件在 `Assets/SevenStrikeModules/XTween/Resources/Config/`（见 repo/third-party.md）
- `261128GJ/Assets/Tests/EditMode/`、`261128GJ/Assets/Tests/PlayMode/` — 测试

## 核心符号
- 六个已编译的运行时 asmdef — `Expedition.Core` / `.Data` / `.Rendering` / `.Gameplay` / `.UI` / `.Bootstrap`（引用边见 repo/asmdefs.md）；另有 Editor-only 的 `Expedition.Editor`。
- 命名空间 `ExpeditionAnew.Core/.Data/.Rendering/.Gameplay/.UI/.Bootstrap`，与层一一对应。
- `EditorBuildSettings.asset` (`261128GJ/ProjectSettings/EditorBuildSettings.asset:8`) — `Assets/Scenes/ExpeditionPreview.unity` 为 index 0，`SampleScene.unity` 为 index 1。

## 依赖关系
- 上游: 无。
- 下游: 全部架构文档与跨仓库命令；本页决定每个路径如何书写。

## 数据与配置
- 无配置文件；布局由 Unity 目录约定与 asmdef 位置决定。
- 数值只进 `261128GJ/Assets/Data/Rules/ExpeditionRules.json`；物品定义在 `Assets/Data/Items/` 的 SO 中，id 必须稳定（存档引用）。
- XTween 配置文件 `Assets/SevenStrikeModules/XTween/Resources/Config/XTweenConfigData.json` 必须存在，否则场景中的 `XTween Manager` 在 Awake 抛 NRE。

## 已知约束 / 坑
- `261128GJ/Assets/Game/` 已从磁盘删除；旧路径不得再出现在任何新文档或命令中。
- 新增运行时文件必须落在某个 asmdef 目录内，否则会编译进默认程序集、层检查失效。
- Core 使用 `Newtonsoft.Json`（DTO 与存档格式定义在 Core）；AGENTS.md 的 Core 规则已显式允许 attribute/`JsonConvert`，但禁止 `UnityEngine.*`。
- 当前实测（主工作区实机，2026-12-04，unitymaster / Unity Editor MCP）：0 compile error / 0 warning；EditMode 546/546、PlayMode 10/10 通过；`missingScripts = 0`；11 个预制体存在。

### 边界与依赖方向契约

唯一允许方向：**Core → Data → Rendering → Gameplay → UI → Bootstrap**。箭头不可反向，
同层之间不可互相引用；Rendering 与 Gameplay 同为 Data 下游、彼此不互引；测试可被任意层观察，但绝不能被运行时层引用。

| 层 | 物理位置 | asmdef | 允许引用 | 硬性禁止 |
|----|----------|--------|----------|----------|
| Core | 261128GJ/Assets/Scripts/Core | Expedition.Core | BCL + Newtonsoft（序列化特性） | 任何 `UnityEngine.*` / `UnityEditor.*`；任何文件 I/O |
| Data | 261128GJ/Assets/Scripts/Data + 261128GJ/Assets/Data | Expedition.Data | Core、Newtonsoft | Gameplay / UI / Bootstrap；`UnityEngine.UI` / TextMeshPro |
| Rendering | 261128GJ/Assets/Scripts/Rendering | Expedition.Rendering | Core、URP Runtime、Core Runtime | Data / Gameplay / UI / Bootstrap；文件 I/O；`GameObject.Find*` / `Resources.Load` |
| Gameplay | 261128GJ/Assets/Scripts/Gameplay | Expedition.Gameplay | Core、Data、外部包 | UI / Bootstrap；`UnityEngine.UI`；除 profile-store 外的文件 I/O |
| UI | 261128GJ/Assets/Scripts/UI + 261128GJ/Assets/Prefabs + 261128GJ/Assets/Textures | Expedition.UI | Core、Data、Gameplay、Unity.ugui、XTween.Runtime、Unity.InputSystem | Bootstrap；`File.*`；直接写存档 |
| Bootstrap | 261128GJ/Assets/Scripts/Bootstrap + 261128GJ/Assets/Scenes | Expedition.Bootstrap | 以上全部 + Input System + XTween.Runtime | 持有游戏规则（只允许组装与转发） |
| Editor（工装） | 261128GJ/Assets/Editor | Expedition.Editor | 以上全部 + TestAssemblies | 进入 Player 构建 |

机器可检（每次结构变更后必须全部通过）：
1. 各 `.asmdef` 的 `references` 必须是上表「允许引用」的子集；外部包单列白名单。
2. `rg -n "UnityEngine|UnityEditor" 261128GJ/Assets/Scripts/Core` → 空。
3. `rg -n "ExpeditionAnew\.(Gameplay|UI|Bootstrap)" 261128GJ/Assets/Scripts/Data` → 空。
4. `rg -n "ExpeditionAnew\.(UI|Bootstrap)" 261128GJ/Assets/Scripts/Gameplay` → 空。
5. `rg -n "ExpeditionAnew\.Bootstrap|System\.IO\.(File|Directory)" 261128GJ/Assets/Scripts/UI` → 空。
6. `rg -n "PageNavigator|PageScrollRect|ExpeditionSession|ExpeditionChoices|LootGrid|PortraitSafeArea" 261128GJ/Assets/Scripts/UI` → 空（legacy 已删除）。

每次结构变更后执行（命令在仓库根运行；最近一次主工作区实机实测：0 error / 0 warning、EditMode 546/546、PlayMode 10/10）：
1. `git diff -- '*.asmdef'` — 逐条核对 `references` 是上表「允许引用」的子集。
2. `rg -n "UnityEngine|UnityEditor" 261128GJ/Assets/Scripts/Core` — 必须为空。
3. `rg -n "ExpeditionAnew\.(Gameplay|UI|Bootstrap)" 261128GJ/Assets/Scripts/Data` — 必须为空。
4. `rg -n "ExpeditionAnew\.(UI|Bootstrap)" 261128GJ/Assets/Scripts/Gameplay` — 必须为空。
5. `rg -n "ExpeditionAnew\.Bootstrap|System\.IO\.(File|Directory)" 261128GJ/Assets/Scripts/UI` — 必须为空。
6. 主工作区实机编译 + EditMode / PlayMode 测试 + 截图 — 由 unitymaster 通过 Unity Editor MCP 在打开的工程上执行，0 error / 0 warning、EditMode 546/546 + PlayMode 10/10 通过；主工程 Editor 打开时不跑 batchmode，不再同步镜像工程。

## Links
- Parent: INDEX.md