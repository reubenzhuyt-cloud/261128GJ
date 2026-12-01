# P3 Settings

> last-verified: b6f66dd @ 2026-12-02

## 职责范围
负责设置页：音乐音量、音效/震动开关、存档状态与清档按钮展示。只把变更交给 Bootstrap 的 `Change`，不直接写存档。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P3/{P3View.cs,SettingRowView.cs}` — 设置页与设置行
- `261128GJ/Assets/Prefabs/UI/SettingRow.prefab` — `SettingRowView` 预制体
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — 三个偏好回调

## 核心符号
- `P3View` (`P3/P3View.cs`) — `Bind` 同时写页头与页脚版本（`headerVersionText`）。
- `SettingRowView` (`P3/SettingRowView.cs`) — `public enum SettingKind { Range, Switch, Text, Button }` (`:7`)；`kind` 为 `[SerializeField]` (`:40`)，保留预制体手动编排值；`Awake` (`:48`) 先调 `InferKindFromRoots()` (`:57`)，仅当 `kind` 仍为默认 `Text` 时按 `rangeRoot`→`switchRoot`→`buttonRoot` 的 `activeSelf` 反推（只读，不调 `SetActive`）；`Kind => kind` (`:46`)、`BindKind` (`:93`) 仍为权威赋值入口。`SetSwitch` 同步轨道色/滑块位移/滑块色；`SetRange` 的 `RefreshSliderVisual` 写 `slider.fillRect`/`handleRect` 的 anchor 并清零 offset。
- `GameBootstrapper.OnMusicChanged` (`:315`)、`OnSoundEffectsChanged` (`:321`)、`OnVibrationChanged` (`:327`) — 偏好变更统一走 `Change` (`:347`) → 保存 → 刷新。
- 偏好字段 `musicVolume` / `soundEffects` / `vibration` (`PlayerProfile.cs:43`–`:45`)，无独立设置文件。

## 依赖关系
- 上游: core/domain-types.md（偏好字段）、bootstrap/CompositionRoot、ui/Navigation。
- 下游: tests/PlayMode（8/8 通过，含 `SettingsPageBindsVersionSwitchesAndClearSaveState`、`SettingsStoreVolumeAndBothPreferences`）。

## 数据与配置
- 偏好存放在 `PlayerProfile`，由 gameplay/ProfileStore 随主档保存。

## 已知约束 / 坑
- `SettingRow` 预制体的 `slider` 必须有 `fillRect`/`handleRect`，否则填充与滑块不显示。
- `kind` 推断放在 `Awake` 而非 `OnEnable`：后者每次激活都会重跑、可能覆盖 `BindKind` 的结果；不要在 `InferKindFromRoots` 里加 `SetActive`。
- 「清除存档」按钮在原型中 disabled，正式实现**未实现**；不得假定已可用。
- Legacy `ExpeditionChoices` 已删除；PlayMode 8/8 通过，设置页行为已有端到端覆盖。

## Links
- Parent: INDEX.md
