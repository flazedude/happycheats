# RAILGRADE trainer

[Package 1.0.2](cheats/railgrade/1.0.2.en.txt) supports [RAILGRADE on Steam](https://store.steampowered.com/app/1355090/) for Windows, builds **27809419** and **27142092**. HappyCheats **0.3.83** bundles RAILGRADE 1.0.1, which only supports the older build.

## Setup

1. Close RAILGRADE. In HappyCheats **0.3.70 or later**, choose **Library → Update** beside Sort, then **RAILGRADE → Update** or **Add trainer**. If 1.0.2 is already in your Library, use **Install / update** on the game page for setup or repair. If Steam discovery misses the game, use **Browse folder** to select its installation folder and retry.
2. Leave HappyCheats open, select RAILGRADE, start the game normally and load a mission. Wait for the mission connection. Use the client or the [shared menu](in-game-menu.md) in windowed or borderless mode.
3. Press **Ctrl+Del** or, with Xbox shortcuts enabled, hold **Menu for 350 ms and tap RB**. Use the mouse and keyboard for the menu controls.

## First playtest

Choose a spare, **timed** mission. The game may autosave progress. Money, research and timer resets can persist after you turn off the trainer.

| Control | What to check |
| --- | --- |
| Freeze mission timer | Watch the clock for ten seconds. Trains should keep moving. Turn it off and check that timing resumes. |
| Reset mission timer | Reset elapsed time to zero once. With freeze off, check that it starts counting again. |
| Game speed | Start at normal in-game speed. Choose 2×, 3× or 5× and turn the switch on. Check train movement and turn it off to restore the prior rate. |
| Pause simulation | Check that trains and production stop. Turn it off to resume the previous in-game speed. If the game refuses the change, close any modal menu and use its normal time controls. |
| Set money | Enter a whole amount from 0 to 100,000,000. Check the balance, then spend some to verify that a single edit stays spent. |
| Unlimited money | Let the balance fall below 1,000,000 and check that it refills. Higher balances are left alone. Switch this off before entering a lower balance. |
| Finish research | Choose a project and apply once. Confirm that the project completes and that the next project starts normally. |

Change missions once with a toggle on. Requested toggles should return after loading. Money edits, resets and research should never repeat. **Disable all** cancels pending requests and stops ongoing effects. If an acknowledgement times out, check the result before repeating the action.

## Compatibility and verification

The installer checks the Steam shipping executable and the eight runtime files, preserves unrelated mods and refuses conflicting loader files. Close the game before setup or removal. The trainer uses the pinned UE4SS dependency and the Unreal Engine 5.8 profile. It routes commands through the local mission controller, validates the active game mode and reads back each operation. It does not edit save files directly.

Both builds use `Railgrade/Binaries/Win64/Railgrade-Win64-Shipping.exe` and Unreal Engine 5.8.3. The module checks the executable itself even when the Steam build label is available.

| Steam build | Shipping executable SHA-256 |
| --- | --- |
| 27809419 | `DAF5082850EF748C46424A2EFC553B0EB05AC85B73D44061249C514BA620A516` |
| 27142092 | `4F97FEAE0A297D7A53D270810C13C3B878892EC2199EC988A8F3412CDD2DDCBA` |

Read-only inspection of build 27809419 confirmed the reflected classes and signatures for ten game functions and five engine functions. The eleven property names used by the trainer retained their types and offsets from 27142092. The Lua bindings still use Unreal reflection by name.

- The local `LogisticsIsland.MainPlayerController` references `EconCore.HoldingsRelay`. Its clock advances by the frame delta scaled by `baseTimeSpeed` when runtime speed is positive. Freeze holds only the base rate. `ResetTime` clears both elapsed time and its stored counter. The trainer checks `GetPlaytime` afterward.
- Simulation pause uses `SetPlayerGameSpeed` and checks the controller's selected speed. Acceleration uses Unreal's global time dilation. The previous rate is restored only if the trainer still holds it.
- `LogisticsIslandGameMode.m_playerBank` provides the live `PlayerBank.m_money` integer used by the game's balance getter.
- `UnlockResearchComponent` supplies the active topic, its existing and required points, and `AddResearchPoints`. Only the remaining points for the active project are requested.

After building the payload, run `scripts/Test-Railgrade.ps1 -GameDirectory '<RAILGRADE installation folder>'` in PowerShell 7 to verify the installed executable and engine version without starting the game. Omit the directory to check just the package and simulated gameplay. Other offline checks cover installer ownership and rollback, command expiry, single-use actions, client cleanup, shared menu and synthetic controller input. Game launch, live effects, mission rankings and physical controllers are unverified.

## 中文说明

修改器 **1.0.2** 支持 Windows Steam 构建 **27809419** 和 **27142092**。HappyCheats **0.3.83** 内置的 1.0.1 仅支持旧版游戏。请先关闭游戏，在 HappyCheats **0.3.70** 或更新版本的游戏库中点击排序旁的“更新”，找到 RAILGRADE，选择“更新”或“添加修改器”。如果游戏库已有 1.0.2，可在游戏页面选择“安装 / 更新”进行安装或修复。如未检测到游戏，请用“选择文件夹”指定游戏安装目录后重试。

保持客户端运行，进入带计时的备用关卡。在窗口或无边框模式下按 **Ctrl+Del**，或启用 Xbox 快捷键后按住 **Menu 350 毫秒再点按 RB**，用键盘和鼠标操作菜单。

“暂停计时”只冻结任务计时，列车继续运行。“暂停模拟”会停止列车和生产。加速请先选择 2、3 或 5 倍，再打开开关。资金可单次设置为 0 至 100,000,000 的整数。开启“无限资金”后，资金低于 100 万时自动补足。先选择项目再使用“完成研究”。

“全部关闭”可停止持续效果，无法撤销重置计时、资金改动和已完成的研究。游戏可能自动保存。切换关卡后请确认开关恢复，单次操作未重复。仅完成离线验证，尚未启动游戏或用实体手柄测试。
