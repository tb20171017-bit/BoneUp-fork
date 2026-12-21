# BoneUp-fork

一只陪你工作的 Windows 桌面猫咪，也是一款久坐提醒工具。

[![下载 Windows 版](https://img.shields.io/badge/下载_Windows_版-解压即用-D97757?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/tb20171017-bit/BoneUp-fork/releases/latest/download/BoneUp-fork-Windows.zip)

[直接下载 ZIP](https://github.com/tb20171017-bit/BoneUp-fork/releases/latest/download/BoneUp-fork-Windows.zip) · [版本说明与校验文件](https://github.com/tb20171017-bit/BoneUp-fork/releases/latest)

## v1.3.7 · 今天谁来接班？

卷毛哥朝键盘走来，刀疤猫先压低身子，再拱起背。两只猫互相喵了两句，碰个爪，刀疤猫转身让出座位。

<p align="center">
  <img src="docs/images/handover.gif" alt="刀疤猫、卷毛哥和橘子团子轮流走来，弓背、拌嘴、碰爪交接键盘" width="370">
  <img src="docs/images/commute.gif" alt="橘子团子离开键盘，侧身走出画面，再走回来坐下" width="356">
</p>

走路时四只爪子交替落地，肩膀和后背随脚步起伏，尾尖慢半拍。上班、下班和换班都用这套动作。三只猫各有自己的[问候和回应声](docs/cat-voices.md)，开启专注模式就会静音。

右键猫咪，打开 **设置 → 桌面猫咪 → 选择搭档**。点头像即可预览。工作或加班时，保存新搭档后才会播放换班动画。

## 和猫咪一起工作

- **打字**　两只爪子分区敲键。键帽下沉回弹，键名从对应位置冒出。长按只冒出一次，松开后才抬爪。
- **起来活动**　久坐进度从绿色变为黄色、红色，猫咪也会渐渐犯困。单击 **UP** 立即重新计时，猫咪伸个懒腰，随时可以接着打字。
- **午间作息**　工作日默认 11:50 吃粮，12:30 午睡，13:30 回到键盘。原有作息会保留，可在 **设置 → 作息与提醒** 调整。
- **查看总结**　点击图表按钮，按日、周或月查看久坐、活动、站起次数和最长连坐时间。活动时长根据离开键鼠的时间估算。
- **桌面显示**　拖动猫咪调整位置。普通窗口上方保持置顶，系统安全界面和独占全屏游戏可能遮挡桌宠。下班后猫咪走出画面，减少后台刷新。

[上下班演示](docs/images/commute.gif) · [UP 反馈](docs/images/up-refresh.gif) · [午间演示](docs/images/noon-routine.gif) · [历次更新](https://github.com/tb20171017-bit/BoneUp-fork/releases)

<p align="center">
  <img src="docs/images/demo.gif" alt="刀疤猫分爪打字、长按、移动鼠标、点击 UP 伸展和待机扶帽" width="360">
</p>

*动图由程序离屏绘制，使用模拟键鼠输入。演示缩短了待机和上下班之间的等待时间。*

## 三位搭档

<img src="docs/images/skins.png" alt="从左到右依次为刀疤猫、卷毛哥、橘子团子" width="730">

首次使用默认选择刀疤猫。可以随时预览另外两位搭档。

## 设置预览

<img src="docs/images/settings.png" alt="卷毛哥设置预览，左侧选择搭档，右侧调整外观、互动和声音" width="680">

## 安装与使用

1. 点击上方 **下载 Windows 版**，下载 `BoneUp-fork-Windows.zip`。
2. 全部解压到准备长期存放的文件夹，双击 `BoneUp.exe` 即可运行，**不需要自己编译**。请保留旁边的 `assets` 文件夹。
3. 程序启动后，在桌面找到猫咪或在系统托盘找到 BoneUp。

压缩包内的 `BUILD-INFO.json` 记录版本号、源码提交和程序的 SHA-256。可用同一版本的 `SHA256SUMS.txt` 校验下载的 ZIP。

升级前，请先右键托盘图标退出旧版。直接运行版需要 Windows 10 / 11 与 .NET Framework 4.8，不需要管理员权限。当前版本没有代码签名。

直接运行版从解压目录启动；开机启动可在设置中关闭，移动文件夹前请先关闭开机启动。希望从源码安装的开发者仍可选择 **Code → Download ZIP**，解压后运行 `install.bat`；源码安装器需要 Windows PowerShell 5.1，会本地编译到 `%LOCALAPPDATA%\BoneUp` 并创建快捷方式。

- 拖动猫咪调整位置；右键打开快捷菜单。
- **UP**：重新开始一轮久坐计时，同时伸懒腰。
- **图表按钮**：打开日 / 周 / 月总结。
- **计时数字**：调整提醒间隔；**音量按钮**：调整音量与专注模式。
- 设置中的角色可即时预览，保存后应用到桌面猫咪。

活动时间依据离开电脑的空闲时长等规则估算，不是身体姿态传感器的测量值。UP 是手动重置提示，不会启动活动计时。

## 本地数据与键鼠同步

配置与统计保存在 `%APPDATA%\BoneUp` 下的 `config.json`、`state.json`、`history.json`。程序没有账号系统，也不上传这些数据。

键鼠同步通过 Windows 键盘钩子和鼠标状态驱动动画，按键名称仅在内存中短暂用于动画，不写入历史统计。可在设置里关闭键鼠同步或隐藏漂浮按键名称。

直接运行版：关闭开机启动、退出程序后删除解压目录即可。源码安装版：运行 `uninstall.bat`。两种方式均保留个人配置和统计；如需彻底移除，可自行备份后删除上述数据目录。

## 从源码构建

在仓库根目录打开 PowerShell：

```powershell
.\src\build.bat
```

输出为 `src\BoneUp.exe`。直接运行时需要把 `assets` 文件夹放在可执行文件旁边；安装器会自动完成这一步。

生成可分享的源码安装包：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\src\pack.ps1
```

输出为 `dist\BoneUp-source.zip`，包含明文源码、素材、许可证和安装脚本，不包含个人配置、统计、旧备份或评审文件。

| 路径 | 内容 |
| --- | --- |
| `src/BoneUp.cs` | 作息、提醒、统计、设置、托盘及程序入口 |
| `src/CatWidget.cs` | 猫咪绘制、动画、键鼠同步及桌面 UI |
| `assets/` | 图标、音效和提醒视频 |
| `scripts/install.ps1` | 从源码构建和安装 |
| `scripts/uninstall.ps1` | 卸载程序，保留个人数据 |
| `src/pack.ps1` | 生成源码分发包 |

兼容系统编译器的 C# 5 语法；没有 NuGet 依赖。贡献流程见 [CONTRIBUTING.md](CONTRIBUTING.md)。

维护者生成预编译运行包：`powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\release.ps1 -Version 1.3.7`。输出 `dist/BoneUp-fork-Windows.zip` 和 `dist/SHA256SUMS.txt`，用于 GitHub Release。

## 致谢与许可

猫咪互动的设计参考了 [Chingyim/Clack-Clack](https://github.com/Chingyim/Clack-Clack) 的自然动作体验；本仓库保留 BoneUp 的 WPF 绘制与动画实现。

原作者：胡泽军（Zejun Hu）。本次开源版本以 [LICENSE](LICENSE) 为准，替代旧分发包中禁止修改和分发的个人使用条款。修改或分发时请保留 MIT 版权和许可声明。
