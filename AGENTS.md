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

## 代码规范（强制）

本节是**强制规范**。违反任一条的改动应在 review 中直接打回，不进入 main。

### 1. 层依赖硬约束

唯一允许方向：**Core → Data → Rendering → Gameplay → UI → Bootstrap**；Rendering 与 Gameplay 同为 Data 之后的下游，二者之间不互引。反向引用、跨层跳跃、同层互引一律驳回；测试程序集可引用所有运行时层，但运行时层绝不可引用测试。

| 层 | 目录 | asmdef | 允许引用 | 禁止 |
|----|------|--------|----------|------|
| Core | `261128GJ/Assets/Scripts/Core` | `Expedition.Core` | 仅 BCL + Newtonsoft（仅用于 JSON 序列化特性，禁止 UnityEngine.*） | `UnityEngine.*`、`UnityEditor.*`、任何文件 I/O |
| Data | `261128GJ/Assets/Scripts/Data`、`261128GJ/Assets/Data` | `Expedition.Data` | Core、Newtonsoft 等外部包 | Gameplay / UI / Bootstrap、`UnityEngine.UI`、TMP |
| Rendering | `261128GJ/Assets/Scripts/Rendering` | `Expedition.Rendering` | Core、URP Runtime、Core Runtime | Data / Gameplay / UI / Bootstrap、文件 I/O、`GameObject.Find*`、`Resources.Load` |
| Gameplay | `261128GJ/Assets/Scripts/Gameplay` | `Expedition.Gameplay` | Core、Data、外部包 | UI / Bootstrap、`UnityEngine.UI`、文件 I/O（`ProfileStore` 除外） |
| UI | `261128GJ/Assets/Scripts/UI`、`261128GJ/Assets/Prefabs/UI`、`261128GJ/Assets/Textures/UI` | `Expedition.UI` | Core、Data、Gameplay、Unity.ugui、XTween.Runtime、Unity.InputSystem | Bootstrap、`File.*`、直接写存档 |
| Bootstrap | `261128GJ/Assets/Scripts/Bootstrap`、`261128GJ/Assets/Scenes` | `Expedition.Bootstrap` | 以上全部 + Input System + XTween.Runtime | 持有游戏规则；只允许组装与转发 |

**在「禁止」列方向上新增任何引用，review 必须拒绝，不讨论、不例外。** 命名空间保持 `ExpeditionAnew.Core/.Data/.Rendering/.Gameplay/.UI/.Bootstrap`。Core 允许 `Newtonsoft.Json` 的 attribute/`JsonConvert`，因为 DTO 与存档格式定义在 Core；其他外部包仍禁止。

### 2. 新增脚本必须落在 asmdef 目录内

`.cs` 若不在任一 asmdef 文件夹下，会编译进默认 `Assembly-CSharp`，**静默绕过上述层检查**。新增文件前先确认其目录归属，提交前核对所属 asmdef 的 `references`。

### 3. 数值不写死在代码里

玩法数值一律写 `261128GJ/Assets/Data/Rules/ExpeditionRules.json`；gameplay 代码里的 magic number 合并前必须移入 JSON。物品名称、价值、稀有度只存在于 `261128GJ/Assets/Data/Items/` 的 SO 资产中，**不得出现在 C# 字符串字面量**。

### 4. 物品 ID 稳定性

不得重命名已有物品 id 或 SO 资产文件名——存档按 id 引用，改名即坏档。新物品 = 新增 SO + 目录注册；旧档迁移要显式写迁移逻辑。

### 5. UI 规范

禁止 `GameObject.Find*`，禁止 `Resources.Load`，禁止绝对屏幕坐标（只用 anchor）。所有动画走 `IUiTween`，**除 `UiTween.cs` 外禁止直接调用 XTween**。可复用块一律做成 `261128GJ/Assets/Prefabs/UI/` 下的预制体，不得在代码里拼装。违反者 review 打回。

### 6. 禁止修改 `Assets/ThirdParty/XTween`

仅允许 upstream 兼容修补。重新内置（re-vendor）**必须重新应用三处本地补丁，否则 Editor 停止编译**：
- `Editor/Editor_XTween_Previewer.cs:162` — 静态 `PreviewCount` 属性上移除非法 `[SerializeField]`。
- `Editor/Editor_XTween_PresetsCentral.cs:2362` — Undo 标签中 obsolete 的 `GetInstanceID()` 改为 `gameObject.name`。
- `Runtime/Utilitys/XTween_Dashboard.cs` — `LoadThemes` (`:159`)、`GetXTweenConfigData` (`:317`)、`LoadLiquidStyle` (`:304`) 对缺失的 `XTweenConfigData.json` 加空值保护。

### 7. 预提交自检（4 项，缺一不可）

