# Nested Layout

> last-verified: f5b892f @ 2026-12-02

## 职责范围
维护 git 根与 Unity 工程根的路径差异，以及 `Assets/` 顶层布局与层间依赖方向。不负责具体程序集引用清单（见 repo/asmdefs.md），不负责忽略规则（见 repo/ignore-rules.md）。

## 关键路径
- `261128GJ/` — Unity 工程根（git 根为其上一级）
- `261128GJ/Assets/Scenes/` — `ExpeditionPreview.unity`（双 Canvas，见 bootstrap/scene.md）、`SampleScene.unity`
- `261128GJ/Assets/Scripts/` — 五个运行时层目录：`Core/`、`Data/`、`Gameplay/`、`UI/`、`Bootstrap/`
- `261128GJ/Assets/Data/` — `Rules/ExpeditionRules.json`、`Items/*.asset`（20 个 SO）
- `261128GJ/Assets/Prefabs/UI/` — 13 个 UI 预制体（清单见 ui/prefabs.md）
- `261128GJ/Assets/Textures/UI/` — UI 贴图目录
- `261128GJ/Assets/ThirdParty/XTween/` — 内置第三方（见 repo/third-party.md）
- `261128GJ/Assets/Tests/EditMode/`、`261128GJ/Assets/Tests/PlayMode/` — 测试

## 核心符号
- 五个已编译的运行时 asmdef — `Expedition.Core` / `.Data` / `.Gameplay` / `.UI` / `.Bootstrap`（引用边见 repo/asmdefs.md）。
- 命名空间 `ExpeditionAnew.Core/.Data/.Gameplay/.UI/.Bootstrap`，与层一一对应。
- `EditorBuildSettings.asset` (`261128GJ/ProjectSettings/EditorBuildSettings.asset:8`) — `Assets/Scenes/ExpeditionPreview.unity` 为 index 0，`SampleScene.unity` 为 index 1。

## 依赖关系
- 上游: 无。
- 下游: 全部架构文档与跨仓库命令；本页决定每个路径如何书写。

## 数据与配置
- 无配置文件；布局由 Unity 目录约定与 asmdef 位置决定。
- 数值只进 `261128GJ/Assets/Data/Rules/ExpeditionRules.json`；物品定义在 `Assets/Data/Items/` 的 SO 中，id 必须稳定（存档引用）。

## 已知约束 / 坑
- `261128GJ/Assets/Game/` 已从磁盘删除；旧路径不得再出现在任何新文档或命令中。
- 新增运行时文件必须落在某个 asmdef 目录内，否则会编译进默认程序集、层检查失效。
- Core 使用 `Newtonsoft.Json`（DTO 与存档格式定义在 Core）；AGENTS.md 的 Core 规则已显式允许 attribute/`JsonConvert`，但禁止 `UnityEngine.*`。
- PlayMode 测试正按新 UI 迁移中，尚未通过；不得声称 PlayMode 全绿。
- 迁移后实测（审计数据）：5 个 asmdef 编译通过、13 个预制体存在、35/35 EditMode 通过、0 compile error / warning；Core 无 `UnityEngine`、Data/Gameplay 无 `UnityEngine.UI`/TMPro、无 `GameObject.Find`/`Resources.Load`/`GetInstanceID`、`ProfileStore` 仍原子。

### 边界与依赖方向契约

唯一允许方向：**Core → Data → Gameplay → UI → Bootstrap**。箭头不可反向，
同层之间不可互相引用；测试可被任意层观察，但绝不能被运行时层引用。

