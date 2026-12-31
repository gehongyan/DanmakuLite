# 开发与验证

## 本地检查

在 Windows x64 上使用 .NET 10 SDK、PowerShell 7.4 或更高版本和 Python 3。
从仓库根目录运行 `./scripts/check.ps1`，可通过 `-Configuration Debug` 检查调试配置。
已还原依赖时可以加 `-NoRestore`。脚本依次进行零警告构建、格式检查、.NET 测试和发布脚本的单元测试。
安装器和启动器集成测试还需要 Visual C++ x64 构建工具、Windows SDK 和 NSIS 3。
它们使用临时目录、独立注册表项和测试客户端，覆盖真实安装、启动、回滚和卸载。测试不接触正式安装和发布密钥，所有镜像请求都在本地模拟。

编辑器遵循 [仓库配置](../.editorconfig)。每个类型单独建文件，按职责放入对应目录。
命名空间与目录保持一致。可命名的局部变量使用显式类型，声明已给出类型时可使用 `new()`。
使用大括号组织分支，C# 和 XAML 以 120 字符为行宽上限。生产项目启用了可空引用和 XML 文档检查。

[根目录配置](../Directory.Build.props)为解决方案内的项目启用可空检查、全部 .NET 安全分析规则和构建时样式检查。
MSBuild 从项目向上寻找最近的 `Directory.Build.props`。
[生产配置](../src/Directory.Build.props)与[测试配置](../tests/Directory.Build.props)都先导入根配置，
再分别补充版本与文档选项、测试依赖。项目文件保留具体的目标框架和平台选项。

在工作区没有其他未完成的编辑时，可以一次格式化整个解决方案，再检查差异。

```powershell
$env:Configuration = 'Release'
dotnet build DanmakuLite.slnx -c Release --no-restore -m:1
dotnet format DanmakuLite.slnx --no-restore
git diff --check
```

如果需要批量调整显式类型、大括号和目标类型构造，另外运行以下命令，再检查受影响的可空类型。
WPF 的生成字段和资源返回值需要结合实际控件生命周期判断。

```powershell
dotnet format style DanmakuLite.slnx --no-restore --severity info --diagnostics IDE0008 IDE0011 IDE0090
```

`dotnet format` 无法完成全部长行拆分，也不负责 XAML 排版。
长调用优先按参数分行，复杂条件将逻辑运算符放在续行开头。
在 WPF 中，相邻的 `Run` 标签之间换行可能增加可见空格。修改行内文本后检查实际渲染。

## 两个桌面入口

[WPF](../src/DanmakuLite) 和 [Avalonia](../src/DanmakuLite.Avalonia) 分别管理自己的控件、绘制和系统托盘。
[共享层](../src/DanmakuLite.Core) 不引用这两个 UI 框架。它面向 Windows，复用 DPAPI、全局快捷键和桌面取色。
账号恢复、选房、连接、发送、消息状态和偏好只在共享层维护。新增业务优先通过 `IRoomHost` 等接口接入两个窗口。

- WPF 保留虚拟列表与消息模板，文字使用 [ChatBody](../src/DanmakuLite/Controls/Chat/ChatBody.cs) 绘制。
- Avalonia 的 [FeedPanel](../src/DanmakuLite.Avalonia/Controls/Virtualization/FeedPanel.cs) 按可见范围复用消息行。
  [MessageRow](../src/DanmakuLite.Avalonia/Views/Feed/MessageRow.cs) 自绘正文和徽章，已读和置顶按钮保留原生控件。
  每栏最多另存 24 个已清空数据的隐藏容器，以便复用已应用的控件模板。正在操作的行不参加复用。
  最近离开屏幕的排版最多保留 64 份，包含图片、译文和长文本的行不进入该缓存。
- WPF 和 Avalonia 共用 [ScrollTransition](../src/DanmakuLite.Core/Presentation/Virtualization/ScrollTransition.cs)。
  滚轮与新消息先定位实际视口，再按排版前后的位置差平移画面。Avalonia 的
  [FeedScroll](../src/DanmakuLite.Avalonia/Controls/Virtualization/FeedScroll.cs) 只在过渡期间请求渲染帧。
  过渡用的旧行离开画面后回收，单批超过一屏时直接拼接上一屏与最新一屏。
- 普通窗口与迷你模式分别保存字幕历史高度。
  [MiniCaptionLayout](../src/DanmakuLite.Core/Models/Layout/MiniCaptionLayout.cs) 从窗口高度中扣除输入区、标题和翻译标识。
  两端只在用户拖动时保存新高度，临时缩放和收起字幕不改写普通窗口尺寸。
