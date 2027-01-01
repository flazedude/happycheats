# Phantom Blade Zero

Independent package **1.0.7** ships trainer **0.1.9** for Steam build **26936481** (1.0304629). Its 56 controls use the existing shared menu in HappyCheats **0.3.69+**. Frequent attribute checks reuse Lua functions to reduce temporary allocations. [English release notes](cheats/phantom-blade-zero/1.0.7.en.txt) · [中文更新说明](cheats/phantom-blade-zero/1.0.7.zh.txt) · [Loader checks](phantom-blade-26936481.md)

AppID **4115450** uses Unreal Engine **5.7.4**. The module pins the actual `platform/steam/PBZ.exe` SHA-256; the small `steam/PBZ.exe` is a launcher and is not a menu or trainer target. Different executable hashes require a compatibility review.

## Unlimited talismans in 1.0.6

With the game closed, select **Update** beside Library Sort and update Phantom Blade Zero. Back up your save before use. Open **Resources** in HappyCheats or the shared menu.

- **Unlimited Traversal Talismans** protects the teleport scroll used to travel to a previously rung Bell. Start with at least one and check that the count reaches two before traveling. Reopen the inventory if the displayed count is stale.
- **Unlimited reforge talismans** separately covers the Weapon and Phantom Reforge Talismans you have when you turn it on. If you obtain the other type later, turn the toggle off and on to include it.

These controls keep a spare when only one remains and replenish an observed single use. Pickups increase the protected count. The game may load a new world before the next check. In that case the trainer starts from the new backpack's count once the toggle resumes. It never creates a missing stack or refills an empty one. Check the toggle after travel.

