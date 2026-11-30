# ExpeditionChoices

> last-verified: be64573 @ 2026-12-01

## Responsibility
Builds the controls not authored in the scene: warehouse tab, "继续深入" / "重新开始远征" buttons, gear panel, music slider and preference toggles, item-detail and gear-compare overlays. Reads and writes profile preferences via `ExpeditionSession.Apply`; never mutates the model directly.

## Key Paths
- `261128GJ/Assets/Game/Scripts/UI/ExpeditionChoices.cs` — whole class (222 lines)

## Public API / Key Types
- `ExpeditionChoices` (`ExpeditionChoices.cs:9`) — added as a component by `ExpeditionSession.Initialize` (`:70`).
- `Setup(session, game)` (`:25`) — recolors the scene, injects header clock/resources, creates deeper/restart buttons, gear panel and modal `dialog`, installs `loot.OnItem = ShowItem`.
- `OpenBag` (`:65`) / `Home` (`:66`) — toggle `inWarehouse` between per-run bag and long-term inventory; `Draw` (`:67`) refreshes header, bag value, stock/resources and rebuilds gear when the equipment signature changes (`:86`).
- `SetupSettings` (`:90`) — music `Slider` → `view.SetVolume`; "音效" / "震动" toggles persisted via `view.Apply`.
- `ShowItem` (`:161`) — two-column item detail using `LootGrid.Tint` and rarity labels; `Compare` (`:185`) — side-by-side gear stats with equip/replace action.
- `BuildGear` (`:131`) — slot buttons plus warehouse equips sorted by `item.value`, rebuilt only on signature change.
- `UpdateClock` (`:123`) — minute-granularity clock; helpers `Panel`/`Label`/`ButtonAt`/`SetRect` (`:199`–`:220`) build uGUI layout procedurally.

## Dependencies
- In: expedition/Game, expedition/Rules, expedition/State, ui/Session, ui/LootGrid; UnityEngine.UI.
- Out: tests/PlayMode (settings, compare/equip flows).

## Data & Config
- Preferences live on `PlayerProfile` (`muted`, `musicVolume`, `soundEffects`, `vibration`) and are saved by ui/Session; no separate settings file.

## Known Constraints / 坑
- Layout uses magic pixel offsets; PlayMode tests locate buttons by their generated names (e.g. "雾行头盔  120", "穿戴").
- `wear.interactable` is false while a run or result is active.

## Links
- Parent: INDEX.md
