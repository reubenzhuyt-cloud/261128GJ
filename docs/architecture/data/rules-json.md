# Rules JSON

> last-verified: be64573 @ 2026-12-01

## 职责范围
The single source of all balance numbers. `ExpeditionRules.Parse` reads this file into DTOs; nothing in code hardcodes a game value except the structural rules that validate this file.

## 关键路径
- `261128GJ/Assets/Game/Data/ExpeditionRules.json` — the data
- `261128GJ/Assets/Game/Scripts/Expedition/ExpeditionRules.cs` — parser and validator
- Wired as a `TextAsset` on `ExpeditionSession.configuration` in the preview scene

## 核心符号
- Top-level keys: `description`, `catalog`, `items`, `rooms`, `upgrades`, `facilities`
- `catalog` (`ExpeditionRules.json:3`) — 18 entries keyed by id: `coin`, `mushroom`, `crystal`, `wood`, `grass`, `ore`, `mist`, `deep`, `eternity`, `g1`–`g8`, `potion`. Each has `name`/`glyph`/`rarity`/`type`/`description`/`value`/`atk`/`def`/`slot`.
- `items` — display-name map for the three upgrade materials (`mushroom`, `crystal`, `eternity`); ids must also exist in `catalog`.
- `rooms` — exactly 5 entries, enemy counts `2,2,3,3,1`; endgame room is the 80 HP boss dropping `eternity`.
- `upgrades` — 3 fixed pairs: `attack`/`mushroom`, `defense`/`crystal`, `health`/`eternity`.
- `facilities` — currently `{}`; the parser validates any entries added later.

## 依赖关系
- 上游: none (hand-authored data).
- 下游: expedition/Rules (`Parse`), expedition/Game (all balance lookups), ui/Choices (item names, prices, affordability).

## 数据与配置
- Encoding is UTF-8 without BOM; CJK strings are literal UTF-8.
- `value` doubles as the gold cost / sell value; equipment rarities feed `LootGrid.Tint`.

## 已知约束 / 坑
- Room count array `{2,2,3,3,1}` and the upgrade material pairs are hardcoded in `Parse` — changing the file shape requires a code change.
- `items` and `catalog` must both contain every drop id, or `Parse` throws.
- Never hardcode a balance number in C#; add or change it here.

## Links
- Parent: INDEX.md