Turn the relevant toggle off before selling. A single sale looks like a use. Off and **Disable all** stop future refills and leave completed changes in place. The game may autosave. [Inventory checks and limitations](phantom-blade-combat-evidence.md#talismans)

## 43 new controls in 1.0.5

**Back up your saves first.** The game may autosave inventory, progression and travel changes. Disable all stops automatic effects and requests restoration of reversible settings. It cannot undo completed refills, cleared buildup, progression edits or travel.

| Area | Controls | What to expect |
| --- | --- | --- |
| [Combat](phantom-blade-combat-evidence.md) · 9 | Minimum health 1, Sha-Chi attack 1–20×, physical and elemental amplification, physical, elemental and poise resistance, clear or suppress buildup | Lethal hits can still kill. Clearing eight buildup meters can leave an already active effect in place. |
| [Resources](phantom-blade-combat-evidence.md) · 15 | Remove Sha-Chi recovery delay, reduce heavy attack cost, scale ultimate gain 1–10×. Each of shield, ultimate gauge, ultimate charges, Spirit Shadow, equipped medicine and Sha-Chi weapon ammo has an automatic mode and a one-time refill. | Skill cooldowns are separate. Medicine uses each equipped item's current capacity. One slot can change before another fails. Automatic ammo watches for depletion or a drop. A full weapon may report no confirmed increase. |
| [Progression](phantom-blade-progression-evidence.md) · 9 | Set level 1–999, XP, power score, Remnant Dust or coins 0–9,999,999, Awakening or corrosion 0–999,999, or remaining days 1–66. Adjust Remnant Dust gain. | Enter an absolute value for each one-time edit. Awakening respects the current cap. Counters require matching player fields. The game may recalculate values and skip normal level rewards. |
| [Movement](phantom-blade-mobility-evidence.md) · 10 | Sprint and acceleration 1–5×, jump count 1–10×, full air control, two save and two return buttons, forward 3 m and undo last teleport | Use nearby loaded ground on foot. Player or world changes clear saved locations. A ground check cannot ensure a clear path or prevent skipped triggers. Undo applies once to the last confirmed move. |

Set a multiplier to **1×** or an additive bonus to **0** to restore the captured value if still owned. Each bonus point adds 0.01 to the underlying stat, up to 100 points for combat and heavy attacks or 900 for dust. The final effect depends on the game's formulas. Only toggles can be requested again automatically after a load. Manual actions and numeric edits require explicit input each time.

## Existing controls

| Control | Input | Behavior |
| --- | --- | --- |
| Unlimited health | F1 or toggle | Uses the game's own health recovery function for the living local player, checking its result and the restored health values. A lethal hit between refills can still kill the player. |
| Unlimited stamina (Sha-Chi) | F2 or toggle | Periodically replenishes the native `Shachi` resource to `Shachi_Max`. The game's native `GetAnger`/`GetMaxAnger` getters read these fields. |
| Damage multiplier (attack power) | Numeric control, 1–20× | Scales the player's attack attribute. Final damage still follows the game's attack definitions, amplification and resistance rules. This does not promise every damage source scales equally. |
| Player damage guard | Toggle | Disables the player's ordinary actor damage gate. Scripted or ability damage may bypass it; this is not complete invulnerability. |
| Restore health now | Action | Performs one verified health recovery for the living local player. |
| Refill Sha-Chi now | Action | Performs one Sha-Chi refill for the living local player. |
| Player actor speed | Numeric control, 1–5× | Scales the player's actor time dilation; world speed is unchanged. |
| Sha-Chi regeneration | Numeric control, 1–10× | Scales the owned regeneration attribute's current value. Stat recalculation may cancel the override. |
| Movement speed limit | Numeric control, 1–5× | Scales the owned movement component's walking-speed limit. Game movement logic may bypass it. |
| Jump velocity | Numeric control, 1–5× | Scales the owned movement component's jump velocity. Game-specific jump animations may bypass it. |
| Reduced gravity | Numeric control, 1–5× reduction | Divides the owned movement component's gravity scale by the selected factor. |
| Disable all | F10 or button | Cancels requested restoration, stops refills, and restores reversible changes only while the trainer still owns their applied values. |

Controls stay clickable and report errors when a target is unavailable. Requested toggles can resume through the existing client command path after a load or player change once the new session is connected, ready and the feature is available. Explicit Off and **Disable all** cancel pending restoration. A new client process starts with no remembered requests. Equipment changes and stat recalculation can cancel overrides.

Research used [WeMod's 50-option page](https://www.wemod.com/cheats/phantom-blade-zero-trainers) and [Cheat Happens' 53-option page](https://www.cheathappens.com/83549-PC-Phantom-Blade-Zero-trainer). Reference names do not imply identical behavior. Guaranteed one-hit kills, automatic counters, full invulnerability, global unlocks and flight are outside this release.

## Installation and shared menu

Trainer **0.1.1** corrects the object-deletion listener layout that caused a fatal error before Lua startup in 0.1.0. The loader now uses the inspected object array directly because its hash-table self-test found incompatible game layouts. See [crash analysis](phantom-blade-loader.md).

Trainer **0.1.2** reads the local player's reflected possession links directly, removing repeated `IsLocalController`, `K2_GetPawn`, `IsPlayerControlled` and `GetController` calls. Unrelated controllers no longer trigger an arbitrary 16-controller rejection. Local-player identity, reciprocal possession, player class, current world/session and owned attributes are still checked. A failed detection now names the failed stage in the client and shared menu; bounded technical details remain in the status values.

Trainer **0.1.3** replaces the health-only raw `CurrentValue` write with the game's targeted `ResetHealthToMax` function. This updates the underlying health and its normal notifications. A full current value alone no longer counts as a successful refill. Failed recovery stops the health toggle and explains the failure; choose **Disable all** before retrying a rejected or unconfirmed recovery. Sha-Chi and attack behavior are unchanged.

Close the game and use Library **Update** to download, verify and install the independent package in one operation. **Install / update** remains available for ordinary setup or repair. The package includes the pinned UE4SS loader and the Lua trainer; unrelated or modified mod files are preserved and can block installation. A fresh matching trainer heartbeat and a validated local player are checked when an operation needs them. Controls remain clickable and report actionable failures.

Use the existing [shared menu](in-game-menu.md): **Ctrl+Del**, or enable **Xbox shortcuts**, hold **Menu (☰) for 350 ms**, then tap **RB**. Mouse and keyboard operate the controls. Keep HappyCheats open with this game selected and use windowed/borderless mode; exclusive fullscreen and controller row navigation are not supported. No game-specific controller profile is needed.

## Validation

Health uses a reflected native function with the validated player passed explicitly. Sha-Chi, attack and regeneration use reflected current-value writes while preserving their base values, as documented in [binding evidence](phantom-blade-bindings.md) and [expansion evidence](phantom-blade-expansion.md). Other added controls use reflected properties on the owned pawn or movement component, with readback and conditional restoration. Lua contains no hard-coded game offsets or save-file editor. Offline tests cover command/session gates, installation ownership, recovery failures, resource/player checks, numeric controls and shared-menu/controller routing. For 1.0.5 the offline checks include 127 executable comparisons, simulated command and readback tests, bilingual UI checks and an installation upgrade on a temporary copy of 1.0.4. No game was launched or attached and no save was changed. Live effects remain unverified on this build.

On 31 October 2026, the 0.1.1 log and fresh heartbeat confirmed loader/Lua startup; a retained traceback identified `K2_GetPawn` member lookup failing before invocation. The 0.1.2 property path subsequently reached readiness in the user's running game. The user then reported ineffective health recovery despite enabled/full-health telemetry. Static analysis confirms the old direct write bypassed the game's attribute base, aggregation and notifications. The user confirmed health recovery after restarting with trainer 0.1.3 on the earlier build. Physical-controller input and display over real gameplay remain unverified. Trainer 0.1.9 passed 140 executable checks, offline inventory and session tests, and an isolated upgrade from 0.1.8. Live teleportation, UI refresh and persistence remain unverified.

## 中文

独立包 **1.0.6** / 修改器 **0.1.9** 适配 Steam 构建 **26936481**，需要 HappyCheats **0.3.69+**。本次在“资源”中新增两个独立开关，共 56 项。客户端及 EXE 保持不变。

- **无限穿行符**用于传送。至少需要一张穿行符。只剩一张时会补一张备用，建议重新打开背包确认有两张后再传送。
- **无限逆炼符与消退符**单独补充开启时已有的兵刃逆炼符和影之消退符。若之后首次获得另一种符，请关闭再开启以纳入该种符。

检测到数量减少一张时会补回，拾取后可保留更多。若传送时先切换场景，恢复开关时以新背包为准。不会凭空创建或补充已用完的符。出售前请关闭对应开关，避免把出售误判为使用。关闭不会撤销已完成的补充。实机传送和存档效果尚未验证。

**使用前请备份存档。** 游戏可能自动保存或重新计算数值。“关闭全部”（F10）可停止自动效果，并尝试恢复仍由修改器控制的设置。已完成的补充、异常积累清理、进度修改和移动不会被撤销。

- 战斗新增 9 项，包括最低生命、杀气攻击、物理与元素增幅、物理与元素及韧性抗性，以及单次清空或持续抑制八种异常积累。致命攻击仍可能导致死亡，已生效的异常可能保留。
- 资源新增 15 项，可取消杀气恢复延迟、降低重击消耗、调整绝技充能速率，单次或持续补充护盾、绝技能量、绝技次数、灵影、已装备的药品和杀气武器弹药。
- 进度新增 9 项，可设置等级、经验、战力、觉醒值、侵蚀值、剩余天数、残尘和铜钱，并可调整残尘获取加成。单次修改请填写目标值。觉醒值受当前上限限制。
- 移动新增 10 项，可调整冲刺速度、跳跃次数、加速度与空中操控，保存或返回两个位置、前移 3 米或撤销上次传送。请在已加载的附近地面使用，移动可能跳过剧情触发点。更换角色或场景后位置记录会清空。

倍率设为 1、加成设为 0 可请求恢复原值。载入后仅开关请求可在新会话就绪时恢复，明确关闭或“关闭全部”会取消待恢复请求。单次操作和数值修改不会自动重放。

关闭游戏后，在游戏库排序旁选择“更新”，一次完成下载、校验及安装。Ctrl+Del 或按住 Menu 350 毫秒后点按 RB 可开关统一菜单；菜单使用鼠标与键盘操作，支持窗口 / 无边框模式。控件始终可点击，不可用时显示具体操作错误；新启动的客户端不会记住上次请求。本次仅进行静态/元数据及离线模拟验证，未启动或连接游戏、未改存档；实际效果及实体手柄操作仍未验证。

0.1.2 直接读取已验证的本地玩家控制关系，移除重复的原生函数检查及最多 16 个控制器的任意限制。已观察到 0.1.2 成功识别玩家，但用户报告生命并未真正恢复。0.1.3 改为调用游戏自身的生命恢复函数，同时检查结果和恢复后的数值；失败时关闭该开关并显示原因。被拒绝或无法确认的恢复需先选择“关闭全部”再重试。杀气和攻击倍率行为保持不变；用户已在旧版游戏中确认 0.1.3 能够恢复生命。当前构建下的实际效果仍待验证。
