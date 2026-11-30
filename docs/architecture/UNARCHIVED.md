
## Delta: gitignore re-anchoring for nested Unity project
- Task/source: repo-root .gitignore for a git root that contains the Unity project in a nested folder.
- Affected paths: E:\261128GJ\.gitignore (new), E:\261128GJ\docs\.gitignore (deleted). No symbols (config only).
- Change: Unity template copied verbatim and re-anchored — all leading-/ (Unity-project-root) patterns prefixed with 261128GJ/ (21 patterns), header note updated to state project lives under 261128GJ/, added prefix-explainer comment, added *.slnx to generated solution/project ignores. Non-anchored patterns untouched.
- Verification: Select-String '^/' on new file -> 0 matches; 21 lines prefixed with 261128GJ/; no double prefix (261128GJ/261128GJ = 0); Test-Path docs\.gitignore = False; root contains only .gitignore. No git commands run.

## Delta: 单次远征阶段 A 预览
- Task/source: 《明日远征》Unity 单次远征开发交接，阶段 A。
- Affected paths: `261128GJ/Assets/Game/Scenes/ExpeditionPreview.unity`、`261128GJ/Assets/Game/Scripts/UI/`、`261128GJ/Assets/Tests/`。
- Change: 独立预览场景使用 uGUI 和 Input System。`PortraitSafeArea` 负责安全区适配，`PageNavigator` 管理三页导航，`PageScrollRect` 区分 P2 的纵向滚动与横向切页。
- Verification: Unity 6000.5.11f1 编译无错误或警告，14 项 EditMode 测试和 1 项 PlayMode 测试通过。Unity Game View 验证 540×960 和 540×1170，Console 无错误。

## Delta: 单次远征可玩流程
- Task/source: 单次远征交接稿阶段 B–F，负责人确认默认启动场景、版本化本地 JSON 和原型数值。
- Affected paths: `Assets/Game/Scripts/Expedition/`、`Assets/Game/Scripts/UI/`、`Assets/Game/Data/ExpeditionRules.json`、`Assets/Game/Scenes/ExpeditionPreview.unity` 和 `ProjectSettings/EditorBuildSettings.asset`（相对 Unity 工程目录）。
- Change: `ExpeditionGame` 推进攻击计时、掉落、结算与成长，`ProfileStore` 校验和替换本地存档。默认启动场景中的 `ExpeditionSession` 连接 P1–P3、音频和应用生命周期。`LootGrid` 展示背包与结算物品。
- Verification: Windows 上使用 Unity 6000.5.11f1 对项目副本运行 Test Runner，32 项 EditMode 和 4 项 PlayMode 测试通过。覆盖重载同一场战斗、击败首领并用奖励升级、撤离保留战利品、损坏存档恢复和 80 格背包滚动。此版本对应 `f33e206` 的单次远征交接范围。

## Delta: 可下载的 Windows 基础试玩版
- Source: 主分支 `6641fa8` 的交接稿和 HTML 示意稿。
- Change: `ExpeditionGame` 支持大关节点、跨层推进、自动消耗药水及装备替换。新增 `ExpeditionChoices` 管理去留、装备对比和物品详情。`LootGrid` 提供六列背包和仓库格区。旧存档缺少的新字段使用默认值。
- Verification: Unity 6000.5.11f1 的 32 项 EditMode 和 5 项 PlayMode 测试通过，Windows x64 构建成功。

## Delta: 单次远征交接稿试玩更新
- 来源为主分支 `6641fa8` 的交接稿。P1 增加五小关进度、时间和收益页眉、回家后的上趟结果。物品信息按双列显示，新增配置校验。
- P3 音量直接调节背景音乐。音效与震动开关保存本机偏好，供后续内容使用。旧档缺少这些字段时按默认值加载。
- Unity 6000.5.11f1 隔离工程通过 32 项 EditMode 和 6 项 PlayMode 测试，覆盖结算记录与设置存档。
