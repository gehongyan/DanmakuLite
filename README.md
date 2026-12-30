# 浮幕 · DanmakuLite

一个可以置顶的 Windows 桌面弹幕姬。把直播间的弹幕、礼物和醒目留言（SC）放在手边，缩成迷你模式也能发弹幕、选表情和回看字幕。

**[下载浮幕 v0.4.0 · Windows x64](#开始使用)** · [GitHub 最新版][releases]

[使用指南](docs/usage.md) · [构建与发布](docs/release.md) · [MIT 许可](LICENSE)

<p>
  <img src="design/native-chat.png" alt="深色弹幕窗中的模拟弹幕、粉丝牌、礼物和醒目留言" width="336">
  <img src="design/native-light.png" alt="浅色弹幕窗中的同一组模拟消息" width="336">
</p>

截图和离线原型中的主播、观众、消息、字幕和直播状态均为模拟数据。示例房间用 `DEMO-01` 至 `DEMO-06` 标记，实际连接时请使用 B 站数字房间号或直播链接。

## 开始使用

选择一个 Windows x64 安装包。两款客户端共用账号和设置，可在「设置 → 更新与关于 → 更新设置」切换。

| v0.4.0 国内镜像 | 依赖框架版 | 自包含版 |
| --- | --- | --- |
| WPF | [下载 WPF 依赖框架版][wpf-fdd] | [下载 WPF 自包含版][wpf-scd] |
| Avalonia | [下载 Avalonia 依赖框架版][avalonia-fdd] | [下载 Avalonia 自包含版][avalonia-scd] |

1. 从上表或 [GitHub Releases][releases] 下载安装包。**已有浮幕可直接检查更新，无需先卸载。**
2. WPF 依赖框架版需要 [.NET 10 桌面运行时 x64](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0)，Avalonia 依赖框架版需要 .NET 10 运行时 x64 或桌面运行时。免装运行时可选自包含版。[查看安装说明](docs/usage.md#安装)
3. 输入房间号、直播链接或主播名。扫码登录后可以浏览关注、发弹幕和使用当前房间已解锁的表情。

浮幕是独立开发的非官方客户端，与哔哩哔哩无隶属关系。直播间权限、平台接口和网络环境都可能影响可用性。

## 小窗与迷你模式

迷你模式最小为 240 × 54，开启字幕后默认高 80。点字幕条右侧箭头展开历史，拖动窗口上边缘或下边缘即可调节字幕高度。登录后，在底部点笑脸就能选表情。

<img src="design/native-review.png" alt="迷你模式下的字幕回看、弹幕计数和表情按钮" width="336">

- **看直播时**，点主播头像打开直播间，点主播名切房，右击主播名可复制链接或房间号。拖动弹幕区移动小窗。
- **辨认主播时**，主播本人发的弹幕和能确认由本人发起的活动会带「主播」标记。「消费等级」默认开启，在粉丝牌前显示 B 站提供的等级图标。可在「设置 → 消息显示」分别开关房管标记、头衔标志和特殊底纹。
- **右击消息时**，有操作菜单的消息行会在悬停时显示淡底色。打开菜单后，鼠标移到菜单上仍能看清选中了哪条消息。
- **调整外观时**，可分别设置背景和前景的不透明度。高对比文字和描边也跟随前景不透明度。配色可以跟随系统或窗口背后的画面，也可以固定为深色或浅色。
- **回看消息时**，向上滚动鼠标滚轮可暂停当前栏的自动跟随，滚回底部后直接显示最新消息。在「设置 → 外观 → 动画效果」选择「关闭」「自动」或「强制开启」。默认的「自动」在远程桌面下会停用动画。
- **收到礼物时**，金瓜子礼物会显示标价合计。盲盒开出的礼物还会注明盲盒名称和每盒标价。
- **查看互动时**，从「大航海」「进场」「互动」分别查看上舰、进场和关注、点赞等消息。「设置 → 直播事件」可分别开关 36 类事件。普通观众和大航海成员的文字弹幕、表情包弹幕可分开订阅，普通、大航海和特殊进场也可独立选择。[查看进场的区别](docs/usage.md#进场与欢迎)
- **查看统计时**，在「设置 → 直播间统计」选择指标。主播模式默认开启 7 项统计，观众模式默认关闭。进房或中途开启时，浮幕会尝试补取点赞数、看过、粉丝数和粉丝团人数的初始值。
- **账号进房**　「以账号进入并保持在线」在**观众模式默认开启，主播模式默认关闭**。登录并连上正在直播的房间后，开启此项会向 B 站提交进房请求并上报观看心跳。设置中可分模式关闭，也可查看请求结果和观看心跳。其他观众能否看到提示由 B 站决定。[查看在线状态和停止方式](docs/usage.md#账号进房与观看心跳-可选)
- **只想发弹幕时**，点键盘图标或右击标题栏选择「迷你模式」，按 Enter 发送。收起浮窗和字幕列表后，按 Esc 还原窗口。登录后未开播时也可以提交弹幕。普通窗口和迷你模式都能点选表情直接发送，输入框里的文字草稿会保留。
- **没听清上一句时**，在字幕条上滚动逐句回看，或点右侧箭头展开最近 200 句字幕。上滚时转写照常进行，点「回到实时」继续跟随。

## 观众和主播模式

按 **Ctrl + ,** 打开设置，窗口会临时放大，返回后恢复原来的大小和位置。宽窗口分为两栏，左边调整账号、外观、老板键、字幕和翻译，右边切换模式、配置快捷按钮和消息提醒。

**观众**默认单栏，开启 20 项直播事件，所有消息静默。**主播**默认分栏，开启「消息置顶」和全部 36 项直播事件。礼物、SC、大航海开通与续费、大航海进场需要手动已读，跨房同步弹幕等 7 项静默，其余消息（包括大航海文字和表情包弹幕）显示即已读。[查看已读方式](docs/usage.md#已读模式)

两种模式默认显示发送框。收起发送框后，登录状态下按 Enter 可重新展开。

两种模式分别保存右栏所有选项。点「重置当前模式」可还原当前模式的布局、快捷按钮、账号在线、消息订阅、已读方式、统计和消息显示。窗口大小、置顶、配色和老板键等保持不变。[查看模式设置](docs/usage.md#观众和主播模式)

在「设置 → 快捷按钮」中拖动排序，逐个选择「显示」「悬停」或「收纳」。小窗放不下全部按钮时，把鼠标移到右上角快捷栏或「‹」上，就能向左展开其余按钮。右击标题栏空白处也能使用已收纳的操作。[查看快捷入口](docs/usage.md#快捷按钮)

## 消息置顶、未读提醒和分栏

右击弹幕或 SC 可以复制原文。对于带有用户的消息，还可复制昵称、复制主页链接或打开个人主页。礼物、进场和关注等通知只提供用户操作。[查看消息显示选项](docs/usage.md#消息显示)

悬停消息并点击图钉，可在对应面板顶部保留一份，原消息留在原位。已读和图钉按钮仅在悬停时浮现，不挤占正文宽度。SC 撤回会单独提示，保留原文和置顶。当前房间最多同时置顶 **50 条**，收起时显示最后置顶的一条，点「展开」可回看。开启「仅看未读」后，已读的置顶消息仍会保留。[查看消息置顶规则](docs/usage.md#消息置顶)

待处理消息有高亮底色和左侧标记。悬停后可标为已读，也可撤销已读。「全部」和对应分类共用已读状态。标题栏快捷菜单中的「当前已读」只处理当前标签，面板和浮窗的「一键已读」只处理本面板。没有手动已读项目和待处理消息时，按钮会自动收起。关闭某一分类的所有事件后，对应标签、拖动入口和空面板也会收起。要一次读完所有分类和浮窗，可用标题栏的「全部已读」。

「设置 → 直播事件」中，每项都能单独选择静默、显示即已读或手动已读。点漏斗「仅看未读」可只看待手动处理的消息。开启重要消息保留后，设为手动已读的礼物、SC 和大航海即使离开最近 500 条也可继续处理，最多保留 1,000 条此类未读消息。[查看已读模式](docs/usage.md#已读模式)

单栏和分栏共用八个基础分类。单栏时点「＋」添加标签，右键点标签可调整订阅或关闭分类。在「设置 → 消息布局」选择「分栏」并拉宽窗口。分栏时顶部标签栏收起，各面板分别显示待处理数。点标题栏「＋ 添加面板」可拆出消息分类、添加字幕、高能榜或大航海成员，也可以新建分组，只看指定的事件。右键分类名可管理订阅或拆为独立窗口，也可拖到面板边缘拆分、中央合并或窗外浮动。右键字幕条或高能榜，可直接移入标签、面板或独立窗口。老板键会一起隐藏主窗和浮窗。[查看布局操作](docs/usage.md#宽窗布局与浮窗)

拖动主窗或浮窗边缘时，布局会根据排版耗时调整预览频率。拖动分割线上的三点手柄可以调整面板大小，双击即可均分两侧空间。拖动时按 Esc 可取消。用 Tab 选中分割线后，可用方向键微调，按 Home 均分。

「高能榜」打开时加载房间观众的公开昵称和贡献值。「大航海成员」可切换周榜、月榜和陪伴榜，向下浏览时再加载后续成员。平台公布的名单可能少于统计人数。[查看榜单说明](docs/usage.md#房间观众与大航海成员)

![观众模式下的礼物与进场自定义标签](design/native-tabs.png)

![主播模式下的自定义分组、高能榜和实时字幕](design/native-workspace.png)

## 字幕与翻译 [可选]

首次使用时点 **CC**，也可直接在「设置 → 字幕」中安装语音模型。FFmpeg 负责提取直播音频，语音模型在本机识别。默认使用轻量中文模型，也可选择多语言模型，自动识别或指定普通话、粤语、英语、日语和韩语。

开启字幕时若找不到 FFmpeg，浮幕会先询问。确认后可通过 WinGet、Chocolatey 或 [Gyan 便携版](https://www.gyan.dev/ffmpeg/builds/) 安装。也可以在设置中直接选本机的 `ffmpeg.exe`。

翻译默认关闭。在设置里可以为三个区域分别开关翻译、选择服务和语言方向。比如，把主播的日语和收到的日语弹幕译成中文，再把自己的中文草稿译成日语。

| 区域 | 什么时候翻译 | 译文显示在哪里 |
| --- | --- | --- |
| 主播字幕 | 每句语音转写定稿后 | **译文仅在你的字幕栏显示，不会作为弹幕发到直播间。** |
| 接收弹幕 | 浏览时新收到的文字弹幕 | 译文在弹幕列表中显示，消息密集时会跳过部分弹幕。 |
| 待发弹幕 | 输入草稿后点「文A」翻译图标 | 双语预览中点「采用译文」只替换草稿，仍需手动发送。 |

展开字幕列表时，已有译文会显示在原文下方。按[百度翻译服务协议](https://api.fanyi.baidu.com/doc/6)的缓存限制，百度模式只显示当前句译文，回看仅显示原文。收起时可在设置中开启双语显示，单行模式优先显示译文。「接收弹幕」有独立的双语开关。

![主播日语字幕和弹幕同时显示中文译文](design/native-translation.png)

<details>
<summary>查看翻译设置示例</summary>

![配置日语到简体中文的主播字幕翻译](design/native-translation-settings.png)

</details>

三个区域都可使用本机 Ollama、OpenAI 兼容服务、百度通用翻译或 Google Cloud Translation Basic v2。Google Cloud 模式由 [Google Translate](https://cloud.google.com/translate) 提供机器翻译，当前暂不支持指定粤语。来源标识见 [Google 官方说明](https://docs.cloud.google.com/translate/attribution)。

选择 Ollama 或 OpenAI 兼容服务后，展开「翻译模型」即可加载列表，也可以手动填写。四种服务都能在保存前点「测试翻译」，用示例句检查当前设置。测试不会读取直播内容或草稿，也不会发弹幕。

**使用远程翻译时，所选服务会收到对应的文字，可能产生费用。** 同一服务的凭据在三个区域间共用，直播音频留在本机。详见[翻译配置和计费说明](docs/usage.md#字幕和弹幕翻译-可选)。

<details>
<summary>窗口设置和开源许可预览</summary>

在「外观 → 自定义配色」中为深色、浅色各选一套风格，还可调整背景、前景、次要文字、强调色与礼物、SC 与等级的颜色。跟随系统和跟随背景都使用这两套配色。[查看配色预览](docs/usage.md#外观与透明度)

![窗口设置](design/native-settings.png)

![开源许可与第三方声明](design/native-licenses.png)

</details>

## 更新

在「设置 → 更新与关于 → 更新设置」可切换 WPF 和 Avalonia，也可在依赖框架和自包含之间切换。四种组合共用一个安装位置、账号和设置。切换会下载完整包，同一版本也可以切换。

默认在启动后及每 6 小时从 GitHub 检查更新。「更新设置」里也可选择国内镜像，浮幕会记住选择。检查和下载只访问所选更新源，失败后由你决定是否切换并重试。

确认安装后，浮幕优先使用适用的增量包，补丁不可用时自动改用完整安装包。已安装的浮幕会在新版本通过启动检查后才移除旧程序，首次试启动失败会自动恢复。详见[更新与卸载](docs/usage.md#更新与卸载)。

头像、礼物、表情、粉丝牌、消费等级、头衔和气泡图片可在重启后复用。在「设置 → 更新与关于」点「清除缓存」可释放图片占用的磁盘空间，保留登录、设置和字幕模型。[查看图片缓存说明](docs/usage.md#图片缓存)

升级时保留个人数据。卸载页默认勾选「同时清除浮幕数据」，如需保留数据以便重装，请取消勾选。

## Avalonia 本地预览

[Avalonia 客户端](src/DanmakuLite.Avalonia) 也可以从源码独立预览。
它使用[自定义控件主题](src/DanmakuLite.Avalonia/Themes)，按钮、开关和面板沿用 WPF 的交互样式。
文字和表情由 Avalonia 原生排版绘制，开启「高对比文字」后会在字形后方加上描边。

安装 .NET 10 SDK 后，可在仓库根目录从源码启动或生成本地预览包。

```powershell
dotnet run --project src/DanmakuLite.Avalonia -c Release -- --demo
./scripts/preview-avalonia.ps1
```

- 解压 `artifacts` 内生成的预览包，图形库 DLL 与主程序放在同一个目录。
- 双击 `离线演示.cmd` 预览模拟房间、收发、分栏和字幕。演示不连接平台、不读写账号和设置，可以与 WPF 同时打开。
- 退出 WPF 后运行 `DanmakuLite.Avalonia.exe` 即可正常使用。两端共用本机账号、偏好和单实例入口，
  启动第二个普通实例会唤回原窗口。解压运行的版本不使用增量更新。

## 本地构建

日常开发可运行 `./scripts/check.ps1` 完成构建、格式检查和测试。模块入口、数据保存与全量格式化见[开发指南](docs/development.md)。

在 Windows x64 上安装 Git 和 .NET 10 SDK，使用包含完整历史和标签的仓库，在根目录执行以下命令。

```powershell
dotnet restore DanmakuLite.slnx
dotnet test DanmakuLite.slnx -c Release --no-restore
dotnet publish src/DanmakuLite/DanmakuLite.csproj -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false --no-restore -o artifacts/win-x64
```

WPF 单文件程序位于 `artifacts/win-x64/DanmakuLite.exe`。
两端共享 [DanmakuLite.Core](src/DanmakuLite.Core) 的业务逻辑、
[DanmakuLite.Bilibili](src/DanmakuLite.Bilibili) 的平台接入和
[DanmakuLite.Speech](src/DanmakuLite.Speech) 的本地转写。

首个公开版本是 `v0.2.0`。MinVer 8.0.0 从 Git 标签 `vX.Y.Z` 推导稳定版版本号。NSIS 打包、更新清单签名和正式发布流程见[发布指南](docs/release.md)。

## 许可与致谢

项目自有代码采用 [MIT 许可证](LICENSE)。协议实现参考了 [@laplace.live/ws](https://github.com/laplace-live/ws)。依赖和按需下载的模型分别遵循各自的许可条款，详见[第三方声明](THIRD-PARTY-NOTICES.txt)、[Avalonia 依赖](src/DanmakuLite.Avalonia/THIRD-PARTY-NOTICES.txt)和[语音组件与模型许可](src/DanmakuLite.Speech/THIRD-PARTY-NOTICES.txt)，也可在「设置 → 开源许可」离线查阅。

平台标识、表情和大航海图标等第三方素材的权利归各自权利人所有。

[wpf-fdd]: https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/DanmakuLite-0.4.0-win-x64-Setup.exe
[wpf-scd]: https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/DanmakuLite-0.4.0-wpf-scd-win-x64-Setup.exe
[avalonia-fdd]: https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/DanmakuLite-0.4.0-avalonia-fdd-win-x64-Setup.exe
[avalonia-scd]: https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/DanmakuLite-0.4.0-avalonia-scd-win-x64-Setup.exe
[releases]: https://github.com/gehongyan/DanmakuLite/releases/latest
