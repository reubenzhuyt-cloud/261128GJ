# LootGrid

> last-verified: be64573 @ 2026-12-01

## Responsibility
Renders a dictionary of item ids/counts into a reusable six-column grid inside the scroll view. Reuses slot GameObjects, pads with empty cells to fill the viewport, and reports clicks through `OnItem`. It does not decide which bag is shown — that is `ExpeditionChoices`.

## Key Paths
- `261128GJ/Assets/Game/Scripts/UI/LootGrid.cs` — whole class (99 lines)

## Public API / Key Types
- `LootGrid` (`LootGrid.cs:7`) — serialized `grid` (`GridLayoutGroup`), `tile` template, `empty` label.
- `Show(items, rules, emptyMessage)` (`:64`) — fills active slots from the dictionary, sets glyph/price/quantity/rarity tint, toggles the empty label.
- `OccupiedCount` (`:35`) — number of real (non-padding) cells; asserted with 80 items in PlayMode.
- `BindTab(Text)` (`:14`) — turns the "Page title" label into a button that stops scroll movement and resets `verticalNormalizedPosition` to 1.
- `Tint(string rarity)` (`:60`) — rarity→color map, also used by item detail in ui/Choices.
- `OnItem` (`:12`) — `Action<string,int>` callback; `Arrange` (`:81`) enforces 6 columns, 3px spacing, square cells and hides surplus slots in `LateUpdate`.

## Dependencies
- In: expedition/Rules (catalog lookup), ui/Paging (`PageScrollRect` via `BindTab`), UnityEngine.UI.
- Out: ui/Session, ui/Choices, tests/PlayMode.

## Data & Config
- No config file; input is the item dictionary supplied by ui/Choices plus the rules catalog for display metadata.

## Known Constraints / 坑
- Column count 6 and spacing 3 px are hardcoded in `Arrange`.
- Slot objects are created lazily and reused; callers should only rely on `OccupiedCount`, not on total slot count.

## Links
- Parent: INDEX.md