- `./scripts/preview-avalonia.ps1 -OutputRoot artifacts/preview` 生成预览目录和压缩包。相同提交再次打包需换输出目录。
  预览脚本不使用签名密钥，生成的解压版不参加增量更新。性能回放见[渲染实验](../experiments/Rendering)。

### Avalonia 控件与文字

[应用入口](../src/DanmakuLite.Avalonia/App.axaml) 合并项目内的控件主题，客户端不依赖 `Avalonia.Themes.Fluent`。
基础控件的模板和交互状态按用途放在 [Themes](../src/DanmakuLite.Avalonia/Themes)。
新增控件时同时检查静态、悬停、按下、焦点和禁用状态，以及深浅配色切换。
业务颜色通过动态资源引用 [Palette](../src/DanmakuLite.Avalonia/Themes/Palette.cs) 发布的画刷。

允许样式覆盖的固定默认值在静态构造函数中用 `OverrideDefaultValue<T>()` 声明。
运行时尺寸和需要通知原生窗口的属性按实例设置。例如无边框窗口显式设置 `WindowDecorations.None`，
退出迷你模式和设置页时用 `ClearValue` 恢复普通窗口的最小尺寸。

两端对齐组件尺寸、间距和交互状态。字形、字距和表情回退保留 Avalonia 的原生效果。
[高对比描边](../src/DanmakuLite.Avalonia/Themes/TextOutline.cs) 复用排版后的字形，按当前屏幕缩放绘制一物理像素的边缘。
关闭后直接绘制原文。相关测试会在同一次运行中将普通文字与原生 `TextBlock` 的输出逐像素比较。

## 模块入口

| 改动范围 | 主要入口 | 关注点 |
| --- | --- | --- |
| 登录与选房 | [账号会话](../src/DanmakuLite.Core/Services/Accounts/AccountSession.cs)、[房间协调](../src/DanmakuLite.Core/Shell/RoomCoordinator.cs) | 旧请求不能改变新账号或新房间 |
| 收包与解析 | [连接协议](../src/DanmakuLite.Bilibili/Protocol)、[事件解析](../src/DanmakuLite.Bilibili/Messages/LiveMessageReader.cs) | 校验数据长度和事件字段，隔离损坏负载 |
| 已读与置顶 | [消息时间线](../src/DanmakuLite.Bilibili/Messages/MessageTimeline.cs)、[视图投影](../src/DanmakuLite.Core/ViewModels/Messages/FeedProjection.cs) | 一条消息在多个位置共享状态 |
| 订阅与布局 | [事件规则](../src/DanmakuLite.Core/Models/Settings/LiveEventOptions.cs)、[WPF 工作台](../src/DanmakuLite/Views/Workspace/MessageWorkspace.cs)、[Avalonia 工作台](../src/DanmakuLite.Avalonia/Views/Workspace/ChatWorkspace.cs) | 分开保存模式偏好和窗口当前能容纳的布局 |
| 标题栏和菜单 | [WPF 快捷操作](../src/DanmakuLite/Shell/ShortcutCoordinator.cs)、[Avalonia 窗口命令](../src/DanmakuLite.Avalonia/Shell/WindowCommands.cs) | 菜单与快捷按钮共用可用状态 |
| 字幕和翻译 | [本地识别](../src/DanmakuLite.Speech/Recognition)、[字幕服务](../src/DanmakuLite.Core/Services/Captions)、[翻译](../src/DanmakuLite.Core/Translation) | 切换房间和服务时取消旧任务，凭据只交给对应服务 |
| 下载和更新 | [下载传输](../src/DanmakuLite.Core/Services/Downloads/PackageTransfer.cs)、[更新流程](../src/DanmakuLite.Core/Updates/UpdateWorkflow.cs) | 区分后台检查与手动安装，验证下载结果 |

## 消息如何到达窗口

1. [房间会话](../src/DanmakuLite.Core/Services/Rooms/RoomSession.cs) 管理连接、重试和统计快照。
   后台接收的消息写入时间线。连接状态、标题和分区变更单独送回 UI 线程。
2. 消息区可见时，[WPF](../src/DanmakuLite/Views/ChatView.xaml.cs) 每 120 毫秒、
   [Avalonia](../src/DanmakuLite.Avalonia/Views/Feed/ChatPage.cs) 每 80 毫秒检查一轮更新。
   这是界面刷新间隔。实际显示延迟还受平台推送、网络和 UI 调度影响。
