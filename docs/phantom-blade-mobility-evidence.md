# Phantom Blade Zero movement and position controls

These findings apply to [Steam build 26936481](phantom-blade-26936481.md). Addresses below identify generated reflection metadata in the installed executable. The trainer uses named properties and UFunctions on the owned player. The [build comparisons](../tools/InspectPhantomBlade/verified-build.json) include the movement descriptors and function signatures.

## Movement fields

The generated Character class parameters at RVA `0xB0B6E60` select the property array at `0xB0B6350`. CharacterMovementComponent parameters at `0xB0E2490` select `0xB0E1A90`. Their registration functions identify the classes in `/Script/Engine`.

| Owner and property | Descriptor RVA | Type and member offset | Purpose |
| --- | --- | --- | --- |
| Character.JumpMaxCount | `0xB0B6000` | Int32 at `0x464` | Multiplies the existing jump count, subject to the trainer’s cap of 255. Game abilities may impose their own limits. |
| CharacterMovementComponent.MaxAcceleration | `0xB0DDF98` | Float at `0x29C` | Changes how fast the player can accelerate. |
| CharacterMovementComponent.AirControl | `0xB0DE3E0` | Float at `0x2C0` | Sets steering control to 1 while enabled. |
| CharacterMovementComponent.MovementMode | `0xB0DDB60` | Byte at `0x241` | Limits position actions to walking and nav walking. The reflected enum entries at `0xB1CFEC0` and `0xB1CFED0` have values 1 and 2. |
| CharacterMovementComponent.WalkableFloorZ | `0xB0DDA20` | Float at `0x1D8` | Minimum upward surface normal for the destination check. |

The earlier player ancestry metadata independently records JumpMaxCount as a four-byte integer at the same offset. Existing ownership and restoration checks apply to the three reversible adjustments. Position actions also verify CharacterMovement and CapsuleComponent on the player, the movement component’s outer and CharacterOwner, and the capsule’s identity as the actor root. Their current property descriptors are `0xB0B5330`, `0xB0B5480`, `0xB0DD8C0` and `0xB0367B0`, respectively.

## Reflected calls

Each registration entry below pairs a function factory with its name. The generated parameters identify the owner, arguments and return value. The earlier class map also lists the Actor functions and Pawn.IsMoveInputIgnored.

| Exact owner and method | Registration RVA | Parameter descriptor RVA | Parameters |
| --- | --- | --- | --- |
| Actor.K2_GetActorLocation | `0xB0378F0` | `0xDAC55B0` | Returns a 24-byte Vector. |
| Actor.K2_GetActorRotation | `0xB037900` | `0xDAC55E0` | Returns a 24-byte Rotator. |
| Actor.K2_TeleportTo | `0xB0379D0` | `0xDAC5850` | Destination Vector at 0, Rotator at 24 and native boolean return at 48. |
| Pawn.IsMoveInputIgnored | `0xB332650` | `0xDB05D10` | Native boolean return at 0. |
| CharacterMovementComponent.K2_FindFloor | `0xB0E2240` | `0xDAD3560` | Capsule location Vector at 0 and FindFloorResult output at 24. |

The location getter and both destination arguments use the same Vector constructor. The rotation getter and teleport rotation use the same Rotator constructor. Their structures at `0xDA54B50` and `0xDA54E98` each contain three doubles. The trainer preserves the reflected key casing when passing Lua tables back to Unreal.

The [pinned loader](phantom-blade-loader.md) accepts an explicit context for an unbound UFunction and [fills an output structure in the supplied Lua table](https://github.com/UE4SS-RE/RE-UE4SS/blob/2bfa839fe2945f9230204145646b5be4ae84fde8/UE4SS/src/LuaType/LuaUObject.cpp#L222-L267). Its [local boolean conversion](https://github.com/UE4SS-RE/RE-UE4SS/blob/2bfa839fe2945f9230204145646b5be4ae84fde8/UE4SS/src/LuaType/LuaUObject.cpp#L1349-L1371) reads an entire byte even for packed flags. The floor check therefore uses numeric fields. FindFloorResult at `0xDAD0948` contains FloorDist and a nested HitResult. The HitResult descriptor at `0xDAE51A8` includes Time, PenetrationDepth and ImpactNormal. The normal type at `0xDAC1258` inherits Vector.

## Behavior and limits

Save one of two positions while on foot. The trainer keeps coordinate copies only for the current player, controller and world. Losing the player, owned attributes or living status clears the slots and undo history. A return preserves the player's current facing. Forward uses the actor's yaw and requests a horizontal displacement of 300 cm.

Before moving, the trainer checks for a nearby floor hit with positive trace time below 1, zero penetration depth, a floor distance of 0–30 cm and a sufficiently upward normal. Use nearby loaded ground. The check cannot guarantee level streaming, safe footing, path clearance or quest progression. A teleport may strand the player or the game may move the player again.

One explicit request invokes at most one teleport. Success requires a true return and a new position within 25 cm of the destination. Undo consumes the last confirmed move's origin once. There is no automatic movement on reconnect or load.

[Offline Lua fixtures](../modules/phantom-blade/tests/mobility_test.lua) cover both slots, undo, forward direction, input rejection, floor checks, ownership changes, stale sessions, reentrant calls and uncertain results. Runtime loader behavior, terrain checks and gameplay remain unverified. No game was launched or attached and no save was touched for this review.
