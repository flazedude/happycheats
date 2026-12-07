# Night Lab trainer development

Steam app `5541730` is Skymonq's retail Night Lab. Steam lists `NightLab.exe` as the launcher. The public demo depot also contains `NightLab/Binaries/Win64/NightLab-Win64-Shipping.exe`. The retail runtime path and executable hash still need verification. [Steam configuration](https://steamdb.info/app/5541730/config/) · [Demo depot](https://steamdb.info/depot/5570391/)

## Lab speed

`Scripts/lab_speed.lua` implements the first game-side control using Unreal's global time dilation. Its choices are 0.5×, 1.5× and 2× normal simulation speed. Off restores the pre-existing value while the trainer still owns the change. Which Night Lab stations and timers follow world time requires gameplay verification. [Unreal gameplay functions](https://dev.epicgames.com/documentation/en-us/unreal-engine/API/Runtime/Engine/Kismet/UGameplayStatics?application_version=5.5)

Call `Speed.connect()` on the UE4SS game thread to bind one single-player world, `speed:set(rate)` to apply a choice, `speed:is_enabled()` to check the result and `speed:disable()` on Off, session teardown or client exit. Connect returns the instance or a reason for failure. A replacement session needs a new instance. The HappyCheats client owns the requested toggle state across loads. Shared menu wiring, closed-game installer integration and retail build verification are pending. This branch contains development source only.

Run the fixture from the repository root with `lua modules/night-lab/tests/lab_speed_test.lua`. It uses simulated Unreal objects and covers world changes, ownership, co-op rejection, interrupted writes and cleanup. In particular, a live solo-to-co-op transition needs verification before distribution.

## Other controls to investigate

Skymonq documents TP rewards for samples and purchasable station upgrades. TP editing and faster machine cycles are candidates pending verification of the retail game's own functions and timers. On 7 December 2026, exact-title searches found no public trainer feature list on either of the requested sites. [Developer launch notes](https://steamcommunity.com/games/5541730/announcements/detail/695405438183670079) · [Developer updates](https://steamcommunity.com/app/5541730/) · [WeMod / Wand](https://wand.com/games) · [Cheat Happens](https://www.cheathappens.com/trainers_index2.asp)
