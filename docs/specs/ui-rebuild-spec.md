## Authority Split
HTML dictates layout, visual tokens, and gesture thresholds (e.g., 12px threshold/1.4 ratio). v2 rules dictate state machine and core loop (auto 08:00 start, 18:00 claim, failure loss). Conflict Resolution: v2 wins, except for visual presentation of state, where P1 shows state + reason, but the button row remains for next-level progression.
- (a) HTML manual enter vs v2 auto-run $\rightarrow$ v2 wins; P1 shows state + reason, no retreat button, but button row kept for next-level state.
- (b) Containers $\rightarrow$ v2's three: 远征背包, 远征仓库, 藏身处 (后者通过 Claim Flow 访问).
- (c) Settlement $\rightarrow$ v2 failure loss including equipment loss list.
- (d) Strategy Card $\rightarrow$ Must be added to P2/Settings flow.
- (e) V2 §7.4 missing screens $\rightarrow$ Scoped as FUTURE, not part of this build wave.
- (f) Paging Gesture $\rightarrow$ HTML specified: 12px threshold / 1.4 ratio / 18% width / velocity 0.45.

## Rect/Layout per Screen (CanvasScaler 430x932)
| Screen | Header | Battle Block | Status Row | Inventory | Grid |
|--------|--------|--------------|------------|-----------|------|
| P1 | 10% / min64px | 250px (fixed) | Flexible (Status) | Flex | 6-col / 3px-gap (Min 42 cells) |
| P2 | 64px | 196px (Doll) | 2-col Cards | Fixed (64/1fr/64 grid) | Max 136px height |
| P3 | 5 Setting Rows | N/A | N/A | N/A | Footer (10.5px) |

## Visual Tokens
| Token | Value | Usage |
|---|---|---|
| Light Base | #f4efe3 / #fffdf8 | Body/Panel Background |
| Text Color | #2c2721 | Primary Text |
| Gold Accent | #a3833f / #d8b866 | Accent/Active/Pill Dots |
| Danger | #b04a40 | Failure/Error State |
| Rarity Tile | 5 Tones | Common to Legend |

## Overlay Contracts
| Sheet | Z-Index | Shown When | Blocking Rules | Dismissal |
|---|---|---|---|---|
| Settlement | 20 | Successful/Failed Retreat | Battle never pauses | Sheet Home Button |
| Item Detail | 24 | Loot Grid Click | All overlays block P1/P2/P3 interaction | Item Close Button |
| Compare | 26 | Equip Slot Click | All overlays block P1/P2/P3 interaction | Compare Cancel Button |

## Prefab Inventory
| Name | Path | Root Comp | Hierarchy | Public API | Data Input | Type |
|---|---|---|---|---|---|---|
| StorageGrid | Assets/Prefabs/UI/ | Grid | (Grid, Cell) | N/A | Item Dictionary | Prefab |
| StorageCell | Assets/Prefabs/UI/ | Cell | (ICO, Val, Cnt) | N/A | Item Data | Prefab |
| ItemDetailSheet | Assets/Prefabs/UI/ | Sheet | (Card, Art, Table) | N/A | Item Data | Scene |
| CompareSheet | Assets/Prefabs/UI/ | Sheet | (Card, ArtA, ArtB) | N/A | Gear Data | Scene |
| SettlementSheet | Assets/Prefabs/UI/ | Sheet | (Card, Ico, Items) | N/A | Result Data | Scene |
| EquipSlot | Assets/Prefabs/UI/ | Slot | (PH, Tag) | N/A | Slot ID | Prefab |
| UpgradeCard | Assets/Prefabs/UI/ | Card | (Top, Val, Cost) | N/A | Item Data | Prefab |
| SettingRow | Assets/Prefabs/UI/ | Row | (Lab, Sub, Right) | N/A | Setting ID | Prefab |
| ResourcePill | Assets/Prefabs/UI/ | Pill | (Dot, B) | N/A | Item Data | Prefab |
| RoomChip | Assets/Prefabs/UI/ | Chip | (Text) | N/A | Room Index | Prefab |
| HeroUnit | Assets/Prefabs/UI/ | Hero | (Aura, Head, Torso...) | N/A | Unit Stats | Scene |
| MobUnit | Assets/Prefabs/UI/ | Mob | (Shadow, Body, Foot...) | N/A | Mob Stats | Scene |

