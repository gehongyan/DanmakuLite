using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using DanmakuLite.Desktop.Views.Settings;
using DanmakuLite.Services.Diagnostics;
using DanmakuLite.ViewModels.Diagnostics;

namespace DanmakuLite.Desktop.Views.Diagnostics;

internal sealed class PerformanceWindow : Window
{
    private readonly PerformanceMonitor _monitor;
    private readonly PerformanceDashboard _dashboard;
    private readonly TextBlock _uptime = Ui.Text("", "subtle");
    private readonly TextBlock _status = Ui.Text("", "subtle", true);
    private readonly TextBlock _first = Ui.Text("", "mint");
    private readonly TextBlock _second = Ui.Text("");
    private readonly TextBlock _scale = Ui.Text("", "subtle", true);
    private readonly Button _rateChoice = new();
    private readonly TextBlock _rateLabel = Ui.Text("");
    private readonly Button _record;
    private readonly Button _export;
    private readonly TrendPlot _plot;
    private readonly List<(MetricCell Cell, TextBlock Text)> _cells = [];

    static PerformanceWindow()
    {
        WidthProperty.OverrideDefaultValue<PerformanceWindow>(448);
        HeightProperty.OverrideDefaultValue<PerformanceWindow>(612);
        MinWidthProperty.OverrideDefaultValue<PerformanceWindow>(372);
        MinHeightProperty.OverrideDefaultValue<PerformanceWindow>(320);
        WindowStartupLocationProperty.OverrideDefaultValue<PerformanceWindow>(WindowStartupLocation.CenterOwner);
        ShowInTaskbarProperty.OverrideDefaultValue<PerformanceWindow>(false);
    }

    internal PerformanceWindow(PerformanceMonitor monitor, AppSettings? settings = null, Action? scheduleSave = null)
    {
        _monitor = monitor;
        _dashboard = new(monitor, settings, scheduleSave);
        _plot = new TrendPlot(_dashboard.Trend) { Height = 78, Margin = new Thickness(2, 10, 2, 8) };
        Title = $"浮幕 · {PerformanceDashboard.Title}";
        Palette.SetTextRendering(this);
        this.Bind(BackgroundProperty, this.GetResourceObservable("Surface"));
        using Stream icon = AssetLoader.Open(new Uri("avares://DanmakuLite.Avalonia/Assets/Floating.ico"));
        Icon = new WindowIcon(icon);

        _record = Ui.Button("", () => _ = _dashboard.ToggleRecordingAsync(), "primary");
        _export = Ui.Button("导出报告", () => _ = _dashboard.ExportAsync(PickReportAsync), "soft");
        ToolTip.SetTip(_record, PerformanceDashboard.RecordingHint);
        ToolTip.SetTip(_export, PerformanceDashboard.ExportHint);

        StackPanel body = Ui.Stack(0, Graph(), Table(_dashboard.Messages), Fields.Rule(8, 8),
            Table(_dashboard.Rendering), Fields.Rule(8, 8), Table(_dashboard.Resources));
        Grid layout = Ui.Rows("Auto,*,Auto", Header(), Ui.Scroll(body), Footer());
        layout.Margin = new Thickness(16, 12);
        Content = layout;
        _dashboard.Changed += Refresh;
        PropertyChanged += (_, eventArgs) =>
        {
            if (eventArgs.Property == IsVisibleProperty || eventArgs.Property == WindowStateProperty)
            {
                _monitor.Observe(IsVisible && WindowState != WindowState.Minimized);
            }
        };
        Refresh();
    }

    private Control Header()
    {
        TextBlock title = Ui.Text(PerformanceDashboard.Title, "title");
        title.FontSize = 16;
        _uptime.FontSize = 12;
        _uptime.Margin = new Thickness(4, 0, 0, 0);
        CheckBox pin = Fields.Toggle("置顶", Topmost, value => Topmost = value);
        pin.Width = 78;
        pin.Height = 28;
        Grid header = Ui.Row("*,Auto", Ui.Inline(8, Ui.Logo(24), title, _uptime), pin);
        header.Margin = new Thickness(0, 0, 0, 10);
        return header;
    }

