# Phantom Blade Zero progression editors

These eight [editors](../modules/phantom-blade/Scripts/progression.lua) set the selected living player's current values once. Back up your save before editing progression. The game can recalculate a stat or persist a change through autosave. Disable all stops ongoing controls and leaves these one-time edits in place.

## Attribute fields

Inspection of the installed [Steam build 26936481](phantom-blade-26936481.md) on 19 December 2026 confirmed the expected SHA-256 of `platform/steam/PBZ.exe`. The generated property array at RVA `0xBCCE0B0` belongs to `/Script/CharacterBasics.BasicAttributeSet`. Each entry below has a 16-byte `GameplayAttributeData` value and the same reflected struct constructor (`0x4C5F7A0`) as Health. The numeric addresses document offline inspection only. Lua uses reflected names.

| Field | Property descriptor RVA | Field offset | Editor input |
| --- | --- | --- | --- |
| Level | 0xBCCA7F0 | 0x48 | 1–999 |
| MindDustAdditiveMultiplier | 0xBCCDC70 | 0xD68 | Separate dust bonus attribute |
| Awakening | 0xBCCDE30 | 0xDD8 | 0–999,999, up to the player's current cap |
| Awakening_Max | 0xBCCDE70 | 0xDE8 | Read-only cap |
| PowerScore | 0xBCCDEB0 | 0xDF8 | 0–9,999,999 |
| XP | 0xBCCDEF0 | 0xE08 | 0–9,999,999 |
| Coin | 0xBCCDF30 | 0xE18 | Unused by the currency editor |
| Corrosion | 0xBCCDF70 | 0xE28 | 0–999,999 |

The five attribute editors change only the mapped float `CurrentValue`. They read back the exact requested value, check that `BaseValue` stayed unchanged and recheck the Awakening cap when applicable. All accepted whole numbers are exactly representable in a 32-bit float. The displayed input ranges are trainer limits. They do not establish game-specific level caps or guarantee level-up events, reward grants or stat recalculation.

## Player counters

The [prior read-only player inspection](phantom-blade-bindings.md) found a locally controlled `BP_Renewal_Hun_C` derived from `/Game/RenewalContent/Prototypes/Character/BP_RenewalPlayer.BP_RenewalPlayer_C`. Its retained ancestry metadata records three four-byte signed `IntProperty` fields on the latter class.

| Editor | Reflected field on the player | Editor input |
| --- | --- | --- |
| Remaining days | RemainingDays | 1–66 |
| Remnant Dust | ConsciousnessDust | 0–9,999,999 |
| Coins | Coin | 0–9,999,999 |

The current executable alone cannot confirm the cooked Blueprint's layout. The trainer therefore checks the actual pawn's class, reflected property validity and exact integer type at runtime, then validates the reading before exposing each counter. A missing or incompatible field leaves that editor unavailable. The coin editor targets the player counter exclusively. The identically named attribute in the first table, checkpoint copies of the day count and inventory records are left alone.

The pinned loader provides [class checks](https://github.com/UE4SS-RE/RE-UE4SS/blob/2bfa839fe2945f9230204145646b5be4ae84fde8/UE4SS/src/LuaType/LuaUObject.cpp#L2113), [property lookup](https://github.com/UE4SS-RE/RE-UE4SS/blob/2bfa839fe2945f9230204145646b5be4ae84fde8/UE4SS/include/LuaType/LuaUObject.hpp#L575), [property type checks](https://github.com/UE4SS-RE/RE-UE4SS/blob/2bfa839fe2945f9230204145646b5be4ae84fde8/UE4SS/src/LuaType/LuaXProperty.cpp#L136) and [signed integer access](https://github.com/UE4SS-RE/RE-UE4SS/blob/2bfa839fe2945f9230204145646b5be4ae84fde8/UE4SS/src/LuaType/LuaUObject.cpp#L490).

## Verification limits

Each command checks the player, possession, world, session and owned attribute set around dispatch. A failed or uncertain write is never retried automatically. The [offline tests](../modules/phantom-blade/tests/progression_test.lua) exercise all eight controls, invalid input, stale ownership, missing properties, unchanged writes and uncertain outcomes. They use simulated reflected objects. No game was started or attached, and no save was opened or changed. Whether the game's UI, spending, quest conditions or later saves reflect these fields remains unverified.
