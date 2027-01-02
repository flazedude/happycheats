# HappyCheats

Windows 游戏修改器合集，内置 23 款游戏的修改器，支持中英双语和统一游戏内菜单。今后可通过游戏库签名目录添加新修改器。

**[下载 HappyCheats.exe](https://github.com/flazedude/happycheats/releases/latest/download/HappyCheats.exe)** · [最新发行版](https://github.com/flazedude/happycheats/releases/latest) · [更新日志](CHANGELOG.md) · [English](README.md)

## 最新版本 · 0.3.84

关闭相关游戏后，选择**游戏库 → 更新 → 全部更新**，即可逐个更新已有的修改器。某款更新失败时，其他更新会继续。查看日志并解决问题后，即可重试剩余的更新。新修改器仍需单独点击**添加修改器**。[完整更新说明](docs/releases/0.3.84.zh.txt)

**客户端和修改器更新均优先从 JACK-NAS 下载。** HappyCheats 会同时检查各个官方更新源，选择通过验证的最新版本。如果 NAS 离线或尚未同步所需的更新包，客户端会依次尝试 JACK-PC、GPD-PC 和 GitHub。[更新源说明](docs/lan-updates.md)

## Steam 兼容性更新

如果安装时提示不支持当前游戏版本，请先关闭对应游戏，在游戏库中点击排序旁的**更新**，选择对应的修改器即可下载并安装。无需更换 HappyCheats 客户端。

| 修改器 | 新增支持的 Steam 构建 | 继续支持的构建 |
| --- | --- | --- |
| [RAILGRADE 1.0.2](docs/railgrade.md#中文说明) | 27809419 | 27142092 |
| [洗衣店模拟器 1.0.2](docs/cheats/laundry/1.0.2.zh.txt) | 27607359 | 22778860 |
| [生存日志 1.0.4](docs/survival-log.md#中文使用说明) | 27783103 | 27500070、26615062 |

## Dearbnb 设置

已内置 **[Dearbnb](docs/dearbnb.md)**。请先关闭游戏，在游戏库中选择 Dearbnb，点击“安装 / 更新”。载入游戏后，点击“增加金钱”默认增加 100,000，也可以自定义金额。还可增加当前任务的预算、增加技能点或提升一级。每次点击只执行一次，游戏可能会保存这些改动。

## 查找游戏

游戏库默认选择“已安装”。切回 HappyCheats 时，客户端会重新查找游戏。即使没有选中任何游戏，也会约每 15 秒自动检查一次。再次点击“已安装”可立即检查。

点击排序上方的“全部游戏”可查看完整列表。如果仍有游戏未被识别，请在完整列表中选择它，再点击“扫描 Steam”或“选择文件夹”。每台电脑会单独记住你选择的视图。

![HappyCheats 英文深色界面的游戏库与星露谷物语修改器](docs/images/happycheats-library.png)

*客户端截图，未运行游戏。*

## 开始使用

1. 下载上方的 **HappyCheats.exe**，在 **Windows x64** 上运行。包含完整客户端及该版本内置修改器；通过修改器库“更新”添加新游戏。启动器无需单独安装 .NET。
2. 选择游戏。Steam 安装路径会自动识别；未找到时使用“浏览”手动选择。
3. 保持游戏关闭，点击“安装 / 更新”，按游戏页面的提示完成设置。
4. 点击“启动游戏”，载入存档或角色。若页面提供“连接修改器”，请在载入后点击。
5. 等待状态显示已连接 / 就绪，再使用功能按钮或旁边标注的快捷键。保持 HappyCheats 运行，并选中当前游戏。

客户端默认中文；点击顶部的 **English** 可切换语言，选择会自动保存。

## 键盘与手柄

| 操作 | 快捷键 |
| --- | --- |
| 显示 / 隐藏统一游戏内菜单 | **Ctrl+Del** |
| 使用 Xbox/XInput 手柄显示 / 隐藏菜单 | 启用“Xbox 手柄快捷键”，**按住 Menu（☰）350 毫秒，再点按 RB** |
| 切换功能或输入数值 | 使用**鼠标和键盘**操作客户端或统一菜单 |
| 使用游戏专属功能快捷键 | 查看当前游戏页面显示的按键映射 |

统一菜单支持**窗口 / 无边框模式**，不支持独占全屏。手柄组合键只负责显示或隐藏菜单，不提供菜单行导航。打开菜单不会自动开启功能。[游戏内菜单说明](docs/in-game-menu.md)

## 游戏与设置

兼容性和可用功能取决于游戏版本。部分修改器为实验性功能；各游戏说明中列出了要求和验证范围。

| 游戏 | 游戏 | 游戏 |
| --- | --- | --- |
| [异星探险家 ASTRONEER](docs/astroneer.md) | [黑神话：悟空](docs/wukong.md) | [中国式家长](docs/chinese-parents.md) |
| [文明 VI](docs/civilization-vi.md) | [文明 VII](docs/civilization-vii.md) | [红色沙漠](docs/crimson-desert.md) |
| [艾尔登法环](docs/elden-ring.md) | [GTA V Enhanced · 故事模式](docs/gta-v-enhanced.md) | [酒店建筑师](docs/hotel-architect.md) |
| [洗衣店模拟器](modules/laundry/README.md) | [鬼武者：剑之道](docs/onimusha.md) | [影之刃零](docs/phantom-blade.md) |
| [医院计划 Project Hospital](docs/project-hospital.md) | [荒野大镖客 2 · 故事模式](docs/rdr2.md) | [星露谷物语](docs/stardew.md) |
| [黎明行者之血](docs/dawnwalker.md) | [巫师 3：狂猎 — 重制版](docs/witcher-3.md) | [甜蜜冰淇淋：冰淇淋店模拟器](docs/livin-cream.md) |
| [Nomad Drive](docs/nomad-drive.md) | [生存日志](docs/survival-log.md) | [Builder Simulator](docs/builder-simulator.md) |
| [Dearbnb](docs/dearbnb.md) | [RAILGRADE](docs/railgrade.md#中文说明) | |

完整客户端还内置了[甜蜜冰淇淋 1.0.6](docs/cheats/livin-cream/1.0.6.zh.txt)（支持 Steam 版本 27453098 和 26664226）及[生存日志 1.0.4](docs/cheats/survival-log/1.0.4.zh.txt)（支持 27783103、27500070 和 26615062）。

请使用各游戏说明中支持的单人 / 离线模式。资源和进度改动可能被游戏保存；关闭功能不会撤销之前的改动。

## 更新与帮助

游戏库中“更新”按钮上的红色数字显示[可添加的新修改器和已安装游戏可用的修改器更新](docs/individual-cheat-updates.md)总数。

HappyCheats 会在后台下载已签名的客户端更新。打开“客户端更新”查看进度和更新说明，准备好后选择“重启并安装”。如需单独更新修改器，请先关闭对应游戏，再点击游戏库中排序旁的“更新”。使用 0.3.70 至 0.3.76 版客户端时，也可以在这里选择“添加修改器”单独添加 Dearbnb。

遇到问题可[提交反馈](https://github.com/flazedude/happycheats/issues)，附上 HappyCheats 版本、游戏版本以及客户端显示的状态或错误。

[更新帮助](docs/updates.md) · [开发说明](docs/development.md) · [验证记录](docs/validation.md)
