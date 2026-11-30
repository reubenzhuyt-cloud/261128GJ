# Profile Store

> last-verified: be64573 @ 2026-12-01

## Responsibility
Owns the single local save file (`expedition-v1.json` under the supplied directory) and its backup lifecycle. Validates on both read and write, writes atomically via temp file plus `File.Replace`, and preserves a damaged file as `.corrupt` while keeping `.bak` for restore.

## Key Paths
- `261128GJ/Assets/Game/Scripts/Expedition/ProfileStore.cs` — whole class (67 lines)

## Public API / Key Types
- `ProfileStore(string directory, ExpeditionRules rules)` (`ProfileStore.cs:14`) — `PathName` is `<directory>/expedition-v1.json`.
- `Load` (`:20`) — missing file/directory yields a fresh `PlayerProfile`; `JsonException`/`InvalidDataException` copies the original to `<path>.corrupt` then throws a user-facing error.
- `Save` (`:46`) — passes `<path>.bak` as the backup target; `Write` (`:48`) serializes UTF-8, flushes a GUID-named `.tmp`, then `File.Replace`/`File.Move` and deletes the temp in `finally`.
- `RestoreBackup` (`:44`) — reads and re-validates `.bak`, then writes it as the live save.
- `HasBackup` (`:12`) — whether `<path>.bak` exists; powers the UI's "恢复上次备份" action.

## Dependencies
- In: expedition/State (`PlayerProfile.Validate`), expedition/Rules, Newtonsoft.Json.
- Out: ui/Session (initialize, autosave, checkpoints, error recovery), tests/EditMode, tests/PlayMode.

## Data & Config
- Files: `expedition-v1.json` (live), `.bak` (last valid), `.corrupt` (quarantined bad file), `.<guid>.tmp` (in-flight write).

## Known Constraints / 坑
- `.corrupt` is never auto-deleted; `.bak` is only replaced when a save succeeds.
- Callers must catch `InvalidDataException` — `Load` does not silently recover.

## Links
- Parent: INDEX.md
