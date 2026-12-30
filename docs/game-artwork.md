# Game artwork

These original game icons and wordmark logos identify the games supported by HappyCheats. The game names, logos, and artwork belong to their respective owners. Their use does not imply endorsement of HappyCheats.

HappyCheats displays game artwork offline. Each trainer can supply `artwork/icon.png` for the Library and `artwork/logo.png` for the selected game's banner. Each image comes first from the active verified trainer package, then from the bundled `modules/<game-id>/artwork/` directory. Missing or unusable images fall back to the HappyCheats logo.

Each PNG must be non-empty, at most 8 MiB, and no larger than 4096 × 4096 pixels. Images stay outside the trainer installer payload and are never copied into the game. See [independent trainer packages](individual-cheat-updates.md#versions-and-storage).

| Module | Steam app | Icon source | Logo source |
| --- | --- | --- | --- |
| `railgrade` | [RAILGRADE](https://store.steampowered.com/app/1355090/) | Original 256×256 PNG in the [Steam shortcut icon](https://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/1355090/a255e6b6b3f30810e2c7aeab11c2d6d7d67e9ff5.ico) | Local `appcache/librarycache/1355090/logo.png` |
| `dearbnb` | [Dearbnb](https://store.steampowered.com/app/4338180/) | Original 256×256 PNG in `steam/games/0a6337cd5d9de6c03b224934d65c2f3330865ec4.ico` | Local `appcache/librarycache/4338180/942047fdc566b61a8b8813b7bd0a82cde9df80fa/logo.png` |
| `chinese-parents` | [Chinese Parents](https://store.steampowered.com/app/736190/) | Local `steam/games/39b171aa02801a94d02bd3d1b375678a688b1488.ico` | Local `appcache/librarycache/736190/logo.png` |
| `onimusha` | [Onimusha: Way of the Sword](https://store.steampowered.com/app/2638890/) | [Steam shortcut icon](https://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/2638890/5eb7d3081d17f214b5b3c557933840c340814caa.ico) | [Steam library logo](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/2638890/b67dd8218970ed7fc90ae774bbfe47c237ceaccc/logo.png) |
| `laundry` | [Laundry Store Simulator](https://store.steampowered.com/app/3150440/) | Local `steam/games/15246d5c00945b6ba3bcb3ef4c2cd59bbc34aea5.ico` | Local `appcache/librarycache/3150440/logo.png` |
| `astroneer` | [ASTRONEER](https://store.steampowered.com/app/361420/) | Local `steam/games/4988749c9eac9dffec5ef052bec757b4d3aa2bf0.ico` | Local `appcache/librarycache/361420/logo.png` |
| `stardew` | [Stardew Valley](https://store.steampowered.com/app/413150/) | Local `steam/games/913064b27b4b25e2c03cbd261a8b03fd67da693c.ico` | Local `appcache/librarycache/413150/logo.png` |
| `dawnwalker` | [The Blood of Dawnwalker](https://store.steampowered.com/app/3751260/) | [Steam shortcut icon](https://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/3751260/c9691197a229bd4a304c01a6afc6704d02c85bf7.ico) | [Steam library logo](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/3751260/ff879d3360b28fea99280726bac7210110646575/logo.png) |

Local source paths are relative to the Steam installation directory. Remote asset hashes were verified against the installed Steam client's game metadata in `appcache/appinfo.vdf` or, for RAILGRADE, `appcache/appinfo/appinfo_ae.vdf`.

The original collection began on 26 September 2026. The icons use Steam shortcut ICO frames or cached game images converted without resizing. The transparent Steam library logos are unchanged. The ASTRONEER wordmark is white and intended for a dark background.

Project Hospital (868360), Hotel Architect (1602000) and Civilization VI (289070) joined the collection on 27 September 2026 for release 0.3.26. They use cached JPEG icons and transparent library logos. The [artwork source record](https://github.com/flazedude/happycheats/blob/main/assets/games/README.md) lists the exact original paths and credits for each game.
