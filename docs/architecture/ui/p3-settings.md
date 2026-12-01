# P3 Settings

> last-verified: 9492b47 + 未提交迁移 @ 2026-12-02

## 职责范围
负责设置页：音乐音量、音效/震动开关、存档状态与清档按钮展示。只通过会话控制器的 `Apply` 写偏好，不直接写存档。

## 关键路径
- `261128GJ/Assets/Scripts/UI/ExpeditionChoices.cs` — `SetupSettings`
- `261128GJ/Assets/Scripts/UI/ExpeditionSession.cs` — `SetVolume` / `Apply`
- `docs/ui/expedition-anew-ui-mockup.html` — 布局权威稿（`#p3`、`.set-row`）

## 核心符号
- `ExpeditionChoices.SetupSettings()` (`ExpeditionChoices.cs:110`) — 音乐 `Slider` → `view.SetVolume`，音效/震动开关 → `view.Apply`。
- `ExpeditionSession.SetVolume(float)` (`ExpeditionSession.cs:41`)、`ToggleSound()` (`:149`)、`Apply(Func<bool>)` (`:32`) — 偏好写入统一走 `Change`→保存→刷新。
- 偏好字段 `musicVolume` / `soundEffects` / `vibration` (`PlayerProfile.cs:43`、`:44`、`:45`)，无独立设置文件。
- 视觉稿设置行 (`expedition-anew-ui-mockup.html:781`–`:802`)：音乐、音效、震动、存档、清除存档（仅开发构建可用，原型中按钮 disabled）。

## 依赖关系
- 上游: core/domain-types.md（偏好字段）、bootstrap/CompositionRoot（保存路径）、ui/Navigation。
- 下游: tests/PlayMode（音量与开关持久化）。

## 数据与配置
- 偏好存放在 `PlayerProfile`，由 gameplay/ProfileStore 随主档保存；音量保存有 0.35s 防抖。

## 已知约束 / 坑
- 「清除存档」按钮在原型中 disabled，正式实现**未实现**；不得假定已可用。
- 独立 P3 单元尚未从 `ExpeditionChoices` 拆出。
- 本页文件从旧 UI 路径迁来，尚未首次编译验证。

## Links
- Parent: INDEX.md
