# BoneUp-fork

一只陪你工作的 Windows 桌面猫咪，也是一款久坐提醒工具。

![猫咪敲键、UP 伸懒腰与鼠标跟随演示](docs/images/demo.gif)

*14 秒循环演示：左右爪敲键 → UP 伸懒腰且计时继续 → 自然接回敲键 → 鼠标跟随。画面由当前版本的实际绘制与动画逻辑生成，输入为演示输入。*

采用 C#、WPF 和 .NET Framework，直接绘制猫咪和动画，无需 Electron、Node.js 或后台服务。源码、随附素材及文档以 [MIT 许可证](LICENSE) 开放，欢迎修改、分发、商用和提交改进。

## 功能

- 左右爪分区敲键、键帽下沉回弹、对应位置冒出按键；长按只显示一次并保持按压。
- 单击 **UP** 后久坐计时立即归零重启，猫咪伸懒腰；输入随时自然接回敲键，不进入休息状态。
- 久坐时逐渐犯困，进度条随时长从绿到黄、红变化。
- 日 / 周 / 月统计，查看久坐与活动时间、站起次数。
- 多种猫咪毛色，设置中即时预览；暖色简洁设置界面。
- 右键猫咪打开快捷菜单，进入设置、总结或专注模式。
- 工作作息、午休、加班、任务提醒、音量与开机启动设置。

## 界面与毛色

设置中切换毛色即可预览，保存后应用到桌面猫咪。

<img src="docs/images/settings.png" alt="暖色设置窗口及猫咪毛色预览" width="640">

<details>
<summary>查看 15 种猫咪毛色</summary>

![猫咪毛色一览](docs/images/skins.png)

</details>

## 安装与使用

1. 点击仓库 **Code → Download ZIP**，把文件全部解压。
2. 双击根目录的 `install.bat`，等待本地编译和安装完成。
3. 程序启动后，在桌面找到猫咪或在系统托盘找到 BoneUp。

需要 Windows 10 / 11、.NET Framework 4.8 和 Windows PowerShell 5.1。安装器使用系统自带 C# 编译器，不下载第三方依赖，不需要管理员权限。当前版本没有代码签名。

安装目录为 `%LOCALAPPDATA%\BoneUp`，桌面和开始菜单会创建快捷方式；开机启动可在设置中关闭。

- 拖动猫咪调整位置；右键打开快捷菜单。
- **UP**：重新开始一轮久坐计时，同时伸懒腰。
- **图表按钮**：打开日 / 周 / 月总结。
- **计时数字**：调整提醒间隔；**音量按钮**：调整音量与专注模式。
- 设置中的毛色可即时预览，保存后应用到桌面猫咪。

活动时间依据离开电脑的空闲时长等规则估算，不是身体姿态传感器的测量值。UP 是手动重置提示，不会启动活动计时。

## 本地数据与键鼠同步

配置与统计保存在 `%APPDATA%\BoneUp` 下的 `config.json`、`state.json`、`history.json`。程序没有账号系统，也不上传这些数据。

键鼠同步通过 Windows 键盘钩子和鼠标状态驱动动画，按键名称仅在内存中短暂用于动画，不写入历史统计。可在设置里关闭键鼠同步或隐藏漂浮按键名称。

卸载请运行 `uninstall.bat`，默认保留个人配置和统计。如需彻底移除，可自行备份后删除上述数据目录。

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

## 致谢与许可

猫咪互动的设计参考了 [Chingyim/Clack-Clack](https://github.com/Chingyim/Clack-Clack) 的自然动作体验；本仓库保留 BoneUp 的 WPF 绘制与动画实现。

原作者：胡泽军（Zejun Hu）。本次开源版本以 [LICENSE](LICENSE) 为准，替代旧分发包中禁止修改和分发的个人使用条款。修改或分发时请保留 MIT 版权和许可声明。
