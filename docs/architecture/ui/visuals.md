# Visual Adaptors

> last-verified: be64573 @ 2026-12-01

## Responsibility
Two presentation-only components: safe-area/portrait anchoring for the canvas panel, and procedurally generated pixel portraits for the two combatants. Neither touches game state.

## Key Paths
- `261128GJ/Assets/Game/Scripts/UI/PortraitSafeArea.cs` — panel anchoring and font selection
- `261128GJ/Assets/Game/Scripts/UI/CombatPortrait.cs` — `MaskableGraphic` pixel art

## Public API / Key Types
- `PortraitSafeArea` (`PortraitSafeArea.cs:7`) — recomputes anchors from `Screen.safeArea` on `Awake`/`LateUpdate`; swaps child `Text` fonts to an OS CJK font list (`:17`).
- `CalculateAnchors(Rect safeArea, Vector2 screenSize)` (`:35`) — pure helper; caps panel width at 70% of safe-area height and returns normalized anchors.
- `CombatPortrait` (`CombatPortrait.cs:7`) — `Traveler`/`Shadow` 9×9 char maps (`:9`, `:13`); `Attach(Text, bool enemy)` (`:20`) parents a 36×36 graphic to a label.
- `Flash` (`:36`) — 0.16 s unscaled white flash; `OnPopulateMesh` (`:51`) builds quads directly so fractional canvas scales stay crisp.

## Dependencies
- In: UnityEngine.UI, OS fonts; no core assembly types.
- Out: ui/Session (attaches both portraits), tests/EditMode (anchor math), tests/PlayMode (scene).

## Data & Config
- Font candidates: Microsoft YaHei, PingFang SC, Noto Sans CJK SC, Noto Sans SC, Arial (`PortraitSafeArea.cs:17`).

## Known Constraints / 坑
- CJK glyph coverage depends on the host OS; PlayMode asserts the resolved font has '远'.
- Panel width is capped at 70% of safe-area height, so wide devices keep a portrait-shaped panel.

## Links
- Parent: INDEX.md
