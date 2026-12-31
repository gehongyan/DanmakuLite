using Avalonia.Automation;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Updates;
using DanmakuLite.ViewModels.Settings;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class AboutSection(DesktopShell shell)
{
    internal Control Build(ImageCacheViewModel? imageCache)
    {
        UpdateCoordinator? updates = shell.Updates;
        Button repository = Ui.Button("代码仓库", () => shell.Desktop.Open(AppVersion.RepositoryUrl), "link");
        Button check = Ui.Button("检查更新", () => _ = updates?.RunAsync(true), "link");
        Button channels = Ui.Button("更新设置", () => { }, "link");
        AutomationProperties.SetName(channels, "更新源与安装通道");
        Control picker = ChannelPicker(channel => _ = updates?.RunAsync(true, channel), updates?.Workflow);
        channels.Click += (_, _) =>
        {
            picker.IsVisible = !picker.IsVisible;
            if (picker.IsVisible)
            {
                Dispatcher.UIThread.Post(() => picker.BringIntoView(), DispatcherPriority.Loaded);
            }
        };
        Button licenses = Ui.Button("开源许可", () => _ = new LicensesWindow().ShowFor(shell.Window), "link");
        repository.IsEnabled = !shell.Context.Demo;
        CheckBox automatic = Fields.Toggle("自动检查更新", shell.Settings.CheckForUpdates, enabled =>
        {
            shell.Settings.CheckForUpdates = enabled;
            shell.ScheduleSave();
        });
        automatic.IsEnabled = updates != null;
        automatic.Height = 28;
        automatic.FontSize = 12;
        ToolTip.SetTip(automatic, "启动后及每 6 小时检查，安装前会询问");
        TextBlock version = Ui.Text($"浮幕 v{AppVersion.Display}", "subtle");
        version.FontSize = 11;
        version.TextTrimming = TextTrimming.CharacterEllipsis;
        version.Margin = new Thickness(6, 0);
        ToolTip.SetTip(version, version.Text);
        Grid title = Ui.Row("Auto,*,Auto", Fields.Title("更新与关于", 0, 0), version, automatic);
        WrapPanel links = new() { Margin = new Thickness(-7, 0, -7, 0) };
        links.Children.AddRange([check, channels, repository, licenses]);
        TextBlock status = Ui.Text("", "subtle", true);
        Control retry = SourceRetry(updates?.Workflow, shell.Lifetime);
        if (updates != null)
        {
            updates.Workflow.Changed += Refresh;
        }

        Refresh();
        return Ui.Stack(0, title, links, status, retry, picker, HistoryRow(), ImageCacheRow(imageCache));

        void Refresh()
        {
            UpdateWorkflow? workflow = updates?.Workflow;
            UpdateSource source = workflow?.Source ?? shell.Settings.UpdateSource;
            ToolTip.SetTip(channels, $"更新源为 {source.DisplayName()}，当前使用 {UpdateChannel.Current.Name}");
            check.Content = workflow?.Button ?? "检查更新";
            check.IsEnabled = picker.IsEnabled = channels.IsEnabled = workflow is { Busy: false };
            status.Text = workflow?.Status;
            status.IsVisible = !string.IsNullOrEmpty(status.Text);
        }
    }

    private Control HistoryRow()
    {
        AppSettings settings = shell.Settings;
        TextBlock limit = Ui.Text("");
        TextBlock minimum = Ui.Text("");
        Button total = new() { Width = 92 };
        Button reserve = new() { Width = 78 };
        Configure(total, "消息历史上限", limit, false);
        Configure(reserve, "每类保底", minimum, true);
        ToolTip.SetTip(total, HistoryLimits.Hint);
        Refresh();
        WrapPanel row = new() { Margin = new Thickness(0, 2) };
        StackPanel first = Ui.Inline(6, Ui.Text("历史上限"), total);
        first.Margin = new Thickness(0, 0, 14, 0);
        row.Children.Add(first);
        row.Children.Add(Ui.Inline(6, Ui.Text("每类保底"), reserve));
        return row;

        void Refresh()
        {
            int capacity = settings.HistoryLimit;
            int count = settings.HistoryMinimum;
            limit.Text = HistoryLimits.Label(capacity);
            minimum.Text = HistoryLimits.Label(HistoryLimits.EffectiveMinimum(capacity, count));
            ToolTip.SetTip(reserve, HistoryLimits.MinimumHint(capacity, count));
        }

        void Configure(Button button, string label, TextBlock value, bool grouped)
        {
            value.FontSize = 12;
            button.Content = Ui.Inline(8, value, Ui.Glyph("\uE70D", 10));
            button.Height = 28;
            AutomationProperties.SetName(button, label);
            button.Click += (_, _) =>
            {
                int current = grouped ? settings.HistoryMinimum : settings.HistoryLimit;
                IEnumerable<int> choices = grouped ? HistoryLimits.Minimums : HistoryLimits.Choices;
                Ui.OpenMenu(button, choices.Select(count =>
                {
                    string name = grouped ? HistoryLimits.OptionLabel(settings.HistoryLimit, count)
                        : HistoryLimits.Label(count);
                    return Ui.Menu(name, () =>
                    {
                        if (grouped)
                        {
                            settings.HistoryMinimum = count;
                        }
                        else
                        {
                            settings.HistoryLimit = count;
                        }
                        Refresh();
                        shell.ApplySettings();
                    }, current == count ? "\uE73E" : null);
                }), true);
            };
        }
    }

    internal static Control SourceRetry(UpdateWorkflow? workflow, CancellationToken token)
    {
        TextBlock question = Ui.Text("", wrap: true);
        question.FontSize = 12;
        Button retry = Ui.Button("切换并重试", () => _ = workflow?.RetryAsync(token), "link");
        Button cancel = Ui.Button("取消", () => workflow?.DismissRetry(), "link");
        WrapPanel actions = new() { Margin = new Thickness(-7, 0, -7, 0) };
        actions.Children.AddRange([retry, cancel]);
        Control panel = Ui.Stack(0, question, actions);
        if (workflow != null)
        {
            workflow.Changed += Refresh;
        }
        Refresh();
        return panel;

        void Refresh()
        {
            question.Text = workflow?.RetryQuestion;
            panel.IsVisible = question.Text != null;
            panel.IsEnabled = workflow is { Busy: false };
            if (panel.IsVisible && panel.IsEffectivelyVisible)
            {
                Dispatcher.UIThread.Post(() => panel.BringIntoView(), DispatcherPriority.Loaded);
            }
        }
    }

    internal static Control ChannelPicker(Action<UpdateChannel> apply, UpdateWorkflow? workflow)
    {
        SegmentPicker sources = new(["GitHub", "国内镜像"], (int)(workflow?.Source ?? UpdateSource.GitHub),
            index => workflow?.SelectSource((UpdateSource)index), size: 12)
        { Width = 174 };
        ToolTip.SetTip(sources, "选择后自动保存。检查和下载仅使用所选来源，失败后会询问是否切换。");
        if (workflow != null)
        {
            workflow.SourceChanged += source => sources.SetSelection((int)source);
        }

        UpdateChannel current = UpdateChannel.Current;
        bool wpf = current.IsWpf;
        bool standalone = current.SelfContained;
        TextBlock hint = Ui.Text("", "subtle", true);
        hint.FontSize = 11;
        Button change = Ui.Button("切换通道", () => apply(Selected()), "link");
        SegmentPicker client = new(["WPF", "Avalonia"], wpf ? 0 : 1, index =>
        {
            wpf = index == 0;
            Refresh();
        }, size: 12)
        { Width = 174 };
        SegmentPicker runtime = new(["依赖框架", "自包含"], standalone ? 1 : 0, index =>
        {
            standalone = index == 1;
            Refresh();
        }, size: 12)
        { Width = 174 };

        Refresh();
        Control panel = Ui.Stack(6, Fields.Line("更新源", sources),
            Fields.Line("客户端", client), Fields.Line("运行环境", runtime),
            Ui.Row("*,Auto", hint, change));
        panel.IsVisible = false;
        panel.PropertyChanged += (_, args) =>
        {
            if (args.Property == Visual.IsVisibleProperty && panel.IsVisible)
            {
                wpf = current.IsWpf;
                standalone = current.SelfContained;
                client.SetSelection(wpf ? 0 : 1);
                runtime.SetSelection(standalone ? 1 : 0);
                Refresh();
            }
        };
        return panel;

        UpdateChannel Selected() => UpdateChannel.FromOptions(wpf, standalone);

        void Refresh()
        {
            UpdateChannel selected = Selected();
            change.IsEnabled = selected != current;
            hint.Text = selected == current ? $"当前使用 {current.Name}" : selected.Requirement;
        }
    }

    internal static Grid ImageCacheRow(ImageCacheViewModel? imageCache)
    {
        TextBlock status = Ui.Text(imageCache?.Status ?? "离线演示", "subtle");
        ToolTip.SetTip(status, "图片缓存占用的磁盘空间");
        Button clear = Ui.Button("清除缓存", () => _ = imageCache?.ClearAsync(), "link");
        AutomationProperties.SetName(clear, "清除图片缓存");
        ToolTip.SetTip(clear, ImageCacheViewModel.Help);
        clear.IsEnabled = imageCache is { IsClearing: false };
        if (imageCache != null)
        {
            imageCache.Changed += () =>
            {
                status.Text = imageCache.Status;
                clear.IsEnabled = !imageCache.IsClearing;
            };
        }
        Grid row = Ui.Row("Auto,*,Auto", Ui.Text("图片缓存"), status, clear);
        row.ColumnSpacing = 8;
        return row;
    }
}
