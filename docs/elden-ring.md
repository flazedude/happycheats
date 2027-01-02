# Elden Ring

HappyCheats **Elden Ring 1.0.7** provides **36 controls** for offline single-player on Steam (App ID 1245620). The experimental runtime and profile **0.3.0** target worldwide App **1.17.2**, Windows file **2.7.2.0**. Nightreign is a different game.

**Back up your save before editing your character.** The game may autosave changes to runes, level, attributes and location. Level and each base attribute are separate fields. Changing one leaves the others alone and can make a character inconsistent. Keep modified characters offline. There is no guarantee against penalties if you later go online.

## Install and connect

1. Close Elden Ring. If an older trainer reports a missing installation, choose **Library → All games → Elden Ring → Find in Steam** while the game is closed. In HappyCheats **0.3.69 or newer**, open **Library → Update** beside Sort and update Elden Ring. This independent package leaves the client version and standalone EXE unchanged.
2. Keep Steam running under the account that owns the game. Use **Find in Steam** or select the installation folder or its `Game` subfolder.
3. Choose **Offline launch**. Load an offline single-player character and choose **Connect trainer**. Keep the page open. Leaving it disconnects the memory session. Reconnecting always takes an explicit click.
4. Use the client buttons or the shared menu. Press **Ctrl+Del**, or with Xbox shortcuts enabled, **hold Menu (☰) for 350 ms, then tap RB**. Mouse and keyboard operate the menu in windowed or borderless play. Buttons remain clickable and report unmet requirements when used.
5. Use **Disable all** to stop toggles, or **Disconnect trainer** to end the connection. Close the game before returning to ordinary Steam launch.

If Windows denies access to a running game, HappyCheats keeps the detected folder and Steam build visible. HappyCheats treats the game as running until it can confirm that it is closed. Close Elden Ring yourself before updating. A detected folder alone does not establish a trainer connection.

If **Connect trainer** reports “Elden Ring runtime type does not match this profile” on Steam build 25827938, close the game and update the Elden Ring trainer to **1.0.6** or later. Earlier versions expected shortened names for two game objects. The trainer now checks the exact runtime names of the world and session managers at their respective locations.

HappyCheats also checks the size and SHA-256 of each of the five runtime DLLs shipped in the Game folder for this build when it loads. If a file is unrecognized or differs, the message names it. Close the game, verify its files in Steam and check for a trainer update. A new Steam build may require a new trainer. Leave Easy Anti-Cheat and game files intact.

## Choosing protection

| Control | Effect and limits |
| --- | --- |
| **Invulnerability** | Activates the local character's No Damage and No Death flags together. Falls, instant kills and scripted deaths remain unverified. |
| Damage protection | Enables the separate incoming-hit flag. It can be used independently of Invulnerability. |
| Refill health (F1) | Periodically restores a living character's HP. A lethal hit between refills can still kill. |
| Refill poise | Periodically restores current poise to its equipment-dependent maximum. Heavy hits can still stagger you. |
| Seven resistance toggles | Periodically clear buildup for poison, scarlet rot, bleed, death blight, frostbite, sleep or madness. Pick any combination. |
| Clear all buildup | Clears the seven meters once. Ailments can still trigger between checks and effects already active can persist. |

## Resources and editors

| Controls | Effect and limits |
| --- | --- |
| Refill FP (F2) and Refill stamina (F3) | Periodically top up just that resource. |
| No FP cost and No stamina cost | Set separate cost-suppression flags. Minimum resource requirements may still apply. |
| Restore all resources (F4) | Refill HP, FP and stamina once. |
| Heal once, Restore FP once and Restore stamina once | Refill just the selected resource once. Maximums stay unchanged. |
| Unlimited consumables | Set the player's no-consumption flag. Specific flask, ammunition and quest-item coverage is unverified. |
| Set runes and Add runes | Replace the current balance with 0–999,999,999 or add a positive amount within the same balance limit. Lifetime runes stay unchanged. |
| Player animation speed | Set the local animation rate once, from 50% to 200%. Apply 100 to restore normal speed. |
| Eight base attributes | Set Vigor, Mind, Endurance, Strength, Dexterity, Intelligence, Faith or Arcane independently to 1–99. Derived values may need a game refresh. |
| Set level | Set the displayed character level to 1–713. No attribute points are allocated and no rune costs are calculated. |

