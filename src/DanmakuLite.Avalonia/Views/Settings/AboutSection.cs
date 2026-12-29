using Avalonia.Automation;
using Avalonia.Controls.Templates;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.ViewModels.Settings;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class AboutSection(DesktopShell shell)
{
    private const string Repository = "https://github.com/gehongyan/DanmakuLite";

    internal Control Build(ImageCacheViewModel? imageCache)
    {
        Button source = Ui.Button("代码仓库", () => shell.Desktop.Open(Repository), "link");
        Button versions = Ui.Button("发布记录", () => shell.Desktop.Open($"{Repository}/releases"), "link");
        Button licenses = Ui.Button("开源许可", () => _ = ShowLicenses(), "link");
        source.IsEnabled = versions.IsEnabled = !shell.Context.Demo;
        TextBlock version = Ui.Text("浮幕 · Avalonia 预览版", "subtle");
        version.FontSize = 11;
        StackPanel title = Ui.Inline(6, Fields.Title("更新与关于", 0, 0), version);
        title.Height = 28;
        StackPanel links = Ui.Inline(0, versions, source, licenses);
        links.Margin = new Thickness(-7, 0, 0, 0);
        return Ui.Stack(0, title, links, ImageCacheRow(imageCache));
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