3. 单栏、分栏和浮窗通过事件筛选读取同一时间线。新事件应同时检查解析、订阅默认值、阅读策略和分类归属。
   新增显示模板时检查虚拟化复用、窄窗、重置和主题切换。避免为每条消息创建独立计时器或动效。

### 历史保留

[HistoryLimits](../src/DanmakuLite.Core/Models/Settings/HistoryLimits.cs) 将内置事件、用户分组和布局映射成分类位。
[RecentHistory](../src/DanmakuLite.Bilibili/Messages/Timeline/RecentHistory.cs) 按到达顺序持有去重后的消息链表。
「全部」占用链表末尾连续的 N 条。单类可保留最近 K 条，组合独立保留最近 N 条。
[HistoryWindow](../src/DanmakuLite.Bilibili/Messages/Timeline/HistoryWindow.cs) 只索引匹配节点，队首移出时复用索引节点。
只有当全部范围都不再需要一条消息时，才从链表和编号索引中移除它。

- 按事件路由缓存命中的索引。收包只推进命中的队列，配置变化时从仍在内存中的记录重建。
- 保存的组合包括独立浮窗和跨分类自定义标签。空间不足时额外匹配临时合并的面板，恢复布局后释放其独占记录。
- 在同一把锁内复制去重快照和 [HistoryRanges](../src/DanmakuLite.Bilibili/Messages/HistoryRanges.cs)。
  在界面线程先按路由筛选，再判断序号是否属于指定列表。角标和批量已读遵循相同范围，标题栏「全部已读」遍历所有列表的并集。
- 普通历史的条数最多为 N ×（1 + 组合数）+ K × 单类数，重叠的记录只占一份。置顶和重要未读按序号合并，另计上限。

## 性能指标

两个客户端共用 [PerformanceMeter](../src/DanmakuLite.Core/Services/Diagnostics/PerformanceMeter.cs)，
通过 `System.Diagnostics.Metrics` 暴露名为 `DanmakuLite` 的 Meter。
在允许附加 .NET 诊断工具的本机，等主窗口打开后再用 `dotnet-counters ps` 查找客户端进程号。将下方的 `<PID>` 换为该进程号。

```powershell
dotnet-counters monitor --process-id <PID> --counters DanmakuLite,System.Runtime
dotnet-counters collect --process-id <PID> --counters DanmakuLite --format csv --duration 00:01:00 -o counters
```

| 指标名，省略 `danmakulite.` | 含义 |
| --- | --- |
| `events.received`、`messages.displayed`、`history.evicted` | 进程内累计接收、首次进入可见列表、离开普通回看范围的数量。外部工具可按区间显示速率。 |
| `messages.pending`、`history.count`、`history.capacity` | 当前房间待同步估算值、「全部」历史使用量和上限。 |
| `history.extra` | 单类和组合在「全部」之外保留的去重记录数。CSV 对应 `history_extra`。 |
| `layout.duration`、`render.duration` | 毫秒直方图。分别测量消息面板的测量方法和消息自绘方法。WPF 统计 ChatBody，Avalonia 统计 MessageRow，不含 GPU 合成。 |
| `ui.delay`、`ui.frames` | 主线程调度延迟直方图和活跃帧回调计数。仅在打开诊断窗口或记录期间启用探针，消息区静止时停止请求帧。 |
| `images.memory`、`images.disk.size` | 缩略图估算字节数和最近统计的磁盘图片字节数。磁盘大小为 -1 表示尚未统计。 |
| `images.disk.hits`、`images.disk.reads` | 累计图片磁盘命中次数及查询次数。 |