All numeric controls take whole numbers. Check the current value before applying an edit. **Disable all (F12)** stops toggles and cancels pending restoration. Completed numeric edits, resource grants and travel are one-time actions and remain in effect.

## Local travel

**Save position** remembers one spot in the current connection. **Return to position** moves the character there. **Undo teleport** returns once to the spot before the last return. Saving a new spot clears the previous undo point. Loading, death, character replacement or disconnection clears both points.

Stand still on solid ground, on foot. Both points must be in the same area and coordinate frame, within 100 local units. The trainer rejects mounted travel, airborne starts and stale map data. It checks the written position but cannot confirm that a platform is still present or the destination is safe. Use only nearby spots you can see are clear.

## How the controls behave

If the character disappears or changes during a refill or protection check, the trainer stops that operation and keeps the existing offline connection. This can happen during travel, including a trip to Roundtable Hold. Keep the Elden Ring page open and wait for your character to finish loading. If an edit or one-time action was interrupted, check the result before trying again.

Requested toggles survive loads, location changes, replacement and disconnects in the current client process. **On · waiting to restore** means the effect is pending. The shared client restores through the ordinary command path only once connected, ready and available. Off and Disable all cancel pending requests. Restoration failures are reported and logged, with Off then On available for a new attempt. No one-time action is replayed. Restarting HappyCheats starts with no requests.

Flag cleanup restores the original bits only when the owning character and, for resource flags, the owning resource module can still be verified. A temporary absence can defer cleanup until the same player returns. A verified replacement discards old ownership. Cleanup always resolves a fresh target. Unconfirmed cleanup on exit or page change is logged locally.

On independently downloaded modules, **F1–F4 and F12 require HappyCheats to have focus**. The current game-focused hook checks a concrete module type across separate assembly contexts. Use the shared menu for in-game clicks. The installed client may still refer to refills in its summary and confirmations. The individual controls carry their own English and Chinese labels.

## Scope and verification

