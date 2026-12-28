using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Themes;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class SettingsLayoutTests(WpfTestHost host)
{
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
    public Task SmoothScrollingStaysInAppearanceAndUpdatesBothModes() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        SettingsView view = new();
        view.Open(settings, null, true);
        Assert.True(view.SmoothScrolling.IsChecked);
        foreach (int width in new[] { 798, 680, 360, 340, 336, 288, 798 })
        {
            Layout(view, width, 769);
            Assert.True(view.Primary.IsAncestorOf(view.SmoothScrolling));
            Rect bounds = view.SmoothScrolling.TransformToAncestor(view.Primary)
                .TransformBounds(new Rect(view.SmoothScrolling.RenderSize));
            Rect contrast = view.HighContrast.TransformToAncestor(view.Primary)
                .TransformBounds(new Rect(view.HighContrast.RenderSize));
            Assert.False(bounds.IntersectsWith(contrast));
            Assert.InRange(bounds.Right, bounds.Width, view.Primary.ActualWidth + 1);
            if (width < 360)
            {
                Assert.InRange(Math.Abs(bounds.Left), 0, 1);
                Assert.InRange(Math.Abs(bounds.Right - contrast.Right), 0, 1);
            }
            Assert.True(bounds.Bottom <= view.KeyChoice.TranslatePoint(default, view.Primary).Y + 1);
        }

        view.SmoothScrolling.IsChecked = false;
        view.SmoothScrolling.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(settings.SmoothScrolling);
        settings.SwitchPreset("主播");
        view.LoadPreset(settings);
        Assert.False(view.SmoothScrolling.IsChecked);
        view.Open(new AppSettings(), null, true);
        Assert.True(view.SmoothScrolling.IsChecked);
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
