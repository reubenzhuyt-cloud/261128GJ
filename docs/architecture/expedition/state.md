# Profile State

> last-verified: be64573 @ 2026-12-01

## Responsibility
Defines the serializable player/run DTOs and their invariant checks. `PlayerProfile.Validate` is the single gate used by both `ProfileStore` and `ExpeditionGame`. Fields added for settings/stats are `Required.Default` so older saves load with their initializer values instead of failing.

## Key Paths
- `261128GJ/Assets/Game/Scripts/Expedition/PlayerProfile.cs` — `RunState`, `RunResult`, `PlayerProfile`

## Public API / Key Types
- `RunState` (`PlayerProfile.cs:10`) — one live run: `depth`, `room`/`enemyIndex`, health, attack clocks, xorshift `random`, `bag`; `depth` and `atGate` are `Required.Default`.
- `RunResult` (`:22`) — settled run: `id`, `kind` (`boss`/`defeat`/`extracted`), `items`.
- `PlayerProfile` (`:29`) — `version` (must be 1), stats, crit, attack speed, `inventory`/`facilities`, `equipped`, optional `run`/`result`, `lastOutcome`.
- `PlayerProfile.Validate` (`:46`) — version/range/cross-field checks, equipment slot consistency, inventory counts, run timers and boss-gate invariants; throws `InvalidDataException`.
- `ValidateCounts` (`:72`) — rejects null maps, blank ids and negative counts.
- Settings: `muted` (`:37`), `musicVolume` (`:38`), `soundEffects` (`:39`), `vibration` (`:40`), `lastOutcome` (`:41`) — all `Required.Default` for backward-compatible loads.

## Dependencies
- In: expedition/Rules (`catalog`, `rooms`), Newtonsoft.Json.
- Out: expedition/Game, expedition/Store, ui/Session, ui/Choices, tests/EditMode.

## Data & Config
- Serialized as UTF-8 JSON into `expedition-v1.json` by expedition/Store; no separate config file for profile fields.

## Known Constraints / 坑
- `version` other than 1 is rejected outright.
- `run` and `result` are mutually exclusive; `atGate` implies room 4 with zero enemy health.
- Adding a required field breaks old saves — use `[JsonProperty(Required = Required.Default)]` and a field initializer.

## Links
- Parent: INDEX.md
