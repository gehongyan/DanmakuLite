using System.IO;
using System.Windows.Controls.Primitives;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Diagnostics;
using DanmakuLite.Themes;
using DanmakuLite.ViewModels.Diagnostics;
using Microsoft.Win32;

namespace DanmakuLite.Views.Diagnostics;

internal partial class PerformanceWindow
{
    private readonly PerformanceMonitor _monitor;
    private readonly PerformanceDashboard _dashboard;
    private bool _recording;

    internal PerformanceWindow(PerformanceMonitor monitor, AppSettings? settings = null, Action? scheduleSave = null)
    {
        _monitor = monitor;
        _dashboard = new(monitor, settings, scheduleSave);
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Messages.ItemsSource = _dashboard.Messages;
        Rendering.ItemsSource = _dashboard.Rendering;
        ResourcesList.ItemsSource = _dashboard.Resources;
        Record.ToolTip = PerformanceDashboard.RecordingHint;
        Export.ToolTip = PerformanceDashboard.ExportHint;
        Folder.ToolTip = monitor.Folder;
        RateChoice.ToolTip = PerformanceDashboard.RateHint;
        Plot.Trend = _dashboard.Trend;
        _dashboard.Changed += Refresh;
        IsVisibleChanged += (_, _) => Observe();
        StateChanged += (_, _) => Observe();
        Refresh();
    }

    private void Observe() => _monitor.Observe(IsVisible && WindowState != WindowState.Minimized);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemePalette.ApplyFromOwner(this);
    }

    private void ChangeTrend(object sender, RoutedEventArgs e) =>
        _dashboard.SetSeries(LayoutTrend.IsChecked == true ? 1 : MemoryTrend.IsChecked == true ? 2 : 0);

    private void ChooseRateWindow(object sender, RoutedEventArgs e)
    {
        ContextMenu menu = new() { PlacementTarget = RateChoice, Placement = PlacementMode.Bottom };
        menu.SetResourceReference(StyleProperty, "ActionMenu");
        foreach (int seconds in MessageRateWindow.Choices)
        {
            MenuItem item = new()
            {
                Header = MessageRateWindow.Label(seconds),
                Icon = _dashboard.RateSeconds == seconds ? "\uE73E" : null
            };
            item.Click += (_, _) => _dashboard.SetRateWindow(seconds);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Refresh()
    {
        Uptime.Text = _dashboard.Uptime;
        Record.Content = _dashboard.RecordLabel;
        Record.IsEnabled = _dashboard.CanRecord;
        Export.IsEnabled = _dashboard.CanExport;
        Folder.IsEnabled = _monitor.CanRecord;
        Status.Text = _dashboard.Status;
        if (_recording != _dashboard.IsRecording)
        {
            _recording = _dashboard.IsRecording;
            Status.SetResourceReference(ForegroundProperty, _recording ? "Gold" : "Muted");
        }
        RateChoice.Visibility = _dashboard.ShowRateWindow ? Visibility.Visible : Visibility.Collapsed;
        RateLabel.Text = MessageRateWindow.Label(_dashboard.RateSeconds);
        Scale.Text = _dashboard.Trend.Scale;
        First.Text = _dashboard.Trend.First;
        Second.Text = _dashboard.Trend.Second;
        Plot.InvalidateVisual();
    }

    private async void ToggleRecording(object sender, RoutedEventArgs e) => await _dashboard.ToggleRecordingAsync();
    private void OpenFolder(object sender, RoutedEventArgs e) => _dashboard.OpenFolder();
    private void Reset(object sender, RoutedEventArgs e) => _dashboard.Reset();

    private async void ExportReport(object sender, RoutedEventArgs e) =>
        await _dashboard.ExportAsync(() =>
        {
            SaveFileDialog dialog = new()
            {
                FileName = _dashboard.FileName,
                Filter = "CSV 表格 (*.csv)|*.csv",
                DefaultExt = ".csv"
            };
            return Task.FromResult<Stream?>(dialog.ShowDialog(this) == true ? dialog.OpenFile() : null);
        });

    protected override void OnClosed(EventArgs e)
    {
        _dashboard.Changed -= Refresh;
        _dashboard.Dispose();
        _monitor.Observe(false);
        base.OnClosed(e);
    }
}
