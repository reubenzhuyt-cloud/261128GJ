# P3 Settings

> last-verified: f5b892f @ 2026-12-02

## 职责范围
负责设置页：音乐音量、音效/震动开关、存档状态与清档按钮展示。只把变更交给 Bootstrap 的 `Change`，不直接写存档。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P3/{P3View.cs,SettingRowView.cs}` — 设置页与设置行
- `261128GJ/Assets/Prefabs/UI/SettingRow.prefab` — `SettingRowView` 预制体
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — 三个偏好回调

## 核心符号
- `P3View` (`P3/P3View.cs`) — `Bind` 同时写页头与页脚版本（`headerVersionText`）。
- `SettingRowView` (`P3/SettingRowView.cs`) — `public enum SettingKind { Range, Switch, Text, Button }`；`SetSwitch` 同步轨道色/滑块位移/滑块色；`SetRange` 的 `RefreshSliderVisual` 按 direction/reverse 写 `slider.fillRect` 与 `handleRect` 的 anchor 并清零 offset。
- `GameBootstrapper.OnMusicChanged` (`:315`)、`OnSoundEffectsChanged` (`:321`)、`OnVibrationChanged` (`:327`) — 偏好变更统一走 `Change` (`:347`) → 保存 → 刷新。
- 偏好字段 `musicVolume` / `soundEffects` / `vibration` (`PlayerProfile.cs:43`–`:45`)，无独立设置文件。

## 依赖关系
- 上游: core/domain-types.md（偏好字段）、bootstrap/CompositionRoot、ui/Navigation。
- 下游: tests/PlayMode（迁移中）。

## 数据与配置
- 偏好存放在 `PlayerProfile`，由 gameplay/ProfileStore 随主档保存。

## 已知约束 / 坑
- `SettingRow` 预制体的 `slider` 必须有 `fillRect`/`handleRect`，否则填充与滑块不显示。
- 「清除存档」按钮在原型中 disabled，正式实现**未实现**；不得假定已可用。
- Legacy `ExpeditionChoices` 的设置逻辑仍绑定在场景中，待删除（见 repo/layout.md「已知债务」）。
- PlayMode 测试按 legacy UI 编写，正在迁移，尚未通过。

## Links
- Parent: INDEX.md