仅连接外部监听器也能获取消息计数和排版、绘制耗时，不会自动写入应用的记录文件。
[诊断窗口](usage.md#性能与诊断)使用独立的 1 秒和 5 秒区间，速率按单调时钟的真实间隔折算。
两套区间分别计算均值和最大值，P99 最多取每个区间最近 4,096 次测量。UI 线程最多积压一个调度探针。
应用 CSV 的 `utc` 是区间结束时间，`seconds` 是区间时长，计数按区间给出，`pending`、`history` 和内存等取区间结束时的快照。
文件写入在后台执行，写入队列持续满载会停止记录并提示。增加字段时只允许数值和时间，禁止写入任何消息原文或用户标识。

## 发送框与账号状态

[发送框会话](../src/DanmakuLite.Core/Services/Rooms/Composer/ComposerSession.cs) 由房间协调器创建。
每次选房、换号或断开时，解除窗口绑定并取消旧会话。两个客户端共用相同的权限判断、搜索分页、保存和点赞逻辑。
[房间用户信息](../src/DanmakuLite.Bilibili/Api/RoomUserInfo.cs) 一次解析长度、样式、房间展示灯牌和账号佩戴状态。
单独查询与进房共用解析路径。新请求返回时，按字段保留请求期间已确认的手动修改。

[操作接口](../src/DanmakuLite.Bilibili/Api/Composer/ComposerApi.cs) 分别按需读取灯牌列表和可选样式。
灯牌面板使用 `fansMedal/panel`，每批请求 50 枚，合并置前项并根据总页数、总数和下一页游标判断结束。
两端都用虚拟化列表，搜索先匹配已加载的记录，不够一屏时按顺序续取。
佩戴操作区分本房展示与账号佩戴，写入后用静默房间资料核对两者，不触发额外的进场上报。
点赞优先复用公开统计页返回的房间配置，只有手动点击才建立待提交批次。写操作失败后不自动重试。
验证涉及账号的写入时，接口层使用模拟 HTTP 处理器，两个界面项目共用 [离线账号](../tests/Shared/ComposerStub.cs)。

## 礼物图片

[礼物消息](../src/DanmakuLite.Bilibili/Messages/Gifts/GiftImages.cs) 保留静态图和动图两个地址。
WPF 用 Imazen.WebP 和系统 GIF 解码器，Avalonia 复用 SkiaSharp。下载与解码复用已有 CDN 校验、磁盘缓存和并发限制。
[播放缓存](../src/DanmakuLite.Core/Services/Images/Gifts/GiftAnimationCache.cs) 按 URL 共享缩略帧，在 UI 线程按时间戳取帧。
可见列表和置顶区共用一个计时器，最后一个播放订阅离开后停表。自动化测试使用自制的两帧色块，无需连接直播间。

## 数据和测试边界

桌面程序集的直接系统调用限定在 System32。语音识别运行库由语音模块单独校验并按绝对路径加载。
[WBI](../src/DanmakuLite.Bilibili/Authentication/Wbi.cs) 和
[百度通用翻译](../src/DanmakuLite.Core/Translation/BaiduSignature.cs) 的协议字段仍使用 MD5。
分段输入和清零临时字节只用于减少敏感数据副本，不会增强算法本身。
这些实现仅供对应接口使用。修改时核对固定请求样例，避免把该算法用于新的数据保护或更新校验。
参见 [Microsoft CA5351](https://learn.microsoft.com/zh-cn/dotnet/fundamentals/code-analysis/quality-rules/ca5351)。

[本地存储](../src/DanmakuLite.Core/Services/Persistence/LocalStore.cs) 使用 `%LOCALAPPDATA%\DanmakuLite`。
`settings.json` 保存设置和房间偏好。`session.dat` 和 `translation.dat` 分别保存登录和翻译配置，
使用当前 Windows 用户的 DPAPI 保护。单个文件上限为 4 MiB。设置文件因占用、权限或大小无法读取时，
本次运行关闭自动观看上报并暂停写回。恢复可读后重启应用。格式损坏的 JSON 可以重新设置并保存。

[共享图片服务](../src/DanmakuLite.Core/Services/Images) 仅从允许的 HTTPS CDN 下载，单张上限 2 MiB。
同一地址的缩略图和预览复用原始字节。各客户端按地址和尺寸复用解码结果，分别以 16 MiB 的像素预算和
512 项为目标进行 LRU 淘汰。网络下载和解码各限 3 个并行任务。请求都已取消时才中止下载，
网络或解码失败后 30 秒内不重复尝试。磁盘缓存只在成功解码后写入，临时文件完成后再替换目标。
清理时会取消进行中的请求，并阻止迟到的响应重新写入缓存。可见控件仍能显示已经持有的图片。

增加本地数据文件或调整模型和工具目录时，应同步核对[卸载清理范围](../installer/UninstallData.nsh)
及[卸载测试](../tests/release/test_uninstall_data.py)。完整验证需要 Windows 上的 NSIS。
测试只编译使用临时目录的清理样例，不执行实际卸载。

测试使用合成事件、模拟传输和临时目录。WPF 测试通过 `WpfTestHost` 在 STA 线程调度控件操作。
涉及主窗口生命周期时可注入临时 `LocalStore` 与 `IRoomStream`，无需加载用户的真实账号。
[Avalonia 测试](../tests/DanmakuLite.Avalonia.Tests) 在 Headless 环境使用 Skia 排版和渲染，
设置环境变量 `DANMAKU_TEST_IMAGES` 指定目录可保存截图。离屏测试不能覆盖系统输入法、托盘、全局热键冲突和真实平台的进房可见性，这些需要在对应环境另行验证。

打包、签名和发布步骤见[发布指南](release.md)。
