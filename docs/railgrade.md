# RAILGRADE trainer 1.0.0

Supports [RAILGRADE on Steam](https://store.steampowered.com/app/1355090/) for Windows, build **27142092**. The trainer requires HappyCheats **0.3.70 or later**. Trainer artwork appears from 0.3.80 onward. This is an independent package. The 0.3.80 standalone client still has its original 22 bundled games.

## Setup

1. Close RAILGRADE. In HappyCheats, choose **Library → Update** beside Sort, then **RAILGRADE → Add trainer**. If Steam discovery misses the game, select its installation folder in the Library and retry **Finish update**.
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

The inspected executable was `Railgrade/Binaries/Win64/Railgrade-Win64-Shipping.exe` (Unreal Engine 5.8.3, SHA-256 `4F97FEAE0A297D7A53D270810C13C3B878892EC2199EC988A8F3412CDD2DDCBA`). The game registers these targets through Unreal reflection.

- The local `LogisticsIsland.MainPlayerController` references `EconCore.HoldingsRelay`. Its clock advances by the frame delta scaled by `baseTimeSpeed` when runtime speed is positive. Freeze holds only the base rate. `ResetTime` clears both elapsed time and its stored counter. The trainer checks `GetPlaytime` afterward.
- Simulation pause uses `SetPlayerGameSpeed` and checks the controller's selected speed. Acceleration uses Unreal's global time dilation. The previous rate is restored only if the trainer still holds it.
- `LogisticsIslandGameMode.m_playerBank` provides the live `PlayerBank.m_money` integer used by the game's balance getter.
- `UnlockResearchComponent` supplies the active topic, its existing and required points, and `AddResearchPoints`. Only the remaining points for the active project are requested.

Offline checks cover the executable identity, installer ownership and rollback, command expiry, single-use actions, client cleanup, simulated missions, shared menu and synthetic controller input. Game launch, live effects, mission rankings and physical controllers are unverified.

## 中文说明

适用于 Windows Steam 构建 **27142092**。关闭游戏，在 HappyCheats 0.3.70 或更高版本的“游戏库 → 更新”中找到 RAILGRADE，选择“添加修改器”。保持客户端运行，进入带计时的备用关卡。在窗口或无边框模式下按 **Ctrl+Del**，或启用 Xbox 快捷键后按住 **Menu 350 毫秒再点按 RB**，用键盘和鼠标操作菜单。

“暂停计时”只冻结任务计时，列车继续运行。“暂停模拟”会停止列车和生产。加速请先选择 2、3 或 5 倍，再打开开关。资金可单次设置为 0 至 100,000,000 的整数。开启“无限资金”后，资金低于 100 万时自动补足。先选择项目再使用“完成研究”。

“全部关闭”可停止持续效果，无法撤销重置计时、资金改动和已完成的研究。游戏可能自动保存。切换关卡后请确认开关恢复，单次操作未重复。仅完成离线验证，尚未启动游戏或用实体手柄测试。
