# UNARCHIVED

> 本文件只暂存「待归档」的架构变更 delta。archivist 归档后必须删除对应条目。
> 不要在这里堆积历史记录——历史应已并入 `INDEX.md` / 模块文档。
>
> 追加 delta 的格式见 `AGENTS.md` 的 `## 架构文档维护格式约定`。


## Delta: P1 battle area rebuilt as a painted side-view scene
- Task/source: 用户反馈“P1 中间太像软件，要固定战斗背景、左角色右怪物、UI 覆盖”。
- Affected paths: docs/ui/expedition-anew-ui-mockup.html, docs/Expedition Anew(明日远征)-Unity单次远征开发交接.md
- Change: P1 战斗区由浅色横条改为 250px 高固定背景战斗画面（天空/残垣/山脊/石板地面/双层雾/暗角），角色在左持剑、怪物在右，血条面板与房间 chip 改为覆盖层；新增挥剑关键帧（26°→-26°→104°→128°）、斩击白光、怪物冲撞与受击提亮。交接文档同步 2.1.1 视觉方向、2.2.2 三层结构、阶段 D 验收与 7.1 交付清单。
- Verification: node --check 通过；Edge headless 实测场景 428×250、角色与怪物底边同为 y=333、HP 面板居中不遮挡、格区 65×65×42 格无滚动条。

## Delta: P1 场景页签与物品目录资产
- Task/source: 朱应曈的 P1 排版与 ScriptableObject 物品注册建议，飞书 §4、§7，Unity 交接稿 §2.2
- Affected paths: 261128GJ/Assets/Game/Scenes/ExpeditionPreview.unity, 261128GJ/Assets/Game/Data/ExpeditionItemCatalog.asset, 261128GJ/Assets/Game/Data/ExpeditionRules.json, 261128GJ/Assets/Game/Scripts/UI/ExpeditionItemCatalog.cs, 261128GJ/Assets/Game/Scripts/UI/ExpeditionSession.cs, 261128GJ/Assets/Game/Scripts/UI/ExpeditionChoices.cs, 261128GJ/Assets/Game/Scripts/UI/LootGrid.cs
- Change: P1 的时间、收益、背包与仓库页签、数量和价值统计、继续深入按钮使用场景引用。18 个原型物品和装备由 ScriptableObject 目录注册，原物品 ID 和存档格式保持兼容，房间、掉落与升级规则保留在 JSON。
- Verification: Unity 6000.5.11f1 批处理 EditMode 32 项、PlayMode 6 项通过。PlayMode 覆盖场景启动、两类库存切换、长列表滚动、装备与远征结算。