The public [Cheat Happens](https://www.cheathappens.com/76837-pc-elden-ring-trainer) and [WeMod / Wand](https://wand.com/games/elden-ring) lists informed feature selection. This package focuses on verified local character fields. It does not add enemy damage or AI changes, stealth, loot or inventory multipliers, weight overrides, world time, global speed, flight, extra jumps, free-coordinate editing or cross-map travel. The source references for field layouts are pinned in [the profile](../modules/elden-ring/profile.json) and [notices](../modules/elden-ring/ThirdPartyNotices.txt).

Elden Ring uses [Easy Anti-Cheat](https://en.bandainamcoent.eu/elden-ring/news/elden-ring-patch-notes-version-1101). HappyCheats refuses protected launchers, EAC, detected online sessions and Seamless Co-op. Its existing [direct launch approach](https://github.com/soulsmods/ModEngine2/blob/main/launcher/launcher.cpp) sets Steam application identity for the child process and leaves game files and anti-cheat components unchanged. Connection and writes require positive offline, identity and build checks.

The installed executable matched the [recorded build](../tools/InspectEldenRing/verified-build.json). All five runtime files matched Steam depot 1245621, manifest 1925130620768035844. Run `./scripts/Test-EldenRing.ps1 -GameDirectory '<installation folder>'` in PowerShell 7 to include the optional read-only file checks. Synthetic tests cover manager identities, substituted files, offline guards, owned flags, gauges, numeric limits, local travel, cleanup, client and shared-menu dispatch, language and theme changes.

On 1 January 2027 a read-only diagnostic build reproduced the connection failure in an already running offline game. The game reported `CS::WorldChrManImp` and `CS::CSSessionManagerImp`. With the corrected checks, Connect succeeded and three consecutive status reads reported the character ready. No trainer control was activated and no save was accessed. Gameplay effects, physical controllers, exclusive fullscreen and landing safety remain unverified.

On 2 January 2027, offline tests reproduced a character disappearing between a status check and a refill, replacement during a refill, and loading during flag confirmation. Travel to Roundtable Hold has not been tested in-game with the fix.

## 中文说明

独立修改器 **1.0.7**（运行时和配置 **0.3.0**）提供 **36 项功能**，仅支持 Steam《艾尔登法环》全球版 1.17.2（程序版本 2.7.2.0）的离线单人模式，不支持《黑夜君临》。关闭游戏，在 HappyCheats 0.3.69 或更高版本的游戏库中选择「更新」并更新本游戏。无需更换客户端或独立 EXE。

前往圆桌厅堂等区域时，如果补充资源或确认防护效果的过程中角色暂时消失或被替换，修改器会停止当前操作并保留已有的离线连接。请保持游戏页面打开，等待角色加载完成。若数值编辑或单次操作中断，请先确认结果再决定是否重试。本次修复已通过离线模拟测试，尚未在游戏中实测往返圆桌厅堂。

如果旧版修改器提示找不到游戏，请关闭游戏，在「游戏库 → 全部游戏 → 艾尔登法环」中点击「在 Steam 中查找」，然后更新。Windows 拒绝访问游戏进程时仍会显示已找到的安装目录和 Steam 版本号。确认游戏已关闭后才能更新。

如果在 Steam 版本 25827938 上点击「连接修改器」时出现「运行时对象类型与当前配置不符」，请关闭游戏并将修改器更新到 **1.0.6** 或更高版本。旧版使用了两个对象的简称。新版会在各自的位置核对世界管理器和会话管理器的完整运行时类型名。

修改器仍会核对该版本随附的五个运行库 DLL 的大小和 SHA-256。若出现文件名提示，请关闭游戏，在 Steam 中验证游戏文件完整性并检查修改器更新。请勿修改游戏或 Easy Anti-Cheat 文件。

**编辑角色前请先备份存档。** 游戏可能自动保存卢恩、属性、等级和位置的变化。等级与各项基础属性独立修改，可能出现数值不匹配。请将修改过的角色保留在离线模式。

保持 Steam 运行，选择「离线启动」，载入单人角色后点击「连接修改器」，保持本页打开。切换页面后需要手动重新连接。检测到受保护的启动器、Easy Anti-Cheat、联网或无缝联机时会拒绝操作。安装过程不修改游戏文件或反作弊组件。

- **无敌**同时开启无伤和不死标志。原有伤害防护单独控制受击。F1 定期补满生命，仍可能受到致命伤害。坠落和剧情死亡尚未验证。
- F2、F3 分别定期补满专注值、精力，F4 一次补满三种资源。也可以只补充其中一种，或分别开启专注值和精力不消耗。消耗品不减对圣杯瓶、弹药等的覆盖范围尚未验证。
- 可定期补满强韧度，分别抵抗中毒、猩红腐败、出血、咒死、冻伤、催眠和发狂，或一次清除全部累积值。两次检查之间仍可能触发异常状态，已经生效的状态也可能持续。
- 可设置或增加卢恩，余额范围为 0 至 999,999,999。可分别设置八项基础属性（1–99）及等级（1–713）。玩家动作速度可设为 50% 至 200%，输入 100 恢复正常。数值均为整数。
- 在平地站稳后可记录位置、返回记录位置或单次撤销传送。须下马，在相同区域和坐标系内且距离不超过 100 个单位。重新记录将清除撤销点。加载、死亡、更换角色或断开连接将清除位置记录。请先确认落点安全。

F1–F4 和 F12 需要客户端获得焦点。游戏获得焦点时可使用 Ctrl+Del 或按住 Xbox 手柄 Menu（☰）350 毫秒再点按 RB 打开统一菜单，使用键盘和鼠标操作。适用于窗口或无边框模式。旧版客户端的概述和操作提示可能仍使用「恢复」等字样，请以功能行的中英文说明为准。

本次客户端运行期间，加载或更换角色后，待恢复的开关会显示「已开启 · 等待恢复」。连接、就绪且目标可用后才尝试恢复。失败会报告并记录，可先关闭再开启重试。主动关闭或 F12「关闭全部」取消恢复，不撤销已执行的单次操作。数值编辑、传送和单次补充不会自动重放。重新启动客户端后不会保留之前的请求。

2027 年 1 月 1 日，使用只读诊断版本在已运行的离线游戏中复现了连接错误。修正两个类型名后成功连接，连续三次读取状态均显示角色已就绪。未启用任何修改功能，也未访问存档。实际效果、实体手柄、独占全屏和落点安全均未验证。
