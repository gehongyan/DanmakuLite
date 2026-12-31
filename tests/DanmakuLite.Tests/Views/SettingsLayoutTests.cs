using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;
using DanmakuLite.Updates;
using DanmakuLite.ViewModels.Settings;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class SettingsLayoutTests(WpfTestHost host)
{
    [Fact]
    public Task ProfileWrapsTheWholeNameAlongsideTheAccountButton() => host.RunAsync(() =>
    {
        const string name = "乘风航行一直到下一个黎明AcrossTheSea123456789";
        SettingsView view = Open();
        view.Open(new AppSettings(), new Account(1, name, null), true);
        Layout(view, 740, 900);
        Assert.Equal(name, view.DisplayName.Text);
        Assert.Equal(TextTrimming.None, view.DisplayName.TextTrimming);
        Assert.True(view.DisplayName.ActualHeight > view.DisplayName.FontSize * 2);
        Point right = view.DisplayName.TranslatePoint(new Point(view.DisplayName.ActualWidth, 0), view.AccountAction);
        Assert.True(right.X <= 1);
    });

    private static SettingsView Open()
    {
        SettingsView view = new()
        {
            FontFamily = Application.Current.Resources.Require<FontFamily>("UiFontFamily"),
            FontSize = 13,
            UseLayoutRounding = true
        };
        view.Open(new AppSettings(), null, true);
        return view;
    }

    private static void Layout(SettingsView view, double width, double height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
    }

    private static void AssertOrder(FrameworkElement column, params FrameworkElement[] controls)
    {
        double bottom = 0;
        foreach (FrameworkElement item in controls)
        {
            Assert.True(column.IsAncestorOf(item), item.Name);
            Point point = item.TranslatePoint(default, column);
            Assert.True(point.Y >= bottom, item.Name);
            Assert.True(item.ActualHeight > 0 && item.ActualWidth > 0, item.Name);
            Assert.InRange(point.X + item.ActualWidth, 0, column.ActualWidth + 1);
            bottom = point.Y + item.ActualHeight;
        }
    }

    [Fact]
    public Task AnimationChoicesStayInAppearanceAndApplyToBothModes() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        SettingsView view = new();
        view.Open(settings, null, true);
        Assert.True(view.AnimationAuto.IsChecked);
        foreach (int width in new[] { 798, 680, 360, 340, 336, 288, 798 })
        {
            Layout(view, width, 769);
            AssertOrder(view.Primary, view.HighContrast, view.AnimationChoices, view.KeyChoice);
            Assert.True(view.AnimationAlways.ActualWidth >= 56);
            double edge = view.AnimationAlways.TranslatePoint(default, view.Primary).X;
            Assert.InRange(edge + view.AnimationAlways.ActualWidth, 0, view.Primary.ActualWidth + 1);
        }

        view.AnimationAlways.IsChecked = true;
        view.AnimationAlways.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(AnimationMode.Always, settings.AnimationMode);
        settings.SwitchPreset("主播");
        view.LoadPreset(settings);
        Assert.True(view.AnimationAlways.IsChecked);
        view.AnimationOff.IsChecked = true;
        view.AnimationOff.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(AnimationMode.Off, settings.AnimationMode);
        view.Open(new AppSettings(), null, true);
        Assert.True(view.AnimationAuto.IsChecked);
    });

    [Fact]
    public Task HistoryChoicesShowTheEffectiveFloorWithoutChangingTheSavedValue() => host.RunAsync(() =>
    {
        SettingsView view = Open();
        AppSettings settings = new() { HistoryLimit = 200, HistoryMinimum = 200 };
        view.Open(settings, null, true);
        Size size = SettingsWindowPlacement.Preferred;
        Layout(view, size.Width, size.Height);
        Assert.Equal("25 条", view.MinimumValue.Text);
        Assert.Equal(200, settings.HistoryMinimum);
        Assert.Equal("200 条", view.HistoryValue.Text);

        settings.HistoryLimit = 10000;
        view.Open(settings, null, true);
        Layout(view, size.Width, size.Height);
        Assert.Equal("200 条", view.MinimumValue.Text);
        Assert.Equal(HistoryLimits.Label(10000), view.HistoryValue.Text);
        Assert.True(view.HistoryValue.ActualWidth < view.HistoryChoice.ActualWidth - 16);
        Assert.Equal(0, view.SettingsScroll.ScrollableHeight);
    });

    [Fact]
    public Task ClearingImagesKeepsSettingsAndBothColumnLayoutsStable() => host.RunTaskAsync(async () =>
    {
        TaskCompletionSource<long> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ImageCacheViewModel cache = new(_ => Task.FromResult(128L * 1024 * 1024), _ => pending.Task);
        SettingsView view = new(cache);
        view.Open(new AppSettings(), null, true);
        view.Changed += () => throw new InvalidOperationException("清理缓存不应保存设置");
        await cache.RefreshAsync();
        Assert.Equal("128 MiB", view.ImageCacheStatus.Text);
        Assert.Equal("清除缓存", view.ClearImageCache.Content);
        Assert.Equal(ImageCacheViewModel.Help, view.ClearImageCache.ToolTip);
        foreach (int width in new[] { 798, 680, 336, 288, 798 })
        {
            Layout(view, width, 769);
            AssertOrder(view.Primary, view.DraftAction, view.PerformanceSection, view.About);
            AssertOrder(view.PerformanceSection, view.OpenDiagnostics, view.HistoryChoice, view.ClearImageCache);
            AssertOrder(view.PerformanceSection, view.OpenDiagnostics, view.MinimumChoice, view.ClearImageCache);
            Assert.InRange(Math.Abs(view.HistoryChoice.ActualWidth - view.MinimumChoice.ActualWidth), 0, 1);
            Assert.True(view.HistoryChoice.ActualWidth >= 82);
            Point offset = view.MinimumChoice.TranslatePoint(default, view.HistoryChoice);
            if (width == 798)
            {
                Assert.True(offset.X > view.HistoryChoice.ActualWidth);
                Assert.Equal(0, offset.Y);
            }
            if (width == 288)
            {
                Assert.Equal(0, offset.X);
                Assert.True(offset.Y > view.HistoryChoice.ActualHeight);
            }
            Assert.True(view.ImageCacheStatus.ActualWidth >= 90);
        }

        cache.Changed += () =>
        {
            if (!cache.IsClearing)
            {
                finished.TrySetResult();
            }
        };
        view.ClearImageCache.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(view.ClearImageCache.IsEnabled);
        Assert.Equal("正在清除…", view.ImageCacheStatus.Text);
        pending.SetResult(0);
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.True(view.ClearImageCache.IsEnabled);
        Assert.Equal("已清除 · 0 B", view.ImageCacheStatus.Text);
    });

    [Fact]
    public Task SourceOptionsAndRetryFitBothSettingsColumnsAndNarrowWindows() => host.RunAsync(() =>
    {
        SettingsView view = Open();
        view.ChannelAction.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        view.ShowUpdate("检查更新", "GitHub · 检查更新失败，请检查网络后重试。",
            source: UpdateSource.GitHub, retryQuestion: new UpdateRetry(UpdateChannel.AvaloniaStandalone, null)
                .Question(UpdateSource.Domestic));
        foreach (int width in new[] { 798, 680, 360, 336, 288, 798 })
        {
            Layout(view, width, 760);
            AssertOrder(view.About, view.UpdateStatus, view.SourceRetryPanel, view.ChannelPanel);
            AssertOrder(view.ChannelPanel, view.SourceGitHub, view.ChannelWpf, view.ChannelFramework);
            AssertOrder(view.SourceRetryPanel, view.SourceRetryQuestion, view.RetryUpdate);
            Assert.True(view.DismissRetry.TranslatePoint(default, view.RetryUpdate).X >= view.RetryUpdate.ActualWidth);
            double domesticLeft = view.SourceDomestic.TranslatePoint(default, view.SourceGitHub).X;
            Assert.True(domesticLeft >= view.SourceGitHub.ActualWidth);
        }
    });

    [Fact]
    public Task ShortUpdateStatusFitsBesideActionsAndLongErrorsCanWrapAndScroll() => host.RunAsync(() =>
    {
        SettingsView view = Open();
        Size size = SettingsWindowPlacement.Preferred;
        Layout(view, size.Width - 2, size.Height - 51);
        double before = view.SettingsScroll.ExtentHeight;
        view.ShowUpdate("检查更新", "当前已是最新版本");
        view.UpdateLayout();
        Assert.Equal(before, view.SettingsScroll.ExtentHeight);
        Assert.Equal(0, view.SettingsScroll.ScrollableHeight);
        Assert.True(view.UpdateStatus.TranslatePoint(default, view.Licenses).X >= view.Licenses.ActualWidth);
        double singleLine = view.UpdateStatus.ActualHeight;
        Assert.True(singleLine > 0);

        view.ShowUpdate("检查更新", "本次检查未能完成，无法校验安装包，请检查网络连接后重试或稍后再试。");
        view.UpdateLayout();
        Assert.True(view.UpdateStatus.ActualHeight > singleLine);
        Assert.True(view.SettingsScroll.ScrollableHeight > 0);
        view.ShowUpdate("检查更新");
        view.UpdateLayout();
        Assert.Equal(before, view.SettingsScroll.ExtentHeight);
    });

    [Fact]
    public Task ExpandedEventsScrollIndependentlyOfAccountAndUpdateActions() => host.RunAsync(() =>
    {
        SettingsView view = Open();
        Size size = SettingsWindowPlacement.Preferred;
        Layout(view, size.Width - 2, size.Height - 51);
        AssertOrder(view.Primary, view.Face, view.OpacitySlider, view.FontSlider, view.KeyChoice,
            view.SimpleChinese, view.TranslationAction, view.AutoUpdate, view.UpdateAction);
        AssertOrder(view.Details, view.PresetPanel, view.Shortcuts, view.EventsPanel, view.MessageDisplayToggle);
        Assert.Equal(0, view.SettingsScroll.ScrollableHeight);
        Assert.Equal(0, view.DetailsScroll.ScrollableHeight);
        Point updatePosition = view.UpdateAction.TranslatePoint(default, view);
        view.EventsPanel.EventDisplayToggle.IsChecked = true;
        view.EventsPanel.StatisticsToggle.IsChecked = true;
        view.MessageDisplayToggle.IsChecked = true;
        view.UpdateLayout();
        view.DetailsScroll.ScrollToBottom();
        view.UpdateLayout();
        Assert.True(view.DetailsScroll.VerticalOffset > 0);
        Assert.Equal(updatePosition, view.UpdateAction.TranslatePoint(default, view));
        view.ScrollToTop();
        view.UpdateLayout();
        Assert.Equal(0, view.DetailsScroll.VerticalOffset);
    });

    [Fact]
    public Task NarrowAndWideLayoutsKeepOneSetOfControlsAndTheirSelections() => host.RunAsync(() =>
    {
        SettingsView view = Open();
        view.EventsPanel.EventDisplayToggle.IsChecked = true;
        RadioButton tab = (RadioButton)view.EventsPanel.EventGroups.Children[1];
        tab.IsChecked = true;
        view.Changed += () => throw new InvalidOperationException("调整窗口大小不应更改设置");
        ReadOnlySpan<int> widths = [798, 318, 679, 680, 334, 798];
        foreach (int width in widths)
        {
            Layout(view, width, 398);
            if (width >= 680)
            {
                Assert.Same(view.Details, view.DetailsScroll.Content);
                Assert.False(view.Primary.IsAncestorOf(view.Details));
                Assert.True(view.DetailsScroll.ScrollableHeight > 0);
            }
            else
            {
                Assert.Null(view.DetailsScroll.Content);
                Assert.Equal(Visibility.Collapsed, view.DetailsScroll.Visibility);
                AssertOrder(view.Primary, view.Face, view.FontSlider, view.PresetPanel, view.EventsPanel,
                    view.KeyChoice, view.SimpleChinese, view.TranslationAction, view.About);
            }
            Assert.True(view.EventsPanel.EventDisplayToggle.IsChecked);
            Assert.True(tab.IsChecked);
            Assert.True(view.SettingsScroll.ScrollableHeight > 0);
        }
    });

    [Fact]
    public Task ReadingOptionsFollowTheFirstAndLastNonSilentEvent() => host.RunAsync(() =>
    {
        SettingsView view = Open();
        Assert.Equal(Visibility.Collapsed, view.UnreadOptions.Visibility);
        EventSettingRow gift = view.EventsPanel.EventSections.Children.Cast<StackPanel>()
            .SelectMany(group => group.Children.Cast<EventSettingRow>())
            .Single(item => item.Kind == LiveEventKind.Gift);
        gift.Manual.IsChecked = true;
        gift.Manual.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(Visibility.Visible, view.UnreadOptions.Visibility);
        gift.FollowPreset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(Visibility.Collapsed, view.UnreadOptions.Visibility);
    });
}