    private Border Graph()
    {
        SegmentPicker choices = new(["消息", "排版", "内存"], 0, _dashboard.SetSeries, 24, 12) { Width = 148 };
        _scale.FontSize = 11;
        _scale.TextAlignment = TextAlignment.Right;
        _scale.Margin = new Thickness(6, 0, 0, 0);
        _first.FontWeight = _second.FontWeight = FontWeight.SemiBold;
        _second.TextAlignment = TextAlignment.Right;
        _second.Bind(TextBlock.ForegroundProperty, _second.GetResourceObservable("Gold"));
        _rateLabel.FontSize = 12;
        _rateChoice.Content = Ui.Inline(6, _rateLabel, Ui.Glyph("\uE70D", 10));
        _rateChoice.MinHeight = 24;
        _rateChoice.Padding = new Thickness(6, 0);
        AutomationProperties.SetName(_rateChoice, "消息统计粒度");
        ToolTip.SetTip(_rateChoice, PerformanceDashboard.RateHint);
        _rateChoice.Click += (_, _) => Ui.OpenMenu(_rateChoice, MessageRateWindow.Choices.Select(seconds =>
            Ui.Menu(MessageRateWindow.Label(seconds), () => _dashboard.SetRateWindow(seconds),
                _dashboard.RateSeconds == seconds ? "\uE73E" : null)), true);
        Grid legend = Ui.Row("*,Auto,*", _first, _rateChoice, _second);
        legend.Height = 24;
        Border chart = new()
        {
            Child = Ui.Stack(0, Ui.Row("Auto,*", choices, _scale), _plot, legend),
            Margin = new Thickness(0, 0, 0, 8),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10)
        };
        chart.Bind(Border.BackgroundProperty, chart.GetResourceObservable("Input"));
        return chart;
    }

    private UniformGrid Table(MetricCell[] cells)
    {
        UniformGrid group = new() { Columns = 2, Margin = new Thickness(-9, 0) };
        foreach (MetricCell cell in cells)
        {
            TextBlock label = Ui.Text(cell.Label, "subtle");
            label.FontSize = 12;
            TextBlock text = Ui.Text(cell.Value);
            text.FontWeight = FontWeight.Medium;
            text.TextAlignment = TextAlignment.Right;
            _cells.Add((cell, text));
            Grid row = Ui.Row("Auto,*", label, text);
            row.Background = Brushes.Transparent;
            row.Margin = new Thickness(9, 0);
            row.Height = 25;
            ToolTip.SetTip(row, cell.Hint);
            group.Children.Add(row);
        }
        return group;
    }

    private Control Footer()
    {
        Button reset = Ui.Button("重置统计", _dashboard.Reset);
        ToolTip.SetTip(reset, "清空当前趋势，不影响消息、正在写入的记录或 .NET 累计指标。");
        Button folder = Ui.Button("记录目录", _dashboard.OpenFolder, "link");
        folder.FontSize = 12;
        folder.Margin = new Thickness(0, 0, -7, 0);
        folder.IsEnabled = _monitor.CanRecord;
        ToolTip.SetTip(folder, _monitor.Folder);
        _status.FontSize = 12;
        AutomationProperties.SetName(_status, "记录状态");
        Grid actions = Ui.Row("*,*,*", _record, _export, reset);
        actions.ColumnSpacing = 8;
        actions.Margin = new Thickness(0, 5, 0, 0);
        foreach (Control button in actions.Children)
        {
            button.Height = 32;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
        }
        return Ui.Stack(0, Fields.Rule(8, 8), Ui.Row("*,Auto", _status, folder), actions);
    }

    private void Refresh()
    {
        _uptime.Text = _dashboard.Uptime;
        _record.Content = _dashboard.RecordLabel;
        _record.IsEnabled = _dashboard.CanRecord;
        _export.IsEnabled = _dashboard.CanExport;
        _status.Text = _dashboard.Status;
        _status.Foreground = _dashboard.IsRecording ? Palette.Current.Gold : Palette.Current.Muted;
        _rateChoice.IsVisible = _dashboard.ShowRateWindow;
        _rateLabel.Text = MessageRateWindow.Label(_dashboard.RateSeconds);
        _first.Text = _dashboard.Trend.First;
        _second.Text = _dashboard.Trend.Second;
        _scale.Text = _dashboard.Trend.Scale;
        foreach ((MetricCell cell, TextBlock text) in _cells)
        {
            text.Text = cell.Value;
        }
        _plot.InvalidateVisual();
    }

    private async Task<Stream?> PickReportAsync()
    {
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出性能报告",
            SuggestedFileName = _dashboard.FileName,
            DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV 表格") { Patterns = ["*.csv"] }]
        });
        if (file == null)
        {
            return null;
        }
        using (file)
        {
            return await file.OpenWriteAsync();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _dashboard.Changed -= Refresh;
        _dashboard.Dispose();
        _monitor.Observe(false);
        base.OnClosed(e);
    }
}