## Placeholder Art Contract
Colored blocks use Image + Color. Size/Position must match P1 (e.g., 250px battle block). Rule: Sprite swap must not alter RectTransform; only Image.sprite update is allowed. Ground line is defined by complex polygon (Line 186-189); Shadow is defined by specific radial/elliptical gradients (Line 327-328).

## Animation Spec (XTween)
Interactions: Swing, Lunge, Slash, FogDrift, CapeSway. Duration/Easing: Swing/Lunge/Slash $\approx$ 0.36s cubic-bezier(.25,.9,.35,1); FogDrift 9s ease-in-out; CapeSway 2.8s ease-in-out. Rule: All tween logic resides behind facade `IUiTween` in UI layer. Methods: `AnimateSwing`, `AnimateLunge`, `AnimateSlash`, `AnimateFogDrift`, `AnimateCapeSway`.

## Data Binding Contract
P1 reads `ExpeditionRules.json` for core values. UI reads plain DTOs/SO catalog fields (e.g., HP/ATK from HeroUnit). UI **never** writes save files directly; state mutation occurs via dedicated state manager/logic.

## Acceptance Checklist
1. P1 header (`height:10%`) remains visible while inventory scrolls.
2. Battle continues during item detail overlay.
3. Loot grid pads precisely to 42 cells minimum.
4. No RectTransform uses absolute screen coordinates (Anchor must use CanvasScaler reference 430x932).
5. Swipe axis arbitration correctly favors X axis if $|\Delta X| > 1.4|\Delta Y|$.
6. P2 equipment panel uses 64px|1fr|64px grid.
7. P1 loot grid uses 6-col / 3px-gap.
8. P1 has only one decision point (Boss kill $\rightarrow$ next layer/retreat).
9. Retreat button is suppressed in P1 unless in tutorial phase.
10. All layout sizing uses percentages/relative anchors, not hardcoded absolute center offsets.

## File Path Plan
- New CS: `261128GJ/Assets/Game/Scripts/UI/PageNavigator.cs`, `261128GJ/Assets/Game/Scripts/UI/LootGrid.cs`, `261128GJ/Assets/Game/Scripts/UI/CombatPortrait.cs`
- Prefabs: `261128GJ/Assets/Prefabs/UI/StorageGrid`, `261128GJ/Assets/Prefabs/UI/StorageCell`, `261128GJ/Assets/Prefabs/UI/ItemDetailSheet`, `261128GJ/Assets/Prefabs/UI/CompareSheet`, `261128GJ/Assets/Prefabs/UI/SettlementSheet`, `261128GJ/Assets/Prefabs/UI/EquipSlot`, `261128GJ/Assets/Prefabs/UI/UpgradeCard`, `261128GJ/Assets/Prefabs/UI/SettingRow`, `261128GJ/Assets/Prefabs/UI/ResourcePill`, `261128GJ/Assets/Prefabs/UI/RoomChip`, `261128GJ/Assets/Prefabs/UI/HeroUnit`, `261128GJ/Assets/Prefabs/UI/MobUnit`
- Texture Placeholder: `261128GJ/Assets/Textures/Placeholders/`

Summary of HTML vs v2 Conflicts:
1. HTML manual enter vs v2 auto-run $\rightarrow$ v2 wins, P1 shows state + reason, no retreat button, but button row kept for next-level state.
2. Containers $\rightarrow$ v2's three: 远征背包, 远征仓库, 藏身处 (后者通过 Claim Flow 访问).
3. Settlement $\rightarrow$ v2 failure loss including equipment loss list.
4. Strategy Card $\rightarrow$ Must be added to P2/Settings flow.
5. V2 §7.4 missing screens $\rightarrow$ Scoped as FUTURE, not part of this build wave.
6. Paging Gesture $\rightarrow$ HTML specified: 12px threshold / 1.4 ratio / 18% width / velocity 0.45.