# Paging & Scroll

> last-verified: be64573 @ 2026-12-01

## Responsibility
Implements the three-page navigation (P1 远征 / P2 角色与藏身处 / P3 设置) and decides whether a drag means "turn page" or "scroll vertically". Axis decision is shared with `PageScrollRect` so near-diagonal drags stay undecided.

## Key Paths
- `261128GJ/Assets/Game/Scripts/UI/PageNavigator.cs` — page state, tabs, drag begin/end
- `261128GJ/Assets/Game/Scripts/UI/PageScrollRect.cs` — `ScrollRect` subclass

## Public API / Key Types
- `PageNavigator` (`PageNavigator.cs:7`) — `PageCount = 3`, `CurrentPage` (`:20`), `ShowExpedition`/`ShowCharacter`/`ShowSettings` (`:24`–`:26`), clamped `SelectPage` (`:28`).
- `DragAxis(Vector2)` (`:54`) — `1` horizontal, `2` vertical, `0` undecided; needs a 1.35 x/y ratio margin.
- `SwipePageOffset(Vector2, float)` (`:45`) — horizontal move ≥ 64 px × canvas scale yields ±1 page.
- `CompleteSwipe` (`:39`), `OnBeginDrag`/`OnEndDrag` (`:63`, `:71`) — left-button drag tracking; `Refresh` (`:82`) activates one page and highlights its tab.
- `PageScrollRect` (`PageScrollRect.cs:7`) — `OnBeginDrag`/`OnDrag`/`OnEndDrag` (`:13`, `:22`, `:33`) lock the axis once; vertical drags call `base`, horizontal drags call `navigator.CompleteSwipe`.

## Dependencies
- In: UnityEngine.UI / EventSystems; Canvas and tabs authored in data/preview-scene.md.
- Out: ui/Session (panel routing), ui/LootGrid (tab-to-top), ui/Choices (settings page), tests/EditMode, tests/PlayMode.

## Data & Config
- No config file; page count and thresholds are constants in `PageNavigator`.

## Known Constraints / 坑
- Three pages are hardcoded, so adding a page requires changing `PageCount`, `pages`, `tabs` and the test expectations.
- Near-diagonal drags deliberately produce no page change.

## Links
- Parent: INDEX.md
