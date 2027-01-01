# Livin' the Cream: Ice Cream Simulator

[Package 1.0.6](cheats/livin-cream/1.0.6.en.txt) searches for reservoirs on manual refill. Unlimited stock continues to act on consumption. The build script normally verifies the installed game. Its explicit `-VerifiedProfileOnly` option checks archived evidence and pinned source hashes for this rebuild on a PC without game files. It rejects changed inputs. A new binding requires verification against the installed build.

Independent cheat **1.0.6** supports Steam app **4621810**, inspected builds **27453098** and **26664226**, with HappyCheats **0.3.69+**. Controls dispatch directly without whole-shop readiness, availability or stale UI context vetoes. The game changed from Mono to **IL2CPP (metadata 39)**; package 1.0.1 introduced its native trainer. Package 1.0.0 remains an immutable historical release for Mono build 26415994.

## Update and connect

HappyCheats **0.3.70+** supports **Add trainer** for catalog games absent from Library. Package **1.0.6** is available through Library Update and is bundled in HappyCheats 0.3.83. The first-install helper below is only needed by older clients whose update list hides unknown games.

Close the game, open **Update** beside Library Sort, and update Livin' the Cream. The operation downloads, verifies and installs the package. Launch normally, load your shop, then click **Connect trainer / 连接修改器**. Each new game process requires explicit connection. Discovery never injects a DLL. Keep HappyCheats open while using continuous effects.

Client 0.3.69 hides absent games in its update list. For first installation, close HappyCheats and the game and run `scripts/Install-LivinCream.cmd` from this checkout (PowerShell 7 and .NET 8 SDK required). `scripts/Install-LivinCream.ps1 -InspectOnly` checks prerequisites without writes; `-ClientDirectory` and `-GameDirectory` select folders. The helper uses the signed catalog, package store and module installer. Reopen your existing client afterward. Later versions use normal Library Update. No helper starts/closes games or replaces the client EXE.

## Controls

| Control | Behavior |
| --- | --- |
| Connect trainer | Verify the exact native assembly, metadata, installed trainer and process before explicit connection. |
| Money | Set once to a whole number from 0 to 100,000,000 using the game's setter. |
| Add shop XP | Grant 1–10,000 once through LevelManager.AddXP, preserving normal level-up rewards. |
| Add skill points | Grant 1–1,000 once through SkillTreeManager.EarnSkillPoint, preserving earned-point accounting. |
| Unlimited customer patience | Stop the front customer's timer and hide its patience UI. Off refreshes native play-style rules and starts a full normal timer where applicable. Classic/Cozy mode stays unchanged. |
| Unlimited soft-serve stock | Intercept soft-serve reservoir consumption directly in the running game. Fill machines normally first. Does not create flavors or other supplies. |
| Refill soft-serve stock | Refill nonempty reservoirs once through RestoreStock, preserving flavors and updating visuals. Empty reservoirs remain empty. |

Grants and refill change loaded state and may persist through normal saves. Turning a toggle off does not undo prior grants/refill. The trainer never invokes saving or edits save files.

Use the shared **Ctrl+Del** menu or, with Xbox shortcuts enabled, **hold Menu (☰) for 350 ms then tap RB**. Mouse/keyboard operate controls. Use windowed or borderless play. No separate renderer or game-specific controller profile is installed.

## Migration and ownership

For a receipt-owned 1.0.0 installation, unchanged old HappyCheats plugin and Mono bootstrap files move to `happycheats-recovery/livin-cream-mono-<id>/` before native installation. Recovery files and the old receipt remain available. Failure rolls moves back when safe. Shared BepInEx core files remain on disk but are no longer loaded by the removed Mono bootstrap.

Modified files, a bootstrap shared with other plugins/patchers, or an unowned Mono loader stop migration with an actionable error. Resolve those mods deliberately and retry the same update. The native trainer has its own ownership receipt; removal preserves modified and preexisting files.

## Compatibility and validation

The module and native trainer select a build only when both SHA-256 hashes match the same profile. The reviewed pair for **27453098** is

- GameAssembly.dll `331bf945f03a8346bf2336cfdfa349ad11d7bc78c9fa3c34f665025502f9dea2`
- global-metadata.dat `7d25fdaa61ec5dfcc563015243ab3c1372301073becbf92f7470c77c3fb76d93`

The [native profiles](../modules/livin-cream/native/bindings.h) retain the earlier pair and use separate hook locations for each build.

The DLL verifies four hook prologues and runtime method identities before activation. Gameplay calls run from the existing game input tick on the game thread. Explicit clicks are not vetoed by Ready/available flags, frame age, shop restoration, all-manager presence, matching database identities or an earlier UI context-session ID. Money invokes the native setter directly; XP and skills resolve only their own manager, and refill finds loaded reservoirs. An absent target reports its operation-specific error. Patience and stock toggles persist through in-process loads; Off/Disable all clears them. A process-scoped client lease cleans up effects when the client disconnects. Process identity, numeric wire shape, command expiry and duplicate suppression remain; one-shot grants never replay, and a new process requires Connect again. Return to the game so queued main-thread actions can execute.

Inspection checks the x64 PE, metadata version, 23 exported APIs and a reviewed record of 29 methods, eight fields and four distinct hook sites. Both builds use an integer order slot for `OrderUI.HidePatience`. The trainer reads the current customer’s `OrderSpot` and passes it to the UI. Synthetic native adapter checks exercise both slots and native-call failure reporting. Cpp2IL is local inspection tooling only; generated assemblies/code are ignored and never shipped. Native fixtures cover expiry, stale sessions, bounded progression, lease/context changes and actual prologue relocation. Module tests cover explicit connection, passive context renewal, no automatic injection, package integrity and legacy migration/rollback. Shared menu/controller and toggle-continuity regressions apply.

Validation is **offline/static/synthetic**. The packaged DLL is smoke-tested in an unsupported disposable host. Gameplay effects, in-game startup, physical-controller operation and exclusive fullscreen remain untested. No game was launched or save changed. Historical Mono source/fixtures remain for 1.0.0 reference and are no longer shipped by the native builder.

See the [19 December 2026 compatibility update for package 1.0.5](cheats/livin-cream/1.0.5.en.txt).
