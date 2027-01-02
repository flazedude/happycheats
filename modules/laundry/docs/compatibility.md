# Compatibility

Steam app **3150440** uses Windows x64 IL2CPP metadata version 31 on both inspected builds. The installer and mod share [one list of verified pairs](../LaundryTrainer/SupportedBuild.cs). Both files must match the same build. An incomplete update, an unknown hash or two files from different builds fails verification. Before adding another build, inspect its method bodies and generated wrapper signatures and test its compatibility checks.

## Steam 27607359

Inspected on 2027-01-02 with game version **7.2.1** and Unity **6000.0.67f1**.

| Input | SHA256 |
| --- | --- |
| GameAssembly.dll | `D9FC3179C99913B23876476E71C9E5A13370B59919E687A5965C99A303BE2A10` |
| global-metadata.dat | `200F71FD88253ADBBEE63EEACDF29760281CE1323C66BE53B8C1D35910B475B6` |

The following relative virtual addresses document static inspection only. The trainer resolves wrapper members by name and type.

| Feature | Evidence in this build |
| --- | --- |
| Money | `GameManager.AddCurrency` at `0x5D4CF0` and `GetCurrency` at `0x5D5310` use the same balance for `MoneyType.Lp`. |
| Player XP | `LevelXPManager.AddXP` at `0x5DD940` keeps its three arguments, calls the level limit calculation and returns the adjusted amount. |
| Washing | `WashingEnter` at `0x86B890` initializes the timer. `WashingUpdate` at `0x86BB80` skips the countdown while power is off, subtracts Unity frame time from the float at `+0xC8` and checks for completion at zero. |
| Drying | `DryingEnter` at `0x84EB00` and `DryingUpdate` at `0x84ED60` follow the same pattern with an independent float at `+0xA8`. |
| Shop level | `IsMaxLevel` at `0x87CCA0` checks the configured cap and tier count. `AddXP` at `0x87C550` clamps to the target. `AddAllChallengesProgress` at `0x87C3B0` processes the next tier's challenges after the XP requirement is met. `CheckTierUp` at `0x87C970` advances one rank, resets XP and raises the progression events. |

Freshly generated wrappers retain the inherited static singleton properties, loading flags, money and XP signatures, writable float timers, challenge types and shop methods used below. Offline discovery and the compiled mod's fingerprint check both accepted the installed files. The game was not started. Loader initialization on Unity 6, live actions and save persistence remain untested.

## Steam 22778860

Inspected on 2026-09-12 with game version **7.1.4** and Unity **2022.3.62f2**.

| Input | SHA256 |
| --- | --- |
| GameAssembly.dll | `7CB67E3558EB20B78090BF6A28DE3DCB002EC48970444E40CB6974C83703D7D5` |
| global-metadata.dat | `A3B7237C05C00A3D46713B1C022BD8075B79B84A08C649679EDB5B13F9317761` |

On this earlier build, `WashingEnter` initializes the timer at RVA `0x75B180` and `WashingUpdate` counts it down at RVA `0x75B470`.

## Bindings

The following generated types are in Assembly-CSharp.dll under the `Il2Cpp` namespace. Global-namespace and older prefix forms are accepted only when the binary fingerprints still match.

- `GameManager.AddCurrency(MoneyType, float, bool)` adds cash with `MoneyType.Lp`. `GetCurrency(MoneyType)` reads the resulting balance. `isFinishLoading` gates changes. The normal method path handles the game's obscured numeric representation and update events.
- `LevelXPManager.AddXP(float, bool, bool)` adds player XP with the optional IAP multiplier off and popup on. `hasLoaded` gates changes. The return value reports the actual addition after game limits and bonuses. Shop progression is independent and uses the separate F10 action below.
- `WashingMachinePickableScript.WashingUpdate()` advances its `timer` float property. A Harmony prefix captures the timer and a postfix measures the decrease caused by the original method. It subtracts the additional elapsed time for the chosen multiplier, clamped to zero. A paused, blocked, reset, or already-completed timer is left alone. The original method performs completion on its next update.
- `DryingMachinePickableScript.DryingUpdate()` counts down its own `timer`. A separate Harmony prefix/postfix extends only the decrease made by the original method and lets the game handle completion. The default is 5x, adjustable from 1–20x, and disabled at startup/scene changes. See [static dryer evidence](dryer-speed-implementation.md).
- `LaundryTierSystem` owns shop progression. F10 fills the current upgrade's XP, then challenge requirements, and invokes the game's one-tier promotion path, respecting its maximum rank. No direct rank overwrite is used. See [static shop evidence](shop-level-implementation.md).

Stored singleton `_instance` properties are read on constructed generic base types. The trainer does not invoke singleton getters that could create new scene objects. Game calls run through MelonLoader's main-thread update callback; it does not make gameplay calls from a background thread.

## Evidence and dependencies

Static inspection used [Il2CppDumper 6.7.46](https://github.com/Perfare/Il2CppDumper/releases/tag/v6.7.46) to locate native methods and Il2CppInterop 1.5.1 with MelonLoader's prefix settings to check generated wrapper shapes offline. Generated game assemblies stay out of the trainer package.

The project compiles against official [LavaGang.MelonLoader 0.7.3](https://www.nuget.org/packages/LavaGang.MelonLoader/0.7.3). It ships only the mod DLL. MelonLoader supplies Harmony and IL2CPP interop at runtime. The package's unused legacy Microsoft.Bcl dependency is excluded; its framework warning is suppressed only for that package.

Loader archive SHA256: `5B2B2F3D1CD42B59EC886C5BDC2663EDAE87A0097A4F4A8F58C0965A99DDA416`, pinned to the official [v0.7.3 release](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.3).
