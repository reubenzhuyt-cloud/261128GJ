# ExpeditionSession

> last-verified: be64573 @ 2026-12-01

## Responsibility
Top-level `MonoBehaviour` binding the preview scene to `ExpeditionGame`: loads rules/save, wires buttons, drives `Update` combat ticks, autosaves on mutation and app lifecycle events, and renders the three panels. Owns no game rules; state changes go through `ExpeditionGame` / `ExpeditionChoices`.

## Key Paths
- `261128GJ/Assets/Game/Scripts/UI/ExpeditionSession.cs` — whole class (255 lines)
- `261128GJ/Assets/Game/Scenes/ExpeditionPreview.unity` — serialized references (see data/preview-scene.md)
- `261128GJ/Assets/Game/Scripts/UI/Expedition.Navigation.asmdef` — references `Unity.ugui`, `Expedition.Core`

## Public API / Key Types
- `ExpeditionSession` (`ExpeditionSession.cs:10`) — serialized fields: `configuration` (rules `TextAsset`), `navigation`, entry/combat/result panels, labels, buttons, meters, `loot`, `music`.
- `Initialize(string directory)` (`:53`) — parses rules, opens `ProfileStore`, constructs `ExpeditionGame`, attaches portraits, binds upgrades/facilities, adds `ExpeditionChoices`, applies audio prefs; `Start` (`:47`) uses `Application.persistentDataPath/ExpeditionAnew`.
- `EnterOrContinue` (`:101`), `Extract` (`:112`), `Confirm` (`:113`) — entry, extraction, result acknowledgement; `Confirm` also handles save retry and backup restore while blocked.
- `Change(Func<bool>)` (`:141`) — single mutation→save→refresh path, exposed through `Apply` (`:29`).
- `Update` (`:146`) — pause/focus-aware `game.Advance(Time.deltaTime)`; volume saves are debounced 0.35 s (`:35`).
- `OnApplicationPause/Focus/Quit`, `OnDisable` (`:152`–`:163`) — checkpoint via `Checkpoint` (`:164`).
- `ShowError` (`:174`) — blocked state, result panel shows the message and offers "重试保存" / "恢复上次备份".
- `Refresh` (`:188`) — panel switching, `depth-room` progress, meters, stats, upgrade/facility affordability, then `choices.Draw()`.
- `Redraw` (`:28`), `SetVolume` (`:35`), `Profile` (`:45`) — hooks used by `ExpeditionChoices`.

## Dependencies
- In: expedition/Game, expedition/State, expedition/Rules, expedition/Store, ui/Paging, ui/LootGrid, ui/Visuals, ui/Choices; UnityEngine.UI.
- Out: tests/PlayMode (additive scene load); tests/EditMode reference the assembly but not this type directly.

## Data & Config
- `configuration` TextAsset → `ExpeditionRules.Parse`; save directory defaults to `Application.persistentDataPath/ExpeditionAnew` (tests inject a temp directory instead).

## Known Constraints / 坑
- `blocked` gates all input after a load/save error until the user retries or restores.
- `Refresh` assumes serialized arrays (`statValues`, `upgradeButtons`, `upgradeLabels`) are populated by the scene.

## Links
- Parent: INDEX.md
