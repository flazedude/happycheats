# Phantom Blade Zero compatibility for Steam build 26936481

The [current trainer](phantom-blade.md) retains the loader verified here. Package **1.0.4** introduced trainer **0.1.7** for Steam app 4115450, [game version 1.0304629](https://steamdb.info/patchnotes/26936481/). The installed Steam manifest and target build both report 26936481. The x64 Unreal Engine 5.7.4 image at `platform/steam/PBZ.exe` has SHA-256 `044f0c0436ea59b09c542a06cf7efda6d79513c6694e8718c5dfff57745d4bf7`. The installer checks the executable again before writing files.

## Loader

The old 31-byte caller signature has no match in this build. The updated sequence occurs once, at RVA `0x164E0B6`. The first instruction resolves `GUObjectArray` at `0xDE22C50` using displacement `0x0C7D4B93`. The final call still uses displacement `0x176B` and reaches `AllocateUObjectIndex` at `0x164F840`. The loader validates both displacements. The fixture checks relocation at two image bases and rejects the previous build's displacement.

Allocation and index release retain the 24-byte object item, 65,536 entries per chunk and object array at +0x10. The deletion listener at `0x164F2C0` uses the vector at +0xA8, count and capacity at +0xB0 and +0xB4, and lock at +0xB8. The serial number and recycle flag remain at +0xE0 and +0xE4. Function lookup at `0x15344D0` retains the map and lock pairs +0x180/+0x1D0 and +0x1D8/+0x228. The registered sizes for UStruct, UFunction, UClass and UScriptStruct remain 0x100, 0x130, 0x258 and 0x110. These observations support retaining the [existing layout](phantom-blade-loader.md).

## Controls

Generated class and property metadata still link the local player, controller and pawn in both directions. The player class inherits from PBZCharacter, whose AttributeSetBase refers to BasicAttributeSet. The property arrays for attributes and movement are at RVAs `0xBCCE0B0` and `0xB0E1A90`. The trainer uses reflected names and checks ownership at runtime. The addresses below document the file inspection only.

| Check | Current evidence |
| --- | --- |
| Health recovery | ResetHealthToMax descriptor at 0xDBD3A00 takes an actor at offset 0 and returns a boolean at offset 8. The wrapper at 0x65909D0 calls 0x68CE880, which checks Health and Health_Max and reads back the result. |
| Health, Sha-Chi, attack and regeneration | Health, Health_Max, Attack, Shachi, Shachi_Max and ShachiRegen retain GameplayAttributeData with floating-point BaseValue and CurrentValue at +8 and +12. |
| Player guard and simulation speed | bCanBeDamaged still uses mask 0x04 at +0x5A. CustomTimeDilation remains a float at +0x68. |
| Movement | CharacterMovement points to CharacterMovementComponent. GravityScale, JumpZVelocity and MaxWalkSpeed remain floats at +0x1A8, +0x1B0 and +0x288. |

## Repeatable checks

Run the following in PowerShell 7 with the game closed, substituting the local Steam game folder.

```powershell
.\scripts\Build-PhantomBlade.ps1 -GameDirectory '<Steam library>\steamapps\common\PBZ'
.\scripts\Test-PhantomBlade.ps1
```

The build checks the SHA-256 and 47 short [binary comparisons](../tools/InspectPhantomBlade/verified-build.json) when a game directory is supplied. Offline tests cover the loader, player identity, all 11 controls, command handling and installation. A separate check detected the installed game and upgraded a temporary copy of trainer 0.1.3 to 0.1.7 twice, verifying all ten files after each install.

No game was launched or attached and no save was changed. Loader startup, ProcessEvent behavior, live effects, physical controller input and exclusive fullscreen remain unverified on this build.