| 层 | 物理位置 | asmdef | 允许引用 | 硬性禁止 |
|----|----------|--------|----------|----------|
| Core | 261128GJ/Assets/Scripts/Core | Expedition.Core | BCL + Newtonsoft（序列化特性） | 任何 `UnityEngine.*` / `UnityEditor.*`；任何文件 I/O |
| Data | 261128GJ/Assets/Scripts/Data + 261128GJ/Assets/Data | Expedition.Data | Core、Newtonsoft | Gameplay / UI / Bootstrap；`UnityEngine.UI` / TextMeshPro |
| Gameplay | 261128GJ/Assets/Scripts/Gameplay | Expedition.Gameplay | Core、Data、外部包 | UI / Bootstrap；`UnityEngine.UI`；除 profile-store 外的文件 I/O |
| UI | 261128GJ/Assets/Scripts/UI + 261128GJ/Assets/Prefabs + 261128GJ/Assets/Textures | Expedition.UI | Core、Data、Gameplay、Unity.ugui、XTween.Runtime | Bootstrap；`File.*`；直接写存档 |
| Bootstrap | 261128GJ/Assets/Scripts/Bootstrap + 261128GJ/Assets/Scenes | Expedition.Bootstrap | Core、Data、Gameplay、UI、Unity.ugui | 持有游戏规则（只能组装与转发） |

机器可检（每次结构变更后必须全部通过）：
1. 各 `.asmdef` 的 `references` 必须是上表「允许引用」的子集；外部包单列白名单。
2. `rg -n "UnityEngine|UnityEditor" 261128GJ/Assets/Scripts/Core` → 空。
3. `rg -n "ExpeditionAnew\.(Gameplay|UI|Bootstrap)" 261128GJ/Assets/Scripts/Data` → 空。
4. `rg -n "ExpeditionAnew\.(UI|Bootstrap)" 261128GJ/Assets/Scripts/Gameplay` → 空。
5. `rg -n "ExpeditionAnew\.Bootstrap|System\.IO\.(File|Directory)" 261128GJ/Assets/Scripts/UI` → 空（例外：legacy `ExpeditionSession.cs:75` 的 `File.Exists`，见「已知债务」）。

每次结构变更后执行（命令在仓库根运行；最近一次审计结果 35/35 EditMode 通过、0 error / 0 warning）：
1. `git diff -- '*.asmdef'` — 逐条核对 `references` 是上表「允许引用」的子集。
2. `rg -n "UnityEngine|UnityEditor" 261128GJ/Assets/Scripts/Core` — 必须为空。
3. `rg -n "ExpeditionAnew\.(Gameplay|UI|Bootstrap)" 261128GJ/Assets/Scripts/Data` — 必须为空。
4. `rg -n "ExpeditionAnew\.(UI|Bootstrap)" 261128GJ/Assets/Scripts/Gameplay` — 必须为空。
5. `rg -n "ExpeditionAnew\.Bootstrap|System\.IO\.(File|Directory)" 261128GJ/Assets/Scripts/UI` — 必须为空（legacy 例外见下）。
6. Unity 批处理编译 + EditMode 测试 — 最近审计：0 error / 0 warning、35/35 EditMode 通过；PlayMode 迁移中，暂不作为通过门槛。

### 已知债务

- **Legacy UI 待删除**（仍绑定在 `ExpeditionPreview.unity` 中，新 UI 上线后统一移除）：`261128GJ/Assets/Scripts/UI/ExpeditionSession.cs`（第 75 行 `File.Exists` 违反 UI「禁止 `File.*`」规则，属过渡态）、`ExpeditionChoices.cs`、`LootGrid.cs`、`CombatPortrait.cs`、`PageNavigator.cs`、`PageScrollRect.cs`、`PortraitSafeArea.cs`、`DailyExpeditionControls.cs`。
- **平衡常量仍硬编码在代码里**（应移入 `ExpeditionRules.json`）：
  - `261128GJ/Assets/Scripts/Gameplay/DailyExpedition.cs` — `:75`、`:76`、`:192`、`:203`、`:243`、`:336`、`:337`、`:338`、`:339`、`:340`、`:341`、`:359`、`:360`、`:361`、`:362`、`:386`、`:419`。
  - `261128GJ/Assets/Scripts/Gameplay/ExpeditionGame.cs` — `:36`、`:118`、`:135`、`:192`。
- 测试债务：PlayMode 测试按 legacy UI 编写，正在迁移；当前以离线 csc/批处理验证为主。

## Links
- Parent: INDEX.md
