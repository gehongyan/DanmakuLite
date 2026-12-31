using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.ViewModels.Settings;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class PerformanceSection : StackPanel
{
    private readonly DesktopShell _shell;
    private readonly ImageCacheViewModel? _imageCache;
    private readonly TextBlock _limit = Ui.Text("");
    private readonly TextBlock _minimum = Ui.Text("");
    private readonly Button _reserve = new();

    internal PerformanceSection(DesktopShell shell)
    {
        _shell = shell;
        _imageCache = shell.Context.Demo ? null : new ImageCacheViewModel();
        Button open = Ui.Button("实时诊断", shell.Diagnostics.Open, "link");
        ToolTip.SetTip(open, "在独立窗口查看实时性能、记录数据和导出报告");
        Children.Add(Ui.Row("*,Auto", Fields.Title("性能与存储", 0, 0), open));
        Button total = new();
        Configure(total, "消息历史上限", _limit, false);
        Configure(_reserve, "每类保留", _minimum, true);
        ToolTip.SetTip(total, HistoryLimits.Hint);
        UniformGrid fields = new()
        {
            Columns = 2,
            Margin = new Thickness(-7, 0),
            Children = { Field("历史上限", total), Field("每类保留", _reserve) }
        };
        fields.SizeChanged += (_, args) => fields.Columns = args.NewSize.Width < 316 ? 1 : 2;
        Children.Add(fields);
        Children.Add(ImageCacheRow(_imageCache));
        Children.Add(Fields.Rule(4, 5));
    }

    internal void Open()
    {
        Refresh();
        _ = _imageCache?.RefreshAsync();
    }

    private void Refresh()
    {
        int capacity = _shell.Settings.HistoryLimit;
        int count = _shell.Settings.HistoryMinimum;
        _limit.Text = HistoryLimits.Label(capacity);
        _minimum.Text = HistoryLimits.Label(HistoryLimits.EffectiveMinimum(capacity, count));
        ToolTip.SetTip(_reserve, HistoryLimits.MinimumHint(capacity, count));
    }

    private static Grid Field(string label, Button button)
    {
        Grid field = Ui.Row("Auto,*", Ui.Text(label), button);
        field.Margin = new Thickness(7, 2);
        field.ColumnSpacing = 8;
        return field;
    }

    private void Configure(Button button, string label, TextBlock value, bool grouped)
    {
        value.FontSize = 12;
        button.Content = Ui.Inline(8, value, Ui.Glyph("\uE70D", 10));
        button.Classes.Add("soft");
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) =>
        {
            AppSettings settings = _shell.Settings;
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
                    _shell.ApplySettings();
                }, current == count ? "\uE73E" : null);
            }), true);
        };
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
