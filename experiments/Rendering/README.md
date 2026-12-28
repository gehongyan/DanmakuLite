# 浮幕消息列表渲染实验

比较 WPF 现有模板、WPF 行自绘、Avalonia 控件和 Avalonia 行自绘。独立解决方案仅用于离线回放。
两个桌面客户端都不引用实验程序集。WPF 实验通过友元程序集复用应用控件和模板。
Avalonia 列表实验复用客户端的虚拟化面板，完整窗口回放直接引用客户端项目。

## 运行

在 Windows x64 上使用仓库指定的 .NET SDK 和安装了 psutil 的 Python 3.10+。
从本目录执行。建议在同一台机器、固定 DPI、同一电源模式下连续运行，避免同时编译或录屏。

```powershell
dotnet build RenderLab.slnx -c Release -m:1 -warnaserror
$out = '../../artifacts/rendering'
python -B tools/run.py --mode capture --output $out
python -B tools/run.py --mode text --output $out
python -B tools/run.py --mode quick --output $out
python -B tools/run.py --mode full --rounds 4 --output $out
python -B tools/summarize.py "$out/full.jsonl"
python -B tools/run.py --mode steady --rounds 4 --output $out
python -B tools/summarize.py "$out/steady.jsonl"
python -B tools/run.py --mode verify --output $out
python -B tools/run.py --mode compare --rounds 4 --output $out
python -B tools/summarize.py "$out/compare.jsonl"
```

- `capture` 输出四张原始 PNG，`text` 额外比较灰度、ClearType、像素对齐和 Skia 的抗锯齿选项。均在独立进程截图。
- `quick` 用来校验视口、跟随滚动和窗口尺寸。遇到 `check` 时先查对应记录，确认内容确实移动和重排。
- `full` 包含连续调整窗口大小，`steady` 专测固定尺寸。每轮轮换四个独立进程的启动顺序。
  每四轮各方案在每个位置各运行一次。单进程超时为 90 秒。
- `verify` 对比 Avalonia 优化前后两种行模板的首次显示、逐条追加、批量追加、缩窄和还原，
  逐文件比较 10 对 PNG。另检查容器复用、行间距、回看时的锚点、跨页跳转、清空和替换。
- `compare` 将 Avalonia 原有的两个版本也纳入实测。六个版本按 `steady` 的顺序测试，
  再各自单独测量 `full` 的缩放阶段。每两轮正序和逆序各执行一次，每六轮覆盖全部启动位置。
- `probe` 在首次列表就绪后退出。各模式单独写入同名 JSONL，重复运行会覆盖同名结果。
- `summarize.py` 根据 JSONL 生成同名 CSV。P50 和 P95 按同一方案和阶段的全部操作合并计算，其余资源列取各轮中位数。
  GPU 计数器不可用时留空。检查 `gpu_samples`、`misses` 和 `size_errors`，再解读用时。

## WPF 平滑滚动对比

在本目录下单独运行。汇总脚本仅使用 Python 标准库。加上 `--quick` 可短跑一轮检查功能，正式对比请去掉该参数。

```powershell
dotnet build Wpf/DanmakuLite.RenderLab.Wpf.csproj -c Release -m:1 -warnaserror
$out = '../../artifacts/scrolling'
New-Item -ItemType Directory -Force -Path $out | Out-Null
& ./Wpf/bin/Release/net10.0-windows/win-x64/DanmakuLite.RenderLab.Wpf.exe --scroll |
    Set-Content -Encoding utf8 "$out/scroll.jsonl"
python -B tools/summarize_scroll.py "$out/scroll.jsonl"
& ./Wpf/bin/Release/net10.0-windows/win-x64/DanmakuLite.RenderLab.Wpf.exe --scroll --split |
    Set-Content -Encoding utf8 "$out/split.jsonl"
python -B tools/summarize_scroll.py "$out/split.jsonl"
```

