[English](../../README.md) · [Русский](../../README.ru.md) · [Deutsch](README.de.md) · [Español](README.es.md) · [Français](README.fr.md) · [Português (BR)](README.pt-BR.md) · [Українська](README.uk.md) · **简体中文** · [日本語](README.ja.md) · [한국어](README.ko.md)

# VoxLane

用 Android 手机当作 Windows 麦克风，同时通过连接到手机的耳机收听电脑上的游戏声音。语音和电脑音频可以在同一局域网内双向传输。所有功能都免费，无需注册或订阅。

Windows 版、Android 版和网站默认跟随系统语言。你也可以手动选择简体中文、英语、俄语、乌克兰语、德语、法语、西班牙语、巴西葡萄牙语、日语或韩语。

[官网](https://coverushka.github.io/VoxLane/?lang=zh-CN) · [最新版本](https://github.com/CovERUshKA/VoxLane/releases/latest) · [公开 API](../../SDK/README.md) · [构建指南](../Build.md)

<img src="../../docs/assets/screens/zh-CN/windows.png" width="72%" alt="Windows 版的麦克风调节和立体声音频回传设置"> <img src="../../docs/assets/screens/zh-CN/android.png" width="23%" alt="Android 版的麦克风控制和电脑音频接收状态">

**外观。** 在应用或网站顶部选择主题。显示器图标表示跟随系统，太阳表示浅色，月亮表示深色。每个应用和浏览器都会分别保存设置。 在 Android 上，点按顶部的主题图标，或在更新选项旁找到主题设置。

## 下载

| 适用对象 | 文件 |
| --- | --- |
| Windows 10/11 x64 | 选择[安装包 (VoxLane-Setup.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane-Setup.exe)或[便携版 (VoxLane.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.exe)。两者都包含 .NET、Android 安装包和麦克风音频效果模块。 |
| Android 8 及以上 | [下载 APK](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.apk) |
| 开发者 | [SharedMic SDK 和示例](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SharedMic-SDK.zip) |

**安装 Windows 版。** 运行 `VoxLane-Setup.exe`，选择安装文件夹，然后按向导提示操作。使用便携版时，直接运行 `VoxLane.exe` 即可。

Windows 版文件未进行数字签名。请在 PowerShell 中运行 `Get-FileHash .\VoxLane-Setup.exe -Algorithm SHA256`，并将得到的 SHA-256 与[该版本的校验值](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SHA256SUMS.txt)进行比对。如果之前通过 MSI 安装了 VoxLane，请在应用内更新。持续集成（CI）自动构建的 APK 使用临时密钥签名。

## 从 1.1 版开始更新应用

如果你还在使用 1.0 版，请先从[发布页面](https://github.com/CovERUshKA/VoxLane/releases/latest)下载 Windows 和 Android 的最新版，在两台设备上分别手动安装。

之后，每个应用都会在启动 15 秒后检查更新，并在保持打开期间每 6 小时检查一次。在电脑上点击**更新**，在 Android 上点按 **VoxLane** 下方的版本号。你可以在这里关闭自动检查、手动检查更新或开始下载。安装前请先断开手机与电脑的连接，再分别在两台设备上确认安装。

## 首次连接

1. 在电脑上打开 VoxLane，将手机连到同一个可信网络。电脑可以通过网线连接路由器。若 Windows 防火墙询问是否允许访问，请只允许专用网络。
2. 在电脑端的**游戏麦克风**列表中，选择已启用 MixDeckMic v2 的输入设备所对应的 **APO** 选项。如需添加效果，请打开 **APO 设置 → 选择麦克风并管理 APO**。在游戏里选择同一个录音设备。如果已经安装 VB-CABLE，而且只想传入手机的声音，也可以在 VoxLane 和游戏中都选择 **CABLE Output**。
3. 将耳机连接到手机。要听立体声，请在**麦克风**下选择**手机**。如需接收电脑声音，连接前先在 Android 版中开启 **Windows 音频**。
4. 在 Android 版的[连接界面](../../docs/assets/screens/zh-CN/pairing.png)点击**扫描二维码**，扫描你自己电脑上 VoxLane 当前显示的连接码。点击**连接**，允许应用使用麦克风。截图中的数据仅供演示。
5. 在电脑端的 **Windows 声音**下选择游戏正在使用的输出设备，并打开开关。该设备播放的所有声音都会同步传到手机，包括通知音。电脑原来的输出设备仍会继续播放。

电脑扬声器的声音可能被手机麦克风拾取并造成啸叫，建议使用耳机。

在 Android 12 及以上版本中，可在连接前或连接时选择**手机**或 **Bluetooth**。请允许访问附近的设备并为耳机启用通话。耳机断开时，VoxLane 会切换到手机麦克风和扬声器，保持电脑连接和静音状态。除非手动选择手机，否则重新连接耳机后会恢复蓝牙。要听立体声，请使用手机麦克风。

音频通过 TLS 传输。应用内扫描的连接二维码包含核对电脑证书所需的信息。手动输入六位 PIN 码时无法进行这项核对。请勿公开连接二维码、PIN 码或 IP 地址，也不要在路由器上设置端口转发。

## 从 Android 快捷设置一键连接（可选，1.3.0）

1. 断开手机连接，在 Windows 版 VoxLane 的“设置”中开启“登录 Windows 时启动”和“最小化到系统托盘”。在“快速连接”中点击“生成二维码”，生成专用连接码。
2. 在 Android 版 VoxLane 中点击“扫描二维码”，扫描这个码，然后点击“记住电脑”。若要通过 Galaxy Buds 收听，请在电脑上选择游戏使用的音频输出，在电脑端设置中为已保存的手机开启“传输 Windows 声音”，并在手机上开启“Windows 音频”。
3. 首次点击“连接”，授予所需权限后断开连接。点击“添加到快捷设置”（Android 13 及以上版本），或编辑快捷设置面板，手动添加 VoxLane。点击该图块即可连接，按提示解锁手机。再次点击即可断开。

请勿分享此码。若电脑 IP 地址发生变化，请重新扫描电脑端设置中的二维码。要取消授权，请在同一页面点击“撤销访问权限”。要退出程序，请右键点击系统托盘图标，选择“退出”。

## 与 MixDeck 一起使用

VoxLane 与 [MixDeck 1.3 及以上版本](https://github.com/CovERUshKA/MixDeck/releases/latest)可以分别安装。共享输入设备前，请关闭不支持共享的旧版 MixDeck。已经启用的 v2 效果可以保留。两个应用应在同一 Windows 账户、同一会话下以相同的权限运行，建议都用普通用户权限启动。

在 MixDeck 中开启**传入麦克风**和**自动闪避**。MixDeck 检测的是经过 VoxLane **增益**和**噪声门**处理、尚未经过 MixDeck **播放时的人声音量**调节的语音信号。你可以在 MixDeck 中设置人声触发阈值和音乐衰减幅度。手机没有传入语音时，效果仍可能响应原始麦克风的信号。本地播放的音乐音量可以单独调节。

**如需将整个输入静音，请在游戏中关闭麦克风。** **Ctrl+Alt+M** 只控制手机传入的语音，其他音源可能仍会被听到。即使在 VoxLane 中排除了原始麦克风，手机静音或断开连接后，原始麦克风也会恢复。

## 多个应用共享同一个音频效果

在同一 Windows 会话中，最多可接入 16 个本地音源。应用通过仅限当前用户使用的命名管道发送音频。VoxLane 和 MixDeck 都可以自动启动辅助进程。最后一个音源断开后，该进程会退出。

SDK 支持发送 PCM 音频、读取运行状态和信号电平。客户端无法通过 SDK 获取原始麦克风音频。

- [快速入门、NuGet 包和 C# 示例](../../SDK/README.md)
- [Python 示例](../../SDK/samples/python/tone.py) · [通信协议](../../SDK/PROTOCOL.md) · [SDK 的 MIT 许可证](../../SDK/LICENSE)

使用 APO 需要兼容且已启用的录音设备，并打开系统音频效果。如果驱动程序已经占用了效果插槽，安装程序会保留原有的第三方效果。原始音频采集和部分独占模式可能会跳过效果处理。

更改 APO 需要单独确认管理员权限，并会重启 Windows Audio 服务。卸载应用后，共享效果会保留。请等所有应用都不再需要它时，再从 APO 设置中移除。

## 更多资料

[故障排查](../Setup.md) · [安全与隐私](../../SECURITY.md) · [构建与测试](../Build.md) · [第三方组件声明](../../THIRD_PARTY_NOTICES.md) · [版本历史](../../CHANGELOG.md)
