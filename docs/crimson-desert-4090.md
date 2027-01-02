# Crimson Desert PE4090 compatibility evidence

The installed Steam manifest for app **3321460** reported build and target **27471360** on 19 December 2026. The AMD64 executable reports **1.0.0.4090**, length **326183832**, timestamp **1797490357**, image size **331476992**, preferred image base `0x140000000` and SHA-256 `0B51531CCD56E3699C6AEE3101171CA3379A506ED5857308C35D35FB7859FE1E`.

Package **1.0.5** includes two builds of trainer **0.2.13**. The top-level payload targets PE4090 and the `pe3663` subfolder retains [Steam 26636972](crimson-desert-3663.md). Each has its own manifest, executable digest, DLL and compiled guards. Installation and explicit connection rehash the executable, select its matching package and check the manifest's target digest. Unknown executables and mixed installations are refused. Installation still requires the game to be closed and preserves foreign files.

## Read-only comparisons

All addresses are RVAs. Comparisons against retained PE3663 disassembly normalized RIP-relative references and relative control-flow targets. Structure displacements, instruction operands and argument registers remained visible. Addresses in the two builds must be evaluated separately.

| Binding | PE4090 RVA | Evidence |
| --- | --- | --- |
| Character manager | `70AAAE0` | References at `2C26003`, `2F66769` and `2C1D662` agree. Enumeration at `2EDD0F0` uses list +B8, count +C0 and 8-byte entries. |
| Stat commit | `B36FA70` | Same argument registers, base +18, normalized value +20, floor +28 and cap +30. Stores at `B36FB83` and `B36FBA0` update normalized and current (+8) values. |
| Damage | `1A0F930` | Internal metadata comparison moved from +78 to +80. The call at `1A0FA0F` still forwards the 16-bit status reference to `1A0FD20`. |
| Client and local control | `70AA5B0` | Map path at `10285CC` loads service +30. Getter `A27E60` reads owner +50. The local-control method at `62A820` uses owner +A0, service +58 and owner +94. Checks at `2D279CA` and `2E75FC7` compare the controller's +D0 backreference to the owner. |
| Client classes | `5B74048`, `5B74540` | Both constructors call `8B60110` and install primary tables at `895F2AD` and `896575E`. Teardown references agree, and both +178 slots point to `62A820`. The base table `5B74A40` is excluded. The class mapping uses structure and behavior. Names were not independently confirmed on PE4090. |
| Movement | `3B814B0` | Caller `7E10D4` follows +68 → +40 → +140. Getter `3B7F330` confirms proxy +2D0. Some internal fields moved by eight bytes. The velocity arguments are unchanged. |
| Outer movement | `3B8AB60` | Caller `9EF2D4` passes component in RCX and time delta in XMM1. Rollback at `3B8B4EE` uses the floating origin, stores proxy position +90 at `3B8B4FD`, then calls sync `3E81DA0` at `3B8B505`. References at `3B8ABF8`, `3B8AF4A` and `3B8B4F5` agree on origin `7096030`. |
| Map placement | `D484B0` | The 98-byte caller retains the owner +68 → +168 → +8 sender chain. Only the placement call at `1028607` returns at `102860C`. |

## Status records

The damage and regeneration paths at `1A0FD4C` and `1A151B0` resolve 16-bit references through registry `70AB1C0` and lookup `3F1520`. The regeneration array remains at +58 with count +60 and stride 0x90. The registry layout changed.

| Field | PE3663 | PE4090 | PE4090 evidence |
| --- | --- | --- | --- |
| Entry count | +28 | +20 | Bound check at `3F1539` |
| Entry table | +20 | +18 | Indexed table calculation at `3F1553`–`3F1562` |
| Entry size | 24 bytes | 48 bytes | Three times the index shifted left by four |
| Cached row pointer | +08 | +20 | Tests and load at `3F15D8`, `3F1608` and `3F164A` |
| Resource key | +08 | +00 | Deserializer `1828030` writes at `182807E` and names `StatusInfo._key` on failure at `182855F`. A second lookup reads the key at `7669CC`. Field +04 is the static information index. |

The trainer reads only already cached records. It checks that the registry, table, count, selected row and key remain consistent and rejects incomplete or changing records. It retains the [existing resource keys](crimson-desert-3424-resources.md). Resource archives were not re-extracted for this build.

## Validation limits

The [offline verifier](../tools/InspectCrimsonDesert/README.md) matched all 31 PE4090 guards on the installed executable and rejected that same file with the PE3663 profile. PE3663 coverage in this update used prior evidence and synthetic fixtures. Both native variants built. Tests exercised both record layouts, mismatched profiles, changes during lookup, startup rejection, hook relocation, health and teleport behavior in fixtures. Managed tests checked profile selection, ownership, switching builds and refusal to connect a mismatched trainer.

No game was launched or attached and no save was changed. Runtime hooks, combat, travel, landing, DLC behavior and physical controllers remain unverified.

## Follow-up on 2 January 2027 for package 1.0.7

An already-running PE4090 session with the previous trainer showed all five hooks ready. The map sender recorded new placements, but the old destination lookup remained empty and the canceled request had zero position writes. With automatic travel off, a user-placed marker was present at **server actor → navigation +0x258**. The client navigation object had zeros at both +0x1E8 and +0x258. The client movement object and proxy stayed stable during this check.

The receiver at RVA `0x30BA8E0` reads the owner from the request context, checks its type and follows +0x68 → +0x168 to navigation. The set branch at `0x30BA948` copies X/Y to +0x258 and Z to +0x260. The clear branch uses the same fields. Runtime and disk checks cover the navigation chain, set branch and final Z store. The client sender and server destination are checked against their respective owners before use. The executable passed all 34 disk checks. The older executable profile rejected this file as expected.

The old trainer also reported brief player and lease losses during an otherwise unchanged process session. These resets could be missed by the client. The new heartbeat includes a numeric `context_generation` that changes on automatic resets. The process token remains the lease identity. A new On or action command must match both identities. A same-process Off or Disable all can cancel a request across a player change.

In this session, regeneration slot 12 referenced row 25, which resolved to stamina key 1000026. The stamina value was below its base while the normalized field was zero. Both refill paths use the row key. Neither grants permission based on the row number. Fixtures cover this layout, a different row 25 that resolves to equipment, a missed reset, delayed marker acceptance and stale command rejection.

These observations used read-only access to the existing session. The new DLL was tested in fixtures only. No game command, teleport or save edit was performed for validation.
