# Expedition Rules

> last-verified: be64573 @ 2026-12-01

## Responsibility
Models and validates the external rules JSON: item catalog, five rooms, localized item names, upgrades and facilities. All balance numbers live in the JSON; this assembly only parses it and enforces structural rules before the game starts.

## Key Paths
- `261128GJ/Assets/Game/Scripts/Expedition/ExpeditionRules.cs` — DTOs plus `Parse`
- `261128GJ/Assets/Game/Data/ExpeditionRules.json` — the data itself (see data/rules-json.md)

## Public API / Key Types
- `ExpeditionRules` (`ExpeditionRules.cs:23`) — `catalog`, `rooms`, `items`, `upgrades`, `facilities`.
- `Parse(string)` (`:36`) — deserializes and enforces: exactly 5 rooms with counts `{2,2,3,3,1}`, valid item entries, required `coin`/`potion`, drop ids present in both `items` and `catalog`, fixed upgrade material pairs (`attack`/`mushroom`, `defense`/`crystal`, `health`/`eternity`), no duplicate upgrade targets.
- `Encounter` (`:9`) and `Purchase` (`:16`) — room and buy-offer DTOs, marked `ItemRequired.Always`.
- `ExpeditionRules.Item` (`:25`) — name/glyph/rarity/type/description/slot plus value/atk/def.
- `ItemName(string)` (`:77`) — display lookup, falling back through `items` → `catalog` → raw id.
- `ValidatePurchase` (`:71`) — `cost`/`amount` > 0, material present in `items`, non-blank target.

## Dependencies
- In: Newtonsoft.Json, the `TextAsset` loaded by ui/Session.
- Out: expedition/Game, expedition/State (`Validate`), expedition/Store, ui/Choices, tests.

## Data & Config
- `261128GJ/Assets/Game/Data/ExpeditionRules.json`; see data/rules-json.md for the section map.

## Known Constraints / 坑
- Room count array and upgrade material pairs are hardcoded in `Parse`; changing the shape of the rules requires a code change too.
- Parse failures throw `InvalidDataException` with Chinese messages that surface in the result panel.

## Links
- Parent: INDEX.md
