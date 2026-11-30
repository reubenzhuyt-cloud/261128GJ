# Preview Scene

> last-verified: be64573 @ 2026-12-01

## 职责范围
The only authored scene: it holds the Canvas, the three pages, every serialized reference `ExpeditionSession` expects, and it is the first entry in build settings. Most UI detail is built at runtime by `ExpeditionChoices`; the scene supplies the skeleton.

## 关键路径
- `261128GJ/Assets/Game/Scenes/ExpeditionPreview.unity` — 229 KB YAML scene
- `261128GJ/Assets/Game/Scenes/ExpeditionPreview.unity.meta` — GUID `fa86e8d8cd87a4344a4e25a27ef4d96a`
- `261128GJ/ProjectSettings/EditorBuildSettings.asset` — scene list; `ExpeditionPreview` is index 0, `SampleScene` is retained as index 1

## 核心符号
- `ExpeditionSession` component on the scene root — `configuration` (rules `TextAsset`), `navigation` (`PageNavigator`), entry/combat/result panels, labels, buttons, meters, `loot` (`LootGrid`), `music` (`AudioSource`).
- Serialized arrays the code assumes are populated: `statValues`, `upgradeButtons`, `upgradeLabels` (see ui/session.md).
- Page skeleton: three page roots driven by `PageNavigator.pages` and `tabs`; page 2 owns the scroll view that `PageScrollRect` axis-locks.
- Labels use CJK button text such as `撤离并结算`、`确认并返回`、`提升最大生命` — PlayMode tests locate buttons by this text.

## 依赖关系
- 上游: none (authored content).
- 下游: ui/Session (binds everything), ui/Paging (Canvas/tabs), ui/LootGrid (grid + tile template), tests/PlayMode (additive load by path).

## 数据与配置
- Scene GUID `fa86e8d8cd87a4344a4e25a27ef4d96a`; keep it stable — build settings and PlayMode tests reference it.
- `m_configObjects` wires `com.unity.input.settings.actions` (Input System action asset GUID `052faaac586de48259a63d0c4782560b`).

## 已知约束 / 坑
- Edit the scene through the Unity Editor, not by hand. The file is 7 751 lines of YAML and a manual edit risks dangling `fileID` references.
- Renaming a serialized field in `ExpeditionSession` silently unbinds the scene; update the scene in the same change.
- PlayMode tests load this exact path additively, so moving or renaming it breaks them.

## Links
- Parent: INDEX.md
