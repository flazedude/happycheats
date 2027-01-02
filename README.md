# HappyCheats

A Windows trainer library with 23 bundled games, English / 中文, and one shared in-game menu. Add future trainers through the signed Library catalog.

**[Download HappyCheats.exe](https://github.com/flazedude/happycheats/releases/latest/download/HappyCheats.exe)** · [Latest release](https://github.com/flazedude/happycheats/releases/latest) · [Changelog](CHANGELOG.md) · [中文说明](README.zh-CN.md)

## Latest version · 0.3.84

Close the affected games and choose **Library → Update → Update All** to update existing trainers in one pass. If an update fails, the others continue. Check the log and retry the remaining updates. New trainers still require **Add trainer**. [Full release notes](docs/releases/0.3.84.en.txt)

**JACK-NAS is the first download source** for client and trainer updates. HappyCheats checks all official sources in parallel and chooses the newest verified version. If the NAS is offline or lacks that package, it tries JACK-PC, GPD-PC, then GitHub. [How update sources work](docs/lan-updates.md)

## Steam compatibility updates

If setup reports an unsupported build, close the affected game and choose **Library → Update** beside Sort. Select the trainer there to download and install it. These updates keep the HappyCheats EXE unchanged.

| Trainer | New Steam build | Also supported |
| --- | --- | --- |
| [RAILGRADE 1.0.2](docs/railgrade.md) | 27809419 | 27142092 |
| [Laundry Store Simulator 1.0.2](modules/laundry/README.md) | 27607359 | 22778860 |
| [Survival Log 1.0.4](docs/survival-log.md) | 27783103 | 27500070, 26615062 |

## Dearbnb setup

**[Dearbnb](docs/dearbnb.md)** is included. Close the game, select Dearbnb and choose **Install / update**. After loading your game, **Add money** gives you $100,000 by default. You can set another amount, increase an active quest's budget, add skill points or advance one rank. Each click applies once and the game may save the change.

## Finding your game

The Library opens on **Installed** by default. HappyCheats checks for games when you return to the app and about every 15 seconds, even with no game selected. Click **Installed** again to check right away.

Choose **All games** above Sort to browse the full Library. If a game is still missing, select it there and use **Find in Steam** or **Browse folder**. Each PC remembers your choice of view.

![HappyCheats library and Stardew Valley trainer controls in the English dark theme](docs/images/happycheats-library.png)

*Client screenshot; no game is running.*

## Get started

1. Download **HappyCheats.exe** above and run it on **Windows x64**. The starter includes its bundled trainers; add newer games through Library → Update. The launcher needs no separate .NET installation.
2. Select your game. Steam installations are detected automatically; use **Browse** if yours is missing.
3. With the game closed, choose **Install / update** and follow any game-specific setup instructions.
4. Choose **Launch game**, then load a save or character. If the game page offers **Connect trainer**, select it after loading.
5. Wait for a connected/ready status, then use the controls or the hotkeys shown beside them. Keep HappyCheats running with your game selected.

The app starts in Chinese. Select **English** at the top to switch; your choice is saved.

## Keyboard & controller

| Action | Shortcut |
| --- | --- |
| Show / hide the shared in-game menu | **Ctrl+Del** |
| Show / hide with an Xbox/XInput controller | Enable **Xbox shortcuts**, then **hold Menu (☰) for 350 ms and tap RB** |
| Change a cheat or enter a value | Use the **mouse and keyboard** in the client or shared menu |
| Use game-specific cheat shortcuts | Follow the mappings shown on the selected game page |

Use **windowed or borderless** mode for the shared menu; exclusive fullscreen is unsupported. The controller chord only opens or closes the menu and does not provide row navigation. Opening the menu does not enable cheats. [More about the in-game menu](docs/in-game-menu.md)

## Games & setup

Compatibility and available controls depend on the game build. Some trainers are experimental; each guide records its requirements and validation status.

| Game | Game | Game |
| --- | --- | --- |
| [ASTRONEER](docs/astroneer.md) | [Black Myth: Wukong](docs/wukong.md) | [Chinese Parents](docs/chinese-parents.md) |
| [Civilization VI](docs/civilization-vi.md) | [Civilization VII](docs/civilization-vii.md) | [Crimson Desert](docs/crimson-desert.md) |
| [Elden Ring](docs/elden-ring.md) | [GTA V Enhanced · Story Mode](docs/gta-v-enhanced.md) | [Hotel Architect](docs/hotel-architect.md) |
| [Laundry Store Simulator](modules/laundry/README.md) | [Onimusha: Way of the Sword](docs/onimusha.md) | [Phantom Blade Zero](docs/phantom-blade.md) |
| [Project Hospital](docs/project-hospital.md) | [Red Dead Redemption 2 · Story Mode](docs/rdr2.md) | [Stardew Valley](docs/stardew.md) |
| [The Blood of Dawnwalker](docs/dawnwalker.md) | [The Witcher 3: Wild Hunt — Remastered](docs/witcher-3.md) | [Livin' the Cream: Ice Cream Simulator](docs/livin-cream.md) |
| [Nomad Drive](docs/nomad-drive.md) | [Survival Log](docs/survival-log.md) | [Builder Simulator](docs/builder-simulator.md) |
| [Dearbnb](docs/dearbnb.md) | [RAILGRADE](docs/railgrade.md) | |

The complete client also includes [Livin' the Cream 1.0.6](docs/cheats/livin-cream/1.0.6.en.txt) for Steam builds 27453098 and 26664226, and [Survival Log 1.0.4](docs/cheats/survival-log/1.0.4.en.txt) for 27783103, 27500070 and 26615062.

Use the supported single-player/offline modes described in each guide. Progression and resource changes may be saved by the game; turning a cheat off does not undo earlier changes.

## Updates & help

The red number on **Library → Update** counts [trainers you can add and trainer updates for installed games](docs/individual-cheat-updates.md).

HappyCheats downloads signed client updates in the background. Open **Updates** for progress and release notes, then choose **Restart & install** when ready. To update a single trainer, close its game and choose **Library → Update** beside Sort. On clients 0.3.70–0.3.76, use **Add trainer** there to get Dearbnb separately.

[Report an issue](https://github.com/flazedude/happycheats/issues) with your HappyCheats version, game version, and the status/error shown in the app.

[Update help](docs/updates.md) · [Development](docs/development.md) · [Validation details](docs/validation.md)
