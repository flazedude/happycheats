# Dearbnb for Steam

[Dearbnb](https://store.steampowered.com/app/4338180/Dearbnb/) is a single-player property management game. Trainer package **1.0.1** adds the Library icon and game logo for HappyCheats 0.3.80 and newer. The in-game plugin **1.0.0** supports Steam app **4338180**, [build 27476004](https://steamdb.info/app/4338180/depots/). The plugin checks the installed Gameshaft assembly before enabling any grants.

## Install the trainer

1. Close Dearbnb. HappyCheats **0.3.77** includes the trainer. Select **Dearbnb → Install / update**. On **0.3.70–0.3.76**, choose **Library → Update → Dearbnb → Add trainer** instead. If Steam discovery misses the game, switch to **All games** when available, select the folder containing `Dearbnb.exe` and retry setup.
2. Launch Dearbnb normally and load your game. Keep HappyCheats open with Dearbnb selected. Use the client or press **Ctrl+Del** in windowed or borderless mode. With Xbox shortcuts enabled, hold **Menu for 350 ms** and tap **RB** to toggle the same menu. Operate the controls with a keyboard and mouse.
3. Enter a whole amount and apply it once. Check the balance before repeating a request, particularly if the game paused or did not reply.

| Action | Default | Valid amount per click | Effect |
| --- | ---: | ---: | --- |
| Add money | $100,000 | $1–$10,000,000 | Increases your main balance. Existing money stays in the account. |
| Add quest budget | $10,000 | $1–$1,000,000 | Increases the separate allowance while inside the active quest property. |
| Add skill points | 10 | 1–1,000 | Grants unspent points for your skill tree. |
| Next rank | One rank | One click | Fills prestige to the next threshold and lets the game handle unlocks. Unavailable at the last rank. |

If a quest shows its own budget, use **Add quest budget** for that property. **Add money** still targets your personal funds. The cash grant does not report sales or rental income to earnings tasks.

**Changes can persist through normal saves and autosaves.** These are one-time actions. Disable all and removing the plugin cannot undo them. No action repeats when loading or changing scenes. The trainer never calls the save routine or edits save files itself.

## Compatibility and checks

The installer verifies the BepInEx 5.4.23.5 Windows x64 loader and plugin. It preserves conflicting mods, checks the game is closed and records ownership. **Remove trainer** leaves the shared loader available for other mods. If a Steam update changes `Dearbnb_Data/Managed/Gameshaft.dll`, check for a compatible trainer in Library Update.

Build with `scripts/Build-Dearbnb.ps1` (optional `-GameDirectory`). Use `scripts/Test-Dearbnb.ps1` for the plugin fixtures and payload checks, and `dotnet run --project tests/HappyCheats.Tests -c Release -- --dearbnb` for module and installer fixtures. The full offline suite includes the shared menu and synthetic controller checks. Static inspection and fixtures do not establish live gameplay, loader startup, physical-controller behavior or exclusive-fullscreen support.

## 中文说明

支持 Steam 版本 **27476004**。请先关闭 Dearbnb。HappyCheats **0.3.77** 已内置此修改器，在游戏库中选择 **Dearbnb → 安装 / 更新** 即可。使用 **0.3.70 至 0.3.76** 版客户端时，请选择 **游戏库 → 更新 → Dearbnb → 添加修改器**。如果没有找到游戏，可切换到“全部游戏”（如有此选项），选择包含 `Dearbnb.exe` 的文件夹后重试。

进入游戏并载入存档后，在客户端或窗口化、无边框模式下的 **Ctrl+Del** 菜单中操作。启用 Xbox 快捷键后，也可以按住 **Menu 350 毫秒再轻按 RB** 开关菜单，使用键鼠操作。

- **增加金钱** 默认增加 100,000，单次可增加 1 至 10,000,000。只增加个人资金。
- **增加任务预算** 默认增加 10,000，单次可增加 1 至 1,000,000。请先进入当前任务房产。
- **增加技能点** 默认增加 10 点，单次可增加 1 至 1,000 点。
- **提升一级** 补足升到下一级所需的声望，由游戏处理解锁。满级时无法使用。

每次点击只执行一次，切换场景或存档后不会重放。游戏存档或自动保存可能保留变化，全部关闭和移除修改器都无法撤销。若等待回复超时，请先核对数值再试。仅完成离线检查，未启动游戏或验证实体手柄。
