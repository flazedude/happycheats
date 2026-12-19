# Phantom Blade Zero combat and resources

The installed Steam build **26936481** matches the [reviewed executable](phantom-blade-26936481.md). This inspection read the file and retained reflection metadata only. The [build checks](../tools/InspectPhantomBlade/verified-build.json) now cover 127 sites, including all 47 earlier checks. File-relative evidence below uses hexadecimal RVAs. Lua uses reflected names.

## Player attributes

The class parameters at `0xBCCE800` point to the property table at `0xBCCE0B0`. Each entry below refers to a generated structure property using the same `GameplayAttributeData` registration as `Health` and `Shachi` at `0x4C5F7A0`. The retained earlier reflected schema independently agrees on the 16-byte structure and its two floats. The new controls read or update the current value on the locally possessed pawn's owned `AttributeSetBase`. The game can recalculate these values.

| Fields in BasicAttributeSet | Property descriptors |
| --- | --- |
| Shield, Shield_Max | BCCA8F0, BCCA930 |
| UltimateCharge, UltimateCharge_Max | BCCC930, BCCC970 |
| UltimateChargeCount, UltimateChargeCount_Max | BCCC9B0, BCCC9F0 |
| SpiritShadow, SpiritShadow_Max | BCCCAB0, BCCCAF0 |
| Health_Min, ShachiAttack | BCCDCB0, BCCC170 |
| Amplification_Physical, Amplification_Elemental | BCCAA70, BCCB0B0 |
| Resistance_Physical, Resistance_Elemental, Resistance_Poise | BCCAB30, BCCB170, BCCAFB0 |
| HeavyAttack_ShachiCostReduction, ShachiRegenCooldown | BCCC8F0, BCCC0F0 |
| UltimateChargeGainRateMultiplier, MindDustAdditiveMultiplier | BCCCA70, BCCDC70 |
| SprintSpeed | BCCDD70 |
| Ignite, Poison, Frost, Thunder, Electrified, Bleed, BloodBurst and Water, each suffixed with `_Accumulation` | BCCCB30 through BCCCCF0 at 0x40 intervals |

Charge, charge count and basic Sha-Chi have distinct limits. A missing or nonpositive cap prevents the corresponding refill. The minimum health field can only help where the game honors that field. Clearing buildup can leave an already applied status effect in place. The additive controls change the underlying stat by hundredths per point. Final damage, resistance and reward formulas remain unverified.

## Equipped items

The current `/Script/ProjectPBZ.PBZBackPackSubsystem` class parameters at `0xC123AB0` point to its property table at `0xC1224F0`. The retained earlier object listing shows the active backpack's direct outer was the player’s world. Each refill gets the subsystem from the validated pawn and checks that its actual class, world and identity still match. Each function must have the expected owning class. The menu checks reflected API availability without invoking these game functions.

| Reflected function | Descriptor | Inputs and result |
| --- | --- | --- |
| GetBackPackSubsytemByContextObject | DBDF938 | Static, takes a context object and returns the backpack. The spelling follows the game. |
| GetCurrentMedicineNum | DBDFBA8 | Medicine FName, three int32 outputs for CurrentNum, MaxNum, DisplayTime, and a boolean result |
| AddMedicineAmount | DBDEE88 | Medicine FName and int32 quantity, returns a boolean |
| GetCurrentShaqiWeaponBulletNum | DBDFC08 | Returns the current ammunition count as int32 |
| RestoreShaqiWeaponBullet | DBE1318 | No inputs or return value |

The [pinned UE4SS implementation](https://github.com/UE4SS-RE/RE-UE4SS/blob/2bfa839fe2945f9230204145646b5be4ae84fde8/UE4SS/src/LuaType/LuaUObject.cpp#L73-L266) accepts an explicit context for unbound UFunctions and exposes scalar outputs by name. The medicine query passes a single table for all three named outputs. The game’s original FName is passed to the setter. Identity checks compare case-normalized text because consecutive reads can produce different wrappers.

* **Medicine.** Only distinct equipped IDs from `BottomMedicineID` and `TopMedicineID` (C121468, C1214A0) are eligible. The trainer checks both slots before the first addition. Each addition is limited to the verified deficit, with a second read before dispatch and a capacity and count check afterward. One slot may already have changed if another fails.
* **Ammunition.** The current slot (C121B10) and `ShaqiWeapons` FName array (C121B90, C121BC8) identify the weapon. The trainer checks array length before indexing because [this loader can extend an array on an out-of-range read](https://github.com/UE4SS-RE/RE-UE4SS/blob/2bfa839fe2945f9230204145646b5be4ae84fde8/UE4SS/src/LuaType/LuaTArray.cpp#L206-L224). Automatic mode observes the equipped weapon and requests the game's restore on depletion or a count decrease for that same backpack, slot and weapon. The manual action requests one restore. Confirmation requires a measurable increase, so a full weapon may produce an unconfirmed result.

A rejection, exception or uncertain readback stops the corresponding automatic mode. Turning off stops future refills. The game owns changes already made and may autosave them. The [offline fixtures](../modules/phantom-blade/tests/pack_test.lua) cover these checks, replacement, invalid input, explicit off and no replay. Live effects, save behavior, and the scope of the game's ammunition restore across other weapon slots remain unverified. No game process was launched or attached, and no save or installed game files were changed for this inspection.
