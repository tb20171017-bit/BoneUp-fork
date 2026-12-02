# BoneUp-fork

一只陪你工作的 Windows 桌面猫咪，也是一款久坐提醒工具。

[![下载 Windows 版](https://img.shields.io/badge/下载_Windows_版-解压即用-D97757?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/tb20171017-bit/BoneUp-fork/releases/latest/download/BoneUp-fork-Windows.zip)

[直接下载 ZIP](https://github.com/tb20171017-bit/BoneUp-fork/releases/latest/download/BoneUp-fork-Windows.zip) · [版本说明与校验文件](https://github.com/tb20171017-bit/BoneUp-fork/releases/latest)

## v1.2.4 · 上下班也有自然的四脚步态

上班时猫咪从画面外走近键盘，停稳、转正并坐下；下班时先起身转向，再走到尾巴完全离开画面。上下班与换班共用四只脚交替迈步的动作，身体和尾巴自然跟随。

<img src="docs/images/commute.gif" alt="v1.2.4 猫咪四脚交替走来上班、转正坐下，下班后自然走出画面" width="360">

*使用本版实际绘制逻辑生成的 8 秒上下班演示；GIF 不含声音。加班返回也使用这套动作，坐下后恢复键鼠互动；走路不会额外重置统计，也不会进入休息模式。*

## 猫咪换班

在设置里选择毛色时立即预览，**保存新毛色后**，桌面上的猫咪才开始换班：新猫走近 → 两只猫弓背、猫叫拌嘴 → 老猫离开 → 新猫坐下接过键盘。

- 四只脚独立交替迈步，步伐跟随移动距离，落地时不再跟着身体上下飘。
- 身体和头轻轻起伏，尾巴稍慢半拍跟随；弓背经过收身、拱起和放松，两只猫的反应略微错开。
- 保留原有敲键速度和动作衔接；长按只冒出一次按键，猫爪按住键帽，松开后回弹。

<img src="docs/images/handover.gif" alt="v1.2.3 四脚交替迈步、身体与尾巴轻晃、自然弓背后交接键盘" width="360">

*使用本版实际绘制逻辑生成的换班演示；GIF 不含声音。换班期间计时和按键处理继续运行，静音或专注模式下不发声；连续保存不同毛色时只排队保留最后一次选择。*

## 键鼠互动

![猫咪敲键、UP 伸懒腰与鼠标跟随演示](docs/images/demo.gif)

*14 秒基础交互演示：左右爪敲键 → UP 伸懒腰且计时继续 → 自然接回敲键 → 鼠标跟随。新版 UP 反馈见下方。*

## v1.2.1 更新

- **置顶恢复**：被其他置顶窗口遮挡时自动恢复到前方，不抢键盘焦点；猫咪自己的设置和右键菜单照常使用。
- **UP 焕新反馈**：按钮按下回弹、计时归零呼应，猫咪伸展后抬头、耳朵与尾巴轻轻扬起，周围散开暖色光圈和星光。
- 点击后立即重新计时，不进入休息状态；打字可以随时自然接回，长按键和静音规则保持一致。

<img src="docs/images/up-refresh.gif" alt="UP 按钮回弹、猫咪伸展抬头与暖色光点反馈" width="360">

*使用实际绘制逻辑生成的动作预览。运行包内的 `BUILD-INFO.json` 标明版本、对应源码提交和程序校验值；Release 中同版本的 Source code 对应这份源码。系统安全界面和独占全屏游戏不保证覆盖。*

采用 C#、WPF 和 .NET Framework，直接绘制猫咪和动画，无需 Electron、Node.js 或后台服务。源码、随附素材及文档以 [MIT 许可证](LICENSE) 开放，欢迎修改、分发、商用和提交改进。

## 功能

- 左右爪分区敲键、键帽下沉回弹、对应位置冒出按键；长按只显示一次并保持按压。
- 单击 **UP** 后久坐计时立即归零重启，猫咪伸懒腰；输入随时自然接回敲键，不进入休息状态。
- 久坐时逐渐犯困，进度条随时长从绿到黄、红变化。
- 日 / 周 / 月统计，查看久坐与活动时间、站起次数。
- 多种猫咪毛色，设置中即时预览；暖色简洁设置界面。
- 保存新毛色后播放猫咪换班动画，选择预览或取消设置不会打断桌面猫咪。
- 右键猫咪打开快捷菜单，进入设置、总结或专注模式。
- 工作作息、午休、加班、任务提醒、音量与开机启动设置。

## 全部 15 款猫咪皮肤

每款都支持敲键、鼠标跟随、伸懒腰和换班。打开 **设置 → 猫咪与声音 → 毛色** 即可切换预览，保存后应用；在工作或加班的键盘场景中播放换班动画。

![猫咪毛色一览](docs/images/skins.png)

| 第一排 | 第二排 | 第三排 |
| --- | --- | --- |
| 榛果虎斑 | 海豹暹罗 | 雪球猫 |
| 奶油金渐层 | 奶油布偶 | 玳瑁猫 |
| 奶牛猫 | 英短蓝猫 | 燕尾服猫 |
| 三花猫 | 橘子猫 | 午夜黑猫 |
| 薄荷银渐层 | 银虎斑 | 卷卷 |

## 设置预览

<img src="docs/images/settings.png" alt="暖色设置窗口及猫咪毛色预览" width="640">

## 安装与使用

1. 点击上方 **下载 Windows 版**，下载 `BoneUp-fork-Windows.zip`。
2. 全部解压到准备长期存放的文件夹，双击 `BoneUp.exe` 即可运行，**不需要自己编译**。请保留旁边的 `assets` 文件夹。
3. 程序启动后，在桌面找到猫咪或在系统托盘找到 BoneUp。

直接运行版需要 Windows 10 / 11 与 .NET Framework 4.8，不需要管理员权限。当前版本没有代码签名。

直接运行版从解压目录启动；开机启动可在设置中关闭，移动文件夹前请先关闭开机启动。希望从源码安装的开发者仍可选择 **Code → Download ZIP**，解压后运行 `install.bat`；源码安装器需要 Windows PowerShell 5.1，会本地编译到 `%LOCALAPPDATA%\BoneUp` 并创建快捷方式。

- 拖动猫咪调整位置；右键打开快捷菜单。
- **UP**：重新开始一轮久坐计时，同时伸懒腰。
- **图表按钮**：打开日 / 周 / 月总结。
- **计时数字**：调整提醒间隔；**音量按钮**：调整音量与专注模式。
- 设置中的毛色可即时预览，保存后应用到桌面猫咪。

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

维护者生成预编译运行包：`powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\release.ps1 -Version 1.2.4`。输出 `dist/BoneUp-fork-Windows.zip` 和 `dist/SHA256SUMS.txt`，用于 GitHub Release。

## 致谢与许可

猫咪互动的设计参考了 [Chingyim/Clack-Clack](https://github.com/Chingyim/Clack-Clack) 的自然动作体验；本仓库保留 BoneUp 的 WPF 绘制与动画实现。

原作者：胡泽军（Zejun Hu）。本次开源版本以 [LICENSE](LICENSE) 为准，替代旧分发包中禁止修改和分发的个人使用条款。修改或分发时请保留 MIT 版权和许可声明。