1. asmdef `references` 仍符合第 1 节表格。
2. Unity 编译 0 error。
3. 目标测试通过（改到哪层跑哪层：EditMode / PlayMode）。
4. 架构 delta 已追加到 `docs/architecture/UNARCHIVED.md`。

### 8. 一次提交一件事

不允许把目录移动、UI 改动和数值调整混在同一个 commit。混提一律打回拆分。

### 9. 可见内容禁止运行时构造（预制体实例化除外）

游戏内一切可见对象必须在**场景**或**预制体资产**里预先存在。运行时只允许对这四类操作：

| 允许 | 说明 |
|------|------|
| `SetActive(true/false)` | 控制显隐，显示数量、门后隐藏等都靠它 |
| 替换贴图 / 材质 / 颜色 | MPB 写 `_MainTex`、`_MainTex_ST`、`_Color` 等，或换材质 |
| 播放帧动画 | 走既有 `SpriteFrameAnimator` / 状态机，不新建对象 |
| `Instantiate(prefab)` | 实例化**已存在的预制体资产**（`Assets/Prefabs/` 下），挂到明确父节点并回收 |

禁止（违反即 review 打回）：

- `new GameObject(...)`、`GameObject.CreatePrimitive(...)`、运行时拼 `MeshFilter` / `MeshRenderer` / `Collider`。
- 用代码构建 UI 层级（`Text` / `Image` / `Button` / `Canvas` / `RectTransform` 节点）。
- 给可视对象 `AddComponent` 补渲染或 UI 组件。
- 引用缺失时用代码兜底生成占位物。**引用为 null 就 `Debug.LogError` 并跳过表现**，不得静默补建。
- 用 `Resources.Load` 拿预制体（与第 5 节一致，仍禁止）。

落地要求：

- 需要可视元素时，先在场景或 `Assets/Prefabs/` 下做好资产，再用 `[SerializeField]` 引用注入；序列化字段在 Inspector 里可见、可手调位置。
- 场景摆放决定位置与缩放，代码里的坐标/缩放数值只能作为**可选自动排布兜底**，且必须默认关闭。
- 例外只有非可见的诊断对象（如截图用的临时 `RenderTexture` / 临时相机参数覆盖），必须 `finally` 还原或释放。

判例：`BattleStageView` 的 3 个怪物槽位与血条必须引用场景里的 `/Game/P1/Enemy1` 等占位节点；`StageProgressView` 若在运行时拼标签与符号，属违规，须改为场景占位。

## 架构文档

- 架构文档在 `docs/architecture/`，每个目录有 `INDEX.md` 路由器。
- **不要直接改 `INDEX.md` 或模块文档**，把简短 delta 追加到 `docs/architecture/UNARCHIVED.md` 末尾，由 archivist 归档。

## 架构文档维护格式约定

本节是**强制规范**。写架构文档前先读这一节；不符合格式的提交要打回。

### 1. 目录结构

```
docs/architecture/
├── INDEX.md                 # 根路由
├── UNARCHIVED.md            # delta 暂存区（唯一允许随手写的文件）
├── <area>/INDEX.md          # 领域路由
├── <area>/<module>.md       # 叶子文档（真实内容在这里）
└── <area>/<sub>/INDEX.md    # 需要时再分层
```

- **每个目录必须有 `INDEX.md`**，包括根目录和所有子目录。
- `INDEX.md` 只做路由，**不写内容**：不放实现细节、不放代码、不放结论。
- 内容只写在叶子文档里。叶子文档可以有多层，但每层都要有 INDEX 指下去。
- 新增一个模块 = 新增一个叶子文档 + 在上级 `INDEX.md` 里加一行。

### 2. `INDEX.md` 格式

固定模板，照抄结构，不要自创表头：

```markdown
# <区域名>

> Router only. <一句话说明这一层覆盖什么，以及依赖边界>

| Module | Covers | Doc |
|--------|--------|-----|
| <模块名> | <一句话职责> | <文件名>.md |
```

硬性要求：

- 第一行必须是 `# <标题>`。
- 第二段必须是 `> Router only.` 开头的引用块。
- 表格列固定为 `Module` / `Covers` / `Doc`，列顺序不可改。
- `Covers` 一个模块一行、一个短句，不复述内容、不展开细节。
- `Doc` 必须是相对本目录的文件名，不带路径前缀。

### 3. 叶子文档（模块文档）必填字段

固定小节顺序，**一个都不能少**；没内容就写「无」，不要删小节：

