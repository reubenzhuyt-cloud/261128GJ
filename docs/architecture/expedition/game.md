# ExpeditionGame

> last-verified: be64573 @ 2026-12-01

## Responsibility
Owns the single-run simulation: entering a run, deterministic event-time combat, loot and room progression, the boss gate, extraction/settlement, and between-run growth. Pure C#, no Unity references; it mutates the `PlayerProfile` handed to its constructor and neither reads nor writes disk.

## Key Paths
- `261128GJ/Assets/Game/Scripts/Expedition/ExpeditionGame.cs` — whole class (223 lines)
- `261128GJ/Assets/Game/Scripts/Expedition/Expedition.Core.asmdef` — `Expedition.Core`, root namespace `ExpeditionAnew`, no references

## Public API / Key Types
- `ExpeditionGame` (`ExpeditionGame.cs:7`) — constructed with `(PlayerProfile, ExpeditionRules)`; validates the profile and grants starter equips once (`:14`–`:24`).
- `Enter` (`:26`), `Advance(double)` (`:47`), `Descend` (`:132`), `Extract` (`:168`), `Acknowledge` (`:187`) — run lifecycle. `Advance` steps event time so frame rate cannot reorder hits (`:46`).
- `Equip` (`:146`), `Unequip` (`:155`), `Upgrade` (`:200`), `Build` (`:215`), `CanBuy` (`:194`) — out-of-run growth, all gated on `run == null && result == null`.
- `Power` / `Attack` / `Defense` (`:143`–`:145`) — derived stats from `Profile.equipped` plus the rules catalog.
- `Feedback` (`:11`) and `Enemy` (`:12`) — display strings consumed by the UI.
- Private `Roll` (`:90`) — xorshift32 seeded from the run GUID; deterministic across reload. `DefeatEnemy` (`:100`) handles drops and room advance; `HealBeforeRoom` (`:122`) auto-drinks potions; `Settle` (`:175`) commits or discards the run bag.

## Dependencies
- In: expedition/Rules (`ExpeditionRules`), expedition/State (`PlayerProfile`), `System.*`.
- Out: ui/Session, ui/Choices, tests/EditMode (flow), tests/PlayMode.

## Data & Config
- Reads all balance values from the `ExpeditionRules` object parsed from `261128GJ/Assets/Game/Data/ExpeditionRules.json` (see data/rules-json.md). Persistence is owned by expedition/Store, driven from the UI layer.

## Known Constraints / 坑
- `Advance` rejects non-positive and infinite `seconds`; `Descend` caps depth at 100000.
- Ambiguous simultaneous hits are resolved by event time, not by call-site frame timing.
- Equipment/upgrades/builds are locked while `run` or `result` is non-null.

## Links
- Parent: INDEX.md