回放使用实际的消息时间线、筛选、WPF 面板和行模板，离线预填 500 条，关闭礼物图下载。
每种负载用相同数据成对回放，预热后跑四轮，每轮交换开关顺序。低频每 480 ms 追加一条，
其余每 120 ms 追加 1、2、12、60、120 条。每批 12 条混合弹幕、礼物和 SC，其余为纯弹幕。
`--split` 使用弹幕、礼物、SC 三栏分别显示混合消息，每栏宽 400 DIP，每 120 ms 追加 12 或 120 条。
开启动画组绕过系统环境限制，保留面板的自适应降级。首行的 `CanAnimate` 表示「自动」在当前环境是否启用动画。
远程桌面或纯软件渲染下的结果不能代表本地硬件加速。

- `layout_p95_ms` 从追加开始到更新布局、调度器执行后台优先级回调为止，不包括等待整段动画播放。
  `input_p95_ms` 是后台线程投递到 UI 输入优先级队列后的等待时间。两者均合并四轮样本计算，不等同于屏幕帧率。
- `cpu_machine_pct` 为进程 CPU 时间占所有逻辑处理器的比例，`cpu_core_pct` 以单核为 100%。
  CPU、托管分配速率和阶段结束时的工作集取各轮中位数。工作集包含 WPF 缓存及其他阶段遗留的内存。
- `animations` 是布局后至少一栏检测到正位移的批次数。三栏模式另有各栏动画次数，`max_rows` 为各栏合计的峰值。
- `late` 表示批次耗时超过投送间隔，`misses` 和 `gaps` 分别检查扣除动画位移后的末行对齐和可见区域内的空隙，
  容差 2 DIP。异常批次的序号、栏索引、位移、底边偏差和剩余滚动距离保存在原始样本的 `anomalies` 中。
  每组计时结束后再等待 220 ms，确保所有栏位移归零、末行对齐且视口无空隙。

## 负载与校验

窗口为 400 × 510 DIP，使用 14 DIP 微软雅黑 UI，背景透明度约 15%。
窗口摆在主屏幕右下方，仅保留极小一角与主屏幕相交，以减少干扰并避免完全屏外时 WPF 跳过 GPU 工作。
滚动列表容量为 500 条，含 70% 普通文字弹幕、20% 礼物和 10% SC，穿插灯牌、消费等级和长文本。
列表满后每进一条就淘汰列表头一条。`full` 先预热 15 条，再按固定顺序执行各阶段。

| 阶段 | 操作 |
| --- | --- |
| idle | 启动后短暂静置 2 秒 |
| chat | 每 120 毫秒追加 1 条混合消息，共 40 次 |
| burst | 每 120 毫秒追加 12 条混合消息，共 40 次 |
| scroll | 每 24 毫秒滚动 76 DIP，向前 50 次再返回 50 次 |
| resize | 每 32 毫秒调整宽高 4 × 2 DIP，放大到 592 × 606 DIP 再还原，共 96 次 |

`steady` 先做 80 次混合追加和 20 步滚动，移除最早的 60 条，再固定窗口大小依次测量以下阶段。

| 阶段 | 操作 |
| --- | --- |
| idle | 静置 2.5 秒，确认最后一行可见 |
| grow | 每 120 毫秒追加 1 条，从 440 条增长至 500 条 |
| chat | 每 120 毫秒追加 1 条并淘汰 1 条，共 100 次 |
| burst | 每 120 毫秒追加 12 条并淘汰 12 条，共 40 次 |
| scroll | 与 `full` 相同的 100 步手动回看 |

所有追加都包含自动跟随到末尾。手动回看只计用户主动滚动的步骤。两组的预热方式和数据位置不同，
应在同一组内横向比较。若要模拟不同操作占比，按各阶段的操作次数给原始样本加权后重新计算分位数，
不能直接加权平均各段的 P95。

每步检查视口高度、末条消息身份、底部偏差和实际创建的行数。出现可变行高带来的估算误差时，
最多再跟随两次，补滚计入操作耗时。滚动阶段记录起点、中点与终点的序号，缩放阶段逐步校验目标宽高。
自绘方案额外记录行绘制回调次数。超出目标间隔的操作不会被丢弃。

