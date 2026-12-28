using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.Views;
using DanmakuLite.Views.Workspace;

namespace RenderLab.WpfApp.Scrolling;

// 复用线上时间线、消息投影、WPF 消息面板和行模板，离线注入确定的消息序列。
internal sealed class ScrollWindow : Window
{
    private readonly FeedProjection _feed = new();
    private readonly MessagePane _pane;
    private readonly PaneFeed[] _panes;
    private readonly AppSettings _settings = new() { ShowGiftIcon = false };
    private int _next;

    internal ScrollWindow()
    {
        ChatView view = new();
        ChatViewModel model = (ChatViewModel)view.DataContext;
        model.ApplyDisplay(_settings, false);
        _pane = new MessagePane(FeedGroup.Messages, model, view.PaneHost.Templates, () => { });
        _panes = [_pane.Messages];
        _pane.Content.Margin = new Thickness(10, 5, 10, 5);
        Title = "浮幕 WPF 滚动回放";
        WindowStyle = WindowStyle.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        ShowActivated = false;
        AllowsTransparency = true;
        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Scenario.Background));
        Left = SystemParameters.PrimaryScreenWidth - 1;
        Top = SystemParameters.PrimaryScreenHeight - 1;
        Width = Scenario.Width;
        Height = Scenario.Height;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        FontFamily = (FontFamily)FindResource("UiFontFamily");
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        Content = _pane.Content;
    }

    internal void Reset(LiveMessage[] messages)
    {
        _next = 0;
        _pane.Clear();
        _feed.Attach(new MessageTimeline(Scenario.Capacity), 0);
        _feed.Subscriptions.Apply(_settings, _feed.Timeline);
        Append(messages, Scenario.Capacity, false);
    }

    internal void Append(LiveMessage[] messages, int count, bool enabled)
    {
        for (int i = 0; i < count; i++)
        {
            _feed.Timeline.Accept(messages[_next++]);
        }
        _feed.Refresh(_panes, split: false, preview: null, displaying: true);
        // 直接传入开关，远程会话也能实际执行动画。保留面板的所有限流判断。
        _pane.Update(null, null, onlyUnread: false, animate: enabled);
        UpdateLayout();
    }

    internal (bool Animated, bool AtEnd, bool Gap, int Rows) Inspect()
    {
        ListBox list = _pane.Feed;
        if (list.Items.Count != Scenario.Capacity || list.Items[^1] is not ChatLine line
            || line.Sequence != _next
            || list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) is not ListBoxItem last
            || !ReferenceEquals(line, last.DataContext)
            || VisualTreeHelper.GetParent(last) is not MessageStackPanel panel)
        {
            throw new InvalidOperationException($"回放未显示末行，预期序号 {_next}，实际 {list.Items.Count} 行。");
        }

        double shift = panel.RenderTransform.Value.OffsetY;
        double edge = last.TranslatePoint(new Point(0, last.ActualHeight), list).Y - shift;
        int count = VisualTreeHelper.GetChildrenCount(panel);
        double top = double.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(panel, i) is ListBoxItem { IsVisible: true } row)
            {
                double y = row.TranslatePoint(default, list).Y;
                if (y + row.ActualHeight > 0)
                {
                    top = Math.Min(top, y);
                }
            }
        }
        return (shift > 0, Math.Abs(edge - list.ActualHeight) <= 2, top > 2, count);
    }
}
