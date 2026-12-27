# 浮幕 · DanmakuLite

一个可以置顶的 Windows 桌面弹幕姬。把直播间的弹幕、礼物和醒目留言（SC）放在手边，缩成迷你模式后只留输入框和一行可选字幕。

**[下载最新版](https://github.com/gehongyan/DanmakuLite/releases/latest)** · [使用指南](docs/usage.md) · [构建与发布](docs/release.md) · [MIT 许可](LICENSE)

<p>
  <img src="design/native-chat.png" alt="深色弹幕窗中的模拟弹幕、粉丝牌、礼物和醒目留言" width="336">
  <img src="design/native-light.png" alt="浅色弹幕窗中的同一组模拟消息" width="336">
</p>

截图和离线原型中的主播、观众、消息、字幕和直播状态均为模拟数据。示例房间用 `DEMO-01` 至 `DEMO-06` 标记，实际连接时请使用 B 站数字房间号或直播链接。

## 开始使用

1. 在 **Windows x64** 上安装 [.NET 10 桌面运行时（Desktop Runtime x64）](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)。缺少运行时时，安装程序会提示打开下载页。
2. 从 [GitHub Releases](https://github.com/gehongyan/DanmakuLite/releases/latest) 下载文件名以 `-win-x64-Setup.exe` 结尾的安装包，按向导安装。
3. 输入房间号、直播链接或主播名。扫码登录后可以浏览关注、发弹幕和使用当前房间已解锁的表情。

浮幕是独立开发的非官方客户端，与哔哩哔哩无隶属关系。直播间权限、平台接口和网络环境都可能影响可用性。

## 小窗与迷你模式

迷你模式最小为 240 × 54，开启字幕后默认高 80。点字幕条右侧箭头可临时展开多行字幕，底部仍能发弹幕。

![迷你模式中的字幕回看和弹幕输入框](design/native-review.png)

- **看直播时**，点主播头像打开直播间，点主播名切房，右击主播名可复制链接或房间号。拖动弹幕区移动小窗。
- **辨认主播时**，主播本人发的弹幕和能确认由本人发起的活动会带「主播」标记。「设置 → 消息显示」可开启「消费等级」，在粉丝牌前显示 B 站提供的等级，默认关闭。
- **调整外观时**，可分别设置背景和前景的不透明度。高对比文字和描边也跟随前景不透明度。配色可以跟随系统或窗口背后的画面，也可以固定为深色或浅色。
- **收到礼物时**，金瓜子礼物会显示标价合计。盲盒开出的礼物还会注明盲盒名称和每盒标价。
- **查看互动时**，切到「互动」标签单独看上舰、关注、天选等消息。「设置 → 直播事件」可以分别开关 33 类事件。「消息显示」控制昵称、粉丝牌、金额等细节。
- **查看统计时**，在「设置 → 直播间统计」选择在线、看过、点赞等指标。7 项统计默认全部关闭，收到数据后在弹幕窗顶部更新。
- **希望账号进房时**，可在设置顶部开启「以账号进入并保持在线」。此项默认关闭，是否向其他观众展示进场提示由 B 站决定。[查看在线状态和停止方式](docs/usage.md#账号进房与观看心跳-可选)
- **只想发弹幕时**，点右上角的键盘图标切到迷你模式，按 Enter 发送，按 Esc 还原。登录后未开播时也可以提交弹幕。普通模式下点具体表情会直接发出，保留文字草稿。
- **没听清上一句时**，在字幕条上滚动逐句回看，或点右侧箭头展开最近 200 句字幕。上滚时转写照常进行，点「回到实时」继续跟随。

## 字幕与翻译 [可选]

首次使用时点 **CC** 打开字幕设置。FFmpeg 负责提取直播音频，语音模型在本机识别。默认使用轻量中文模型，也可选择多语言模型，自动识别或指定普通话、粤语、英语、日语和韩语。

开启字幕时若找不到 FFmpeg，浮幕会先询问。确认后可通过 WinGet、Chocolatey 或 [Gyan 便携版](https://www.gyan.dev/ffmpeg/builds/) 安装。也可以在设置中直接选本机的 `ffmpeg.exe`。

翻译默认关闭。在设置里可以为三个区域分别开关翻译、选择服务和语言方向。比如，把主播的日语和收到的日语弹幕译成中文，再把自己的中文草稿译成日语。

| 区域 | 什么时候翻译 | 译文显示在哪里 |
| --- | --- | --- |
| 主播字幕 | 每句语音转写定稿后 | **译文仅在你的字幕栏显示，不会作为弹幕发到直播间。** |
| 收到的弹幕 | 浏览时新收到的普通文本弹幕 | 译文在弹幕列表中显示，消息密集时会跳过部分弹幕。 |
| 待发弹幕 | 输入草稿后点「文A」翻译图标 | 双语预览中点「采用译文」只替换草稿，仍需手动发送。 |

展开字幕列表时，已有译文会显示在原文下方。按[百度翻译服务协议](https://api.fanyi.baidu.com/doc/6)的缓存限制，百度模式只显示当前句译文，回看仅显示原文。收起时可在设置中开启双语显示，单行模式优先显示译文。收到的弹幕有独立的双语开关。

![主播日语字幕和收到的弹幕同时显示中文译文](design/native-translation.png)

<details>
<summary>查看翻译设置示例</summary>

![配置日语到简体中文的主播字幕翻译](design/native-translation-settings.png)

</details>

三个区域都可使用本机 Ollama、OpenAI 兼容服务、百度通用翻译或 Google Cloud Translation Basic v2。Google Cloud 模式由 [Google Translate](https://cloud.google.com/translate) 提供机器翻译，当前暂不支持指定粤语。来源标识见 [Google 官方说明](https://docs.cloud.google.com/translate/attribution)。

选择 Ollama 或 OpenAI 兼容服务后，展开「翻译模型」即可加载列表，也可以手动填写。四种服务都能在保存前点「测试翻译」，用示例句检查当前设置。测试不会读取直播内容或草稿，也不会发弹幕。

**使用远程翻译时，所选服务会收到对应的文字，可能产生费用。** 同一服务的凭据在三个区域间共用，直播音频留在本机。详见[翻译配置和计费说明](docs/usage.md#字幕和弹幕翻译-可选)。

<details>
<summary>窗口设置和开源许可预览</summary>

![窗口设置](design/native-settings.png)

![开源许可与第三方声明](design/native-licenses.png)

</details>

## 更新

默认在启动后及每 6 小时检查一次，可在设置底部关闭。点「更新至」下载完整安装包，确认后安装并重启。单文件版在没有安装记录时打开安装向导。更新源优先使用阿里云 OSS，失败时回退到 GitHub Releases。客户端验证清单的 ECDSA 签名和安装包的 SHA-256。详见[更新与卸载](docs/usage.md#更新与卸载)。

## 本地构建

在 Windows x64 上安装 Git 和 .NET 10 SDK，使用包含完整历史和标签的仓库，在根目录执行以下命令。

```powershell
dotnet restore DanmakuLite.slnx
dotnet test DanmakuLite.slnx -c Release --no-restore
dotnet publish src/DanmakuLite/DanmakuLite.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false --no-restore -o artifacts/win-x64
```

单文件程序位于 `artifacts/win-x64/DanmakuLite.exe`。项目使用 WPF，平台接入和本地转写分别位于 [DanmakuLite.Bilibili](src/DanmakuLite.Bilibili) 和 [DanmakuLite.Speech](src/DanmakuLite.Speech)。

首个公开版本是 `v0.2.0`。MinVer 8.0.0 从 Git 标签 `vX.Y.Z` 推导稳定版版本号。NSIS 打包、更新清单签名和正式发布流程见[发布指南](docs/release.md)。

## 许可与致谢

项目自有代码采用 [MIT 许可证](LICENSE)。协议实现参考了 [@laplace.live/ws](https://github.com/laplace-live/ws)。依赖和按需下载的模型分别遵循各自的许可条款，详见[第三方声明](THIRD-PARTY-NOTICES.txt)和[语音组件与模型许可](src/DanmakuLite.Speech/THIRD-PARTY-NOTICES.txt)，也可在「设置 → 开源许可」离线查阅。

平台标识、表情和大航海图标等第三方素材的权利归各自权利人所有。
