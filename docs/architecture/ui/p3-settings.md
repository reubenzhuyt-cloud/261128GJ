# P3 Settings

> last-verified: abaced3 @ 2026-12-04

## 职责范围
负责设置页：音乐音量、音效/震动开关、存档状态与清档按钮展示。只把变更交给 Bootstrap 的 `Change`，不直接写存档，也不在视图里订阅场景按钮。

## 关键路径
- `261128GJ/Assets/Scripts/UI/P3/{P3View.cs,SettingRowView.cs}` — 设置页与设置行
- `261128GJ/Assets/Prefabs/UI/SettingRow.prefab` — `SettingRowView` 预制体
- `261128GJ/Assets/Scripts/Bootstrap/GameBootstrapper.cs` — 三个偏好回调与 `CmdClearSave`/`CmdClearSaveConfirm`

## 核心符号
- `P3View` (`P3/P3View.cs`) — `Bind` (`:135`) 同时写页头与页脚版本；`SetVisible` (`:121`)、`SetSaveStatus` (`:166`)、`SetDevBuild` (`:171`)、「清除存档」按钮的 `onClick` 订阅已删除，改由 Bootstrap `CmdClearSave` (`GameBootstrapper.cs:407`)。
- `SettingRowView` (`P3/SettingRowView.cs`) — `public enum SettingKind { Range, Switch, Text, Button }` (`:7`)；`kind` 为 `[SerializeField]` (`:40`)，保留预制体手动编排值；`Awake` (`:48`) 先调 `InferKindFromRoots()` (`:57`)，仅当 `kind` 仍为默认 `Text` 时按 `rangeRoot`→`switchRoot`→`buttonRoot` 的 `activeSelf` 反推（只读，不调 `SetActive`）；`Kind => kind` (`:46`)、`BindKind` (`:93`) 仍为权威赋值入口。`SetSwitch` 同步轨道色/滑块位移/滑块色；`SetRange` 的 `RefreshSliderVisual` 写 `slider.fillRect`/`handleRect` 的 anchor 并清零 offset。
- `GameBootstrapper.OnMusicChanged` (`GameBootstrapper.cs:1001`)、`OnSoundEffectsChanged` (`:1008`)、`OnVibrationChanged` (`:1030`) — 偏好变更统一走 `Save()` → 刷新；音乐/音效另经 `ApplyAudioProfile()` (`:1023`) 把 `musicVolume`/`soundEffects` 推给 `AudioService.ApplyProfile` (`:1027`)。
- 开关音 `UiToggle`：关闭音效时先播再落音量 (`GameBootstrapper.cs:1017`)、开启时先落音量再播 (`:1019`)，避免「关掉」无声；震动开关也播 `UiToggle` (`:1034`)。详见 ui/audio.md。
- 偏好字段 `musicVolume` (`PlayerProfile.cs:51`，新档 0.8)、`soundEffects` (`:54`，默认 true)、`vibration` (`:55`)，无独立设置文件；旧档显式值保留。

## 依赖关系
- 上游: core/domain-types.md（偏好字段）、bootstrap/composition-root.md、ui/navigation.md。
- 下游: tests/playmode.md（含 `SettingsPageBindsVersionSwitchesAndClearSaveState`、`SettingsStoreVolumeAndBothPreferences`）。

## 数据与配置
- 偏好存放在 `PlayerProfile`，由 gameplay/ProfileStore 随主档保存。

## 已知约束 / 坑
- `SettingRow` 预制体的 `slider` 必须有 `fillRect`/`handleRect`，否则填充与滑块不显示。
- `kind` 推断放在 `Awake` 而非 `OnEnable`：后者每次激活都会重跑、可能覆盖 `BindKind` 的结果；不要在 `InferKindFromRoots` 里加 `SetActive`。
- 「清除存档」是两段式：`CmdClearSave` 只置确认标志，`CmdClearSaveConfirm` 调 `ProfileStore.DeleteAll()` 完成删除（清档入口现在可用）。删除能力只在 Gameplay 的 `ProfileStore`，不要在 UI/Bootstrap 层直接补 `File.*`。
- Legacy `ExpeditionChoices` 已删除；设置页行为由 PlayMode 端到端覆盖。

## Links
- Parent: INDEX.md