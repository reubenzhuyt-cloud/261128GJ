# UNARCHIVED

> 本文件只暂存「待归档」的架构变更 delta。archivist 归档后必须删除对应条目。
> 不要在这里堆积历史记录——历史应已并入 `INDEX.md` / 模块文档。
>
> 追加 delta 的格式见 `AGENTS.md` 的 `## 架构文档维护格式约定`。
> 2026-12-04 归档核对（HEAD `36ae86e`）：此前 21 条 Blocked delta 已逐条与 HEAD 源码核对并并入叶子文档；下列 2 条对应 HEAD **之后**的工作区改动（`git status` 仍有 3 改 1 新增），不能写成 `36ae86e` 的已验证事实，故保留。

## Delta: DropDownView 池化复用清空 MPB 贴图（无图标物品不再残留上一件）

- Task/source: 用户放行修复「g1–g9 无 icon 的物品复用掉落物实例时露出上一件掉落物贴图」
- Affected paths: `261128GJ/Assets/Scripts/UI/Common/DropDownView.cs`, `261128GJ/Assets/Tests/EditMode/DropDownViewTests.cs`
- Change: 工作区新增私有 `DropDownView.ClearIcon()`（`GetPropertyBlock` → `block.Clear()` → `SetPropertyBlock`），`ApplyIcon` 的 `icon == null` 分支与 `HideNow` 均先调用它。`MaterialPropertyBlock.SetTexture(id, null)` 在 6000.5.5f1 抛 `ArgumentNullException`，复位必须走 `block.Clear()`。HEAD 的 `DropDownView.ApplyIcon` (`DropDownView.cs:90`) 仍只告警保留旧覆盖，HEAD 无 `DropDownViewTests.cs`。
- Verification: 镜像工程 EditMode 546/0、PlayMode 10/10（来自 delta 原始记录）；已用 `git show HEAD:...` 与 `git status` 核对：改动未提交。
- 未归档原因: 工作区改动未提交，不能并入以 `36ae86e` 为 stamp 的 `ui/floating-text.md`；HEAD 现状已在该文档记录。

## Delta: 怪物/喝药帧动画接入场景

- Task/source: 用户任务「把已导入的怪物/喝药动画接进场景」（2026-12-04）
- Affected paths: `261128GJ/Assets/Scenes/ExpeditionPreview.unity`, `261128GJ/Assets/Data/Animations/PlayerAnimationLibrary.asset`
- Change: 工作区给三个 `Enemy1*` 槽位挂 `SpriteFrameAnimator` 并接进 `BattleStageView.slots[0..2].animator`、填 `monsterAppearances`/`monsterSeed`、令 `GameBootstrapper.monsterAppearancePool` 指向 `MonsterAppearanceList.asset`，并给 Player 状态机增加 `Drink` binding、`PlayerAnimationLibrary` 追加 drink clip。HEAD 三者仍为空引用：场景 `animator: {fileID: 0}` (`ExpeditionPreview.unity:1943`/`:1955`/`:1967`)、`monsterAppearancePool: {fileID: 0}` (`:17105`)、无 `state: 4` binding，`PlayerAnimationLibrary.asset` 无 drink clip。
- Verification: delta 原始记录为 recompile 0 error / 0 warning + PlayMode 实跑外观池与三种 clip 播放；`git diff --stat` 确认这 2 个文件未提交。
- 未归档原因: 场景与资产改动未提交；HEAD 现状已并入 `ui/world-frame-animation.md` / `bootstrap/composition-root.md`，待提交后再归档。
