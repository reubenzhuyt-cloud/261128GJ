# PlayMode Tests

> last-verified: be64573 @ 2026-12-01

## 职责范围
End-to-end coverage against the real `ExpeditionPreview` scene: buttons, pointer drags, settings persistence, and the gear/shopping flows. Tests drive actual uGUI event handlers rather than calling methods directly.

## 关键路径
- `261128GJ/Assets/Tests/PlayMode/ExpeditionPreviewTests.cs` — 241 lines, 8 coroutines
- `261128GJ/Assets/Tests/PlayMode/Expedition.Navigation.PlayModeTests.asmdef` — references `Expedition.Navigation`, `Expedition.Core`, `Unity.ugui`; no `includePlatforms` (runs on device and in Editor)

## 核心符号
- `LoadIsolatedPreview` / `UnloadPreview` — additively load and unload `Assets/Game/Scenes/ExpeditionPreview.unity`.
- `ExpeditionPreviewRoutesButtonsAndPointerDrags` — page tabs, `PageScrollRect` axis arbitration.
- `EnterLeaveAndAcknowledgeThroughSceneButtons` — entry → 撤离 → 确认并返回 round trip.
- `ResumeTheSameFightThenBeatBossAndUpgrade` — reload determinism plus the boss reward and upgrade purchase.
- `BackpackTabScrollsLongLootListBackToTop` — 80 items, `LootGrid.OccupiedCount`, tab-to-top reset.
- `CompareEquipAndRemoveWithPlayerButtons` — gear compare overlay and equip/unequip via generated button text.
- `SettingsStoreVolumeAndBothPreferences` — music volume, 音效 and 震动 toggles persist across reload.

## 依赖关系
- 上游: data/preview-scene (the scene path), ui/Session, ui/Choices, ui/LootGrid, ui/Paging.
- 下游: none.

## 数据与配置
- Uses `Application.persistentDataPath/ExpeditionAnew`; tests isolate by deleting the file between cases.
- Locates controls by their generated names (`雾行头盔  120`, `穿戴`), so renaming UI text breaks tests.

## 已知约束 / 坑
- These are coroutines with `[UnityTest]`; they need a real frame loop and cannot run in the Editor-only EditMode assembly.
- The scene is loaded additively by exact path — renaming or moving it breaks every test here.
- CJK font coverage depends on the host OS; `PortraitSafeArea` asserts the resolved font contains `远`.

## Links
- Parent: INDEX.md