| 小节 | 必填内容 |
|------|----------|
| `# 标题` | 模块名 |
| `> last-verified:` | 校验的 commit + 日期，例如 `be64573 @ 2026-12-01` |
| `## 职责范围` | 这个模块负责什么、**不负责什么**（边界比功能更重要） |
| `## 关键路径` | 相关文件，带 `261128GJ/` 前缀 |
| `## 核心符号` | 关键类型/方法，**必须带 `file:line`** 锚点 |
| `## 依赖关系` | 上游（In）和下游（Out），写模块路径而不是类名列表 |
| `## 数据与配置` | 读写的配置文件、存档格式、常量来源 |
| `## 已知约束 / 坑` | 反直觉行为、硬编码、改动的连带影响 |
| `## Links` | `Parent: INDEX.md` |

填写要求：

- `## 核心符号` 里的每个符号都要能跳转，写成 `ExpeditionGame.cs:26` 这种形式。
- `## 已知约束 / 坑` 是最有价值的一节，写「改了会炸什么」而不是「代码做了什么」。
- 不要重复 `INDEX.md` 已经说过的一句话职责。
- 代码改动后，**同步更新该文档的 `last-verified`**，否则读者无法判断文档是否过期。

示例（只示范格式，不要求照抄内容）：

```markdown
# ProfileStore

> last-verified: be64573 @ 2026-12-01

## 职责范围
拥有本地存档文件的读写与备份生命周期；不做规则计算。

## 关键路径
- `261128GJ/Assets/Game/Scripts/Expedition/ProfileStore.cs`

## 核心符号
- `ProfileStore.Load` (`ProfileStore.cs:20`) — 缺失文件返回新档，损坏文件隔离为 `.corrupt`
- `ProfileStore.Save` (`ProfileStore.cs:46`) — 临时文件 + `File.Replace` 原子写

## 依赖关系
- 上游: expedition/State, expedition/Rules
- 下游: ui/Session, tests/EditMode

## 数据与配置
- `expedition-v1.json`（正式）、`.bak`（上次有效）、`.corrupt`（隔离）

## 已知约束 / 坑
- `Load` 不会静默恢复，调用方必须捕获 `InvalidDataException`。

## Links
- Parent: INDEX.md
```

### 4. Delta 暂存规则

- 可写文档的 agent **只能**往 `docs/architecture/UNARCHIVED.md` 末尾追加 delta。
- **绝不直接改 `INDEX.md` 或叶子文档**（archivist 除外）。
- 只读 agent 不写文件，把 delta 内容放进报告里，由调用方转交。
- 一个 delta 对应一次改动，写完就结束，不要顺手改别的条目。

Delta 条目模板（字段名固定，顺序固定）：

```markdown
## Delta: <一句话标题>
- Task/source: <任务来源，例如交接稿章节 / issue / 分支 commit>
- Affected paths: <仓库相对路径，逗号分隔>
- Change: <实际改了什么，2–4 句，写结论不写过程>
- Verification: <如何验证的 + 结果，例如「32 项 EditMode 通过」>
```

硬性要求：

- delta 必须**短、事实性**，不写长篇总结、不贴大段代码。
- `Affected paths` 用仓库相对 POSIX 路径，带 `261128GJ/` 前缀。
- 没有验证就不要写 `Verification`，写「未验证 + 原因」，不要编造。

### 5. 归档责任

- **只有 archivist 可以**把 delta 并入 `INDEX.md` / 叶子文档，并从 `UNARCHIVED.md` 删除已归档条目。
- 归档后必须校验结构完整：每个目录仍有 `INDEX.md`，`INDEX.md` 仍然只做路由。
- 归档时如果发现 delta 与现状冲突，以源码为准，并在 delta 里标注「已与源码核对」。
- `UNARCHIVED.md` 只保留未归档内容，不要堆积成变更历史。

### 6. 编码

- 所有架构文档必须是 **UTF-8 无 BOM**；中文直接写字面 UTF-8 字符，不要用 `\uXXXX` 转义。
- 历史遗留的 `UNARCHIVED.md` 曾因编码问题出现大量乱码（连续问号、替换字符），**这是反例**。
- 触碰任何架构文档时，如果看到连续问号或 Unicode 替换字符，**顺手修好**再提交。

### 7. 路径写法

- 架构文档里一律用**仓库相对 POSIX 路径**：`261128GJ/Assets/Game/Scripts/...`。
- 不要写绝对路径（`E:\...`）、不要写 Unity 工程相对路径（漏掉 `261128GJ/` 前缀会指向错误的目录）。
- 引用代码符号用 `文件名:行号`，例如 `ExpeditionSession.cs:141`，不要只写类名。

## Unity 相关注意

- Unity 自动生成的 `.meta` 文件要提交（保持 GUID 稳定），不要加进 `.gitignore`。
- 不要提交 `Library/`、`Temp/`、`Logs/`、`Build/`、`UserSettings/`。
- 修改场景（`.unity`）时避免无意义的大 diff，尽量用 Unity 编辑器保存而不是手改 YAML。
