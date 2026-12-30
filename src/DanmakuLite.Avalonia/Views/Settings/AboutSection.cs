using Avalonia.Automation;
using Avalonia.Controls.Templates;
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
        Button source = Ui.Button("代码仓库", () => shell.Desktop.Open(AppVersion.RepositoryUrl), "link");
        Button check = Ui.Button("检查更新", () => _ = updates?.RunAsync(true), "link");
        Button channels = Ui.Button("安装通道", () => { }, "link");
        Control picker = ChannelPicker(channel => _ = updates?.RunAsync(true, channel));
        channels.Click += (_, _) =>
        {
            picker.IsVisible = !picker.IsVisible;
            if (picker.IsVisible)
            {
                Dispatcher.UIThread.Post(() => picker.BringIntoView(), DispatcherPriority.Loaded);
            }
        };
        ToolTip.SetTip(channels, $"当前使用 {UpdateChannel.Current.Name}，点击切换安装包");
        Button licenses = Ui.Button("开源许可", () => _ = ShowLicenses(), "link");
        source.IsEnabled = !shell.Context.Demo;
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
        links.Children.AddRange([check, channels, source, licenses]);
        TextBlock status = Ui.Text("", "subtle", true);
        if (updates != null)
        {
            updates.Workflow.Changed += Refresh;
        }

        Refresh();
        return Ui.Stack(0, title, links, picker, status, ImageCacheRow(imageCache));

        void Refresh()
        {
            UpdateWorkflow? workflow = updates?.Workflow;
            check.Content = workflow?.Button ?? "检查更新";
            check.IsEnabled = picker.IsEnabled = channels.IsEnabled = workflow is { Busy: false };
            status.Text = workflow?.Status;
            status.IsVisible = !string.IsNullOrEmpty(status.Text);
        }
    }

    internal static Control ChannelPicker(Action<UpdateChannel> apply)
    {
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
        Control panel = Ui.Stack(6, Fields.Line("客户端", client), Fields.Line("运行环境", runtime),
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

    private async Task ShowLicenses()
    {
        IReadOnlyList<LicenseNotice> items = LicenseNotice.Load(typeof(AboutSection).Assembly);
        TextBlock scope = Ui.Text("", "subtle", true);
        // 依赖声明可能有数千行。按段落虚拟化，避免一次为整个文档排版。
        ListBox content = new()
        {
            Height = 290,
            ItemTemplate = new FuncDataTemplate<string>((paragraph, _) => new SelectableTextBlock
            {
                Text = paragraph,
                TextWrapping = TextWrapping.Wrap
            })
        };
        ComboBox names = Fields.Choose(items.Select(x => x.Name).ToArray(), 0, Select);
        Select(0);
        Sheet sheet = new("开源许可", Ui.Stack(8, names, scope, content), "完成") { Width = 532 };
        await sheet.ShowInfo(shell.Window);

        void Select(int index)
        {
            LicenseNotice entry = items[index];
            scope.Text = $"{entry.License} · {entry.Scope}";
            content.ItemsSource = entry.Text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
            content.ScrollIntoView(0);
        }
    }
}
