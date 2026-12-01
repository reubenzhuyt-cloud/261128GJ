# Scene

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
拥有已编写的场景、构建设置与序列化引用骨架。不实现 UI 细节（由 UI 层运行时搭建或预制体提供）。

## 关键路径
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity` — 主场景（原在 `Assets/Game/Scenes/`）
- `261128GJ/Assets/Scenes/ExpeditionPreview.unity.meta` — GUID `fa86e8d8cd87a4344a4e25a27ef4d96a`（迁移保持）
- `261128GJ/Assets/Scenes/SampleScene.unity` — 构建 index 1
- `261128GJ/ProjectSettings/EditorBuildSettings.asset` — 场景列表

## 核心符号
- `EditorBuildSettings.m_Scenes` (`EditorBuildSettings.asset:7`) — `ExpeditionPreview` index 0 (`:8`)、`SampleScene` index 1 (`:11`)。
- 场景根 `ExpeditionSession` 组件 — `configuration`（规则 TextAsset）、`navigation`（`PageNavigator`）、入口/战斗/结果面板、标签、按钮、仪表、`loot`（`LootGrid`）、`music`（`AudioSource`）。
- 序列化数组 `statValues`、`upgradeButtons`、`upgradeLabels` — 由场景填充，代码假定非空。
- 页面骨架 P1/P2/P3 (`docs/ui/expedition-anew-ui-mockup.html:642`、`:730`、`:779`) — 三页由 `PageNavigator.pages`/`tabs` 驱动。
- `m_configObjects` (`EditorBuildSettings.asset:14`) — Input System 动作资源 GUID `052faaac586de48259a63d0c4782560b`。

## 依赖关系
- 上游: 无（人工编写内容）。
- 下游: bootstrap/CompositionRoot（绑定全部引用）、ui/Navigation（Canvas/页签）、ui/P1Expedition（格模板）、tests/PlayMode（按精确路径加载）。

## 数据与配置
- 场景 GUID `fa86e8d8cd87a4344a4e25a27ef4d96a` 必须稳定——构建设置与 PlayMode 测试引用它。
- CJK 按钮文本（如「撤离并结算」「确认并返回」「提升最大生命」）被 PlayMode 测试用作定位依据。

## 已知约束 / 坑
- 通过 Unity Editor 编辑场景，不要手改 YAML；场景约 7700 行，手改易造成悬空 `fileID`。
- 重命名 `ExpeditionSession` 的序列化字段会静默解绑场景，必须在同一次改动里同步场景。
- PlayMode 按精确路径加载场景；再次移动或改名会打断所有测试。
- 本页路径已落到磁盘但未提交、未首次编译验证；`ExpeditionPreview.unity` 已在构建设置 index 0（本次核对确认）。

## Links
- Parent: INDEX.md