## Avalonia 虚拟列表

原型使用 `ListBox` 和 `VirtualizingStackPanel`，每次追加后调用 `ScrollIntoView`。
在本实验的变高列表中，目标行尚未进入视口，这条路径会重新准备许多仍然可见的容器。
`compare` 保留这条路径作为 `Avalonia-stock-controls` 和 `Avalonia-stock-draw` 两个对照。

默认的 `Avalonia-controls` 和 `Avalonia-draw` 保留相同的 `ListBox`、模板和字体设置。
`FeedPanel` 用列表的容器生成器回收离开视口的行，淘汰旧消息时只更新保留行的索引。
`FeedViewport` 记录各行高度，跟随时从尾部向上填充，回看时保留首行和相对位置。
窗口宽度变化后重新估计行高，再测量实际可见行。未显示的消息不需要创建控件。

CSV 的 `containers_prepared` 统计 Avalonia 的 `ContainerPrepared` 事件，复用旧对象后重新绑定也计数。
`row_paints` 统计自绘行的绘制回调。这两列取每轮该阶段总数的中位数，空白表示未采集。
绘制回调不包含合成器平移和重组已有内容的工作，不能据此计算 GPU 重绘的像素数。

## 指标边界

- 启动时间从拉起进程至收到列表首次就绪信号，含框架、模板初始化和信号序列化。WPF 加载现有 ChatView 资源，
  Avalonia 的列表对照只加载消息列表。使用已安装的共享运行时，未清空系统文件缓存。
- 操作时间从更新列表或发出滚动、缩放请求，到同步布局、调度器返回后台优先级和视口校验结束。
  该值不含网络传输，也未等待显示器呈现，不能换算成实际帧率。每阶段尾部另留 100 毫秒观察异步渲染。
- CPU 是进程各线程的用户与内核时间总和。100% 表示一个逻辑核。短阶段可能含后台 JIT，不能推算长时间待机消耗。
  RSS 为阶段结束时的工作集，private 为私有提交量，均为 MiB。分配量来自 .NET 托管堆。
- GPU 来自本进程的 Windows PDH 计数器，busy 为最忙引擎在区间内的占比，gpu_ms 是各引擎时间之和，
  并行时可能重叠。未计桌面合成器。显存取阶段末的快照，不代表峰值或泄漏。
- 两个框架的虚拟列表和控件实现不同，自绘版共用行布局。测试不访问账号或直播服务。
  不含输入法、多面板、浮窗、翻译、实时图标下载、置顶或手动已读等完整应用功能。
  测试窗口和原生位图截图的透明合成路径也可能与完整应用在桌面上的呈现有差异。

## Avalonia 完整窗口回放

在仓库根目录执行以下命令。指定一个新的输出目录，避免覆盖以往的截图或数据。

```powershell
dotnet run --project experiments/Rendering/Client -c Release -- artifacts/client-replay
```

该进程在 Windows 桌面屏幕范围外创建实际透明窗口。房间、语音和榜单使用内存数据，
不读取用户配置，不注册托盘或全局快捷键。生成深色分栏、深色单栏、浅色单栏三张截图和 `results.json`。

- 分栏预热后逐条投递 240 次，切到观众模式后再次预热。观众模式会按订阅过滤部分事件。
- 单条投递 360 次、每批十条投递 80 次、滚动 300 次、切换标签 64 次、缩放 120 次。
- 记录从执行操作到 `UpdateLayout` 返回的 UI 线程耗时和分配量。投递主动调用刷新，统计不含推送、
  正常刷新周期等待和后续 GPU 呈现。进程 CPU 时间和工作集包括窗口与渲染资源。
- 断言跟随末行、可见容器数量及回看时的锚点。请独立比较同一宿主的多轮数据，
  这里的耗时和列表实验的帧延迟口径不同。
