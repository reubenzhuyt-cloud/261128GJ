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

## Delta: 设计稿 v2 补齐抉择/补算/容器/失败损失闭环
- Task/source: 用户对 `docs/Expedition Anew(明日远征)-261128GJ.md` 的 10 项缺口反馈，要求「复制一份进行修改」。
- Affected paths: docs/Expedition Anew(明日远征)-261128GJ-v2.md, docs/ui/expedition-anew-ui-mockup.html
- Change: 新增 v2 副本并把原稿留作对照。补全 3.1.4 战力/难度公式（Expect 层 + Show 层）、3.1.5 四维归一化与「单趟内角色自动决策、玩家只能改下一趟策略」、2.3 补算（整趟粒度、期望值、事件溯源、1 天窗口、时间回退）、3.1.7 三容器定名与失败装备损失（2 档 10%/3 档 20%，最多 1 件，无保底）、3.1.6.1 拾取规则、2.1.1 日节奏、3.2.4 策略参数集与 A/B/C 三方案、5.1/5.2 装备与设施口径、6.2 分场景 SFX、7.4/7.5 缺失页面与状态、8.1.1 层段—主题—怪物池对照、9 待定项。UI 稿装备槽 `off/护手` 改为 `weapon/武器`（SLOTS、EQUIP、GEAR g8/g9 同步，新增新手短剑）。后续按用户澄清修正：撤离判定点唯一固定在关卡之间（X-5 Boss 结算后），层内房间之间与 Boss 前均不可撤离，删除 `ForceRetreatBeforeBoss` 改为 `HpRetreatThreshold`（3.1.5.0）。
- Verification: 文档 UTF-8 无 BOM、无替换字符；`grep` 确认无空标题与残留 `护手`/`当天物资箱` 命名；UI 稿仅改槽位 id 与装备注册，未运行浏览器校验。

## Delta: 正式远征日循环和离线结算
- Task/source: 飞书《明日远征》§2–3、§7 和 GitHub v2 修订 001aa73，按用户确认的飞书策略生效口径。
- Affected paths: 261128GJ/Assets/Game/Scripts/Expedition/ExpeditionGame.cs, 261128GJ/Assets/Game/Scripts/Expedition/DailyExpedition.cs, 261128GJ/Assets/Game/Scripts/Expedition/DailyExpeditionState.cs, 261128GJ/Assets/Game/Scripts/UI/ExpeditionSession.cs, 261128GJ/Assets/Game/Scripts/UI/DailyExpeditionControls.cs, 261128GJ/Assets/Game/Data/ExpeditionRules.json
- Change: 教程完成后自动进入按当地时间 08:00–18:00 推进的正式模式。当前趟策略即时更新，在线和同日补算共享战斗与结算，结束时将已撤离物资从远征仓库自动转入藏身处仓库。增加三容器容量、有限补给、战报、装备损失和次日整备快照，读旧档时迁移武器槽。18:00 将当前未撤离的一趟标记为归途截止。
- Verification: Unity 6000.5.11f1 EditMode 35 项和 PlayMode 7 项通过，覆盖当前趟改策略、离线与在线一致性、结算幂等和场景流程。
