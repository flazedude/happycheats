# Laundry Store Simulator module

Trainer package **1.0.2** includes mod **0.3.1** for Steam app **3150440**. It supports game **7.2.1** (build **27607359**, Unity 6) and **7.1.4** (build **22778860**). The installer and mod both verify the [matching assembly and metadata pair](docs/compatibility.md) for the detected build.

Close the game and select **Library → Update → Laundry Store Simulator**. After installation, keep HappyCheats open, start the game yourself and load a shop. Use the client, the [shared menu](../../docs/in-game-menu.md) or the existing in-game hotkeys.

| Key | Action |
| --- | --- |
| F6 | Add 10,000 cash by default |
| F7 | Add 100 player XP by default, subject to game limits |
| F8 | Toggle fast washing |
| F9 | Toggle fast drying. Adjust speed with Ctrl+F9 or Shift+F9 |
| F10 | Raise the shop by one rank, up to the game's cap |

## 中文说明

独立修改器包 **1.0.2** 支持 Steam 版《洗衣店模拟器》7.2.1（构建 **27607359**）和 7.1.4（构建 **22778860**）。关闭游戏，在游戏库中点击“更新”，选择《洗衣店模拟器》。安装后保持客户端运行，自行启动游戏并载入店铺。F6 增加金钱，F7 增加玩家经验，F8 和 F9 分别控制洗衣与烘干加速，F10 提升一级店铺等级。仅完成离线验证，尚未验证新版游戏中的实际效果。

## Packaging

This module originated in the separate `cheats-laundry` project. The launcher uses `LaundryTrainer.Setup.Core` for Steam discovery and transactional trainer/loader installation. `LaundryPackage` verifies the trainer manifest and pinned official MelonLoader 0.7.3 archive before extracting into an owned temporary directory. The package includes the pinned Microsoft-signed .NET 6.0.36 Desktop Runtime installer, used only when installation is requested and the runtime is missing. Removal moves only the trainer DLL into a dated backup. The loader and user data remain installed.

Run the following commands from the repository root to build and verify the module.

```powershell
.\scripts\Build-Laundry.ps1
dotnet run --project .\modules\laundry\tests\LaundryTrainer.Tests -c Release
dotnet run --project .\modules\laundry\tests\LaundryTrainer.Setup.Tests -c Release
dotnet run --project .\modules\laundry\tests\LaundryBridge.Tests -c Release
```

The packaging script first reuses verified artifacts from `payload/laundry` or the original sibling project. If the loader or runtime is absent, it downloads and verifies the pinned official version. The module's `licenses` directory supplies license notices and the Il2CppInterop source archive. The package includes the complete `payload/laundry` directory and excludes proprietary game files.

## Launcher transport

The mod advertises `UserData/HappyCheats/laundry/status.json` under the game directory. Commands are atomically published as `commands/<guid>.json`; responses appear as `responses/<guid>.json`. The launcher requires a fresh heartbeat and verifies the running PID belongs to the selected game executable before sending. Every command contains the current unpredictable session ID and a five-second expiry. The session rotates on scene changes. Commands are claimed before application, processed only from `MelonMod.OnUpdate`, and never replayed automatically after an error or restart. Repeated IDs are rejected for the lifetime of the session, even after the response was removed. Timeouts report an unknown outcome instead of retrying a progression change.

Actions are `cash` (10,000), `xp` (100), `shop` (one promotion), `wash`, `dry`, and `disable_all`. Launcher adapter actions `dry_slower` and `dry_faster` set the dryer factor from 1× through 20×. Washing and drying remain independent. The mod clears its active effects on scene changes. HappyCheats restores requested switches when the new session is ready. **Disable all** cancels those requests. Earlier currency, XP and rank changes remain subject to the game's normal save behavior.

## Validation for this integration

- The Release build completed without warnings or errors. The builder verified the loader and runtime hashes and the runtime's Authenticode signature.
- All 17 gameplay binding and Harmony tests passed with 122 assertions, including separate washer and dryer timers and one shop promotion.
- All 26 installer tests passed, including mixed build rejection and a simulated partial Steam update.
- All 22 bridge checks passed, including private setup library loading, the first game scan after a Library reload, command expiry, duplicate suppression, session changes and build labels.

No game installation, game launch, trainer attachment, or live gameplay mutation was performed for this integration. Live launcher controls, dryer timing, shop promotions, and save/reload behavior still need an in-game check. Historical live evidence in `docs/validation.md` applies only to the earlier features explicitly named there.
