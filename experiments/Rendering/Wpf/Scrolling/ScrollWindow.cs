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
    private readonly MessagePane[] _columns;
    private readonly PaneFeed[] _panes;
    private readonly AppSettings _settings = new() { ShowGiftIcon = false };
    private int _next;

    internal int PaneCount => _columns.Length;

    internal ScrollWindow(bool split)
    {
        ChatView view = new();
        ChatViewModel model = (ChatViewModel)view.DataContext;
        model.ApplyDisplay(_settings, false);
        FeedGroup[] groups = split ? [FeedGroup.Chat, FeedGroup.Gift, FeedGroup.SuperChat] : [FeedGroup.Messages];
        _columns = groups.Select(group => new MessagePane(group, model, view.PaneHost.Templates, () => { })).ToArray();
        _panes = _columns.Select(p => p.Messages).ToArray();
        Grid columns = new();
        foreach (var pane in _columns)
        {
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(pane.Content, columns.Children.Count);
            pane.Content.Margin = new Thickness(10, 5, 10, 5);
            columns.Children.Add(pane.Content);
        }
        Title = "浮幕 WPF 滚动回放";
        WindowStyle = WindowStyle.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        ShowActivated = false;
        AllowsTransparency = true;
        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Scenario.Background));
        Left = SystemParameters.PrimaryScreenWidth - 1;
        Top = SystemParameters.PrimaryScreenHeight - 1;
        Width = Scenario.Width * PaneCount;
        Height = Scenario.Height;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        FontFamily = (FontFamily)FindResource("UiFontFamily");
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        Content = columns;
    }

    internal void Reset(LiveMessage[] messages)
    {
        _next = 0;
        foreach (var pane in _columns)
        {
            pane.Clear();
        }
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
        _feed.Refresh(_panes, split: PaneCount > 1, preview: null, displaying: true);
        // 直接传入开关，远程会话也能实际执行动画。保留面板的所有限流判断。
        foreach (var pane in _columns)
        {
            pane.Update(null, null, onlyUnread: false, animate: enabled);
        }
        UpdateLayout();
    }

    internal (bool Animated, bool AtEnd, bool Gap, int Rows) Inspect(
        int[]? paneAnimations = null, List<ScrollAnomaly>? anomalies = null)
    {
        int items = 0, rows = 0;
        long latest = 0;
        bool animated = false, atEnd = true, gap = false;
        for (int i = 0; i < PaneCount; i++)
        {
            ListBox list = _columns[i].Feed;
            if (list.Items.Count == 0 || list.Items[^1] is not ChatLine line
                || !ReferenceEquals(line, _panes[i].Snapshot[^1])
                || list.ItemContainerGenerator.ContainerFromIndex(list.Items.Count - 1) is not ListBoxItem last
                || !ReferenceEquals(line, last.DataContext)
                || VisualTreeHelper.GetParent(last) is not MessageStackPanel panel)
            {
                throw new InvalidOperationException($"第 {i + 1} 栏未显示末行，回放序号 {_next}。");
            }
            items += list.Items.Count;
            latest = Math.Max(latest, line.Sequence);
            double shift = panel.RenderTransform.Value.OffsetY;
            if (shift > 0)
            {
                animated = true;
                if (paneAnimations != null)
                {
                    paneAnimations[i]++;
                }
            }
            double edge = last.TranslatePoint(new Point(0, last.ActualHeight), list).Y - shift;
            double deviation = edge - list.ActualHeight;
            bool aligned = Math.Abs(deviation) <= 2;
            int count = VisualTreeHelper.GetChildrenCount(panel);
            rows += count;
            bool hasGap = HasGap(list, panel, count);
            atEnd &= aligned;
            gap |= hasGap;
            if (!aligned || hasGap)
            {
                double remaining = panel.ExtentHeight - panel.ViewportHeight - panel.VerticalOffset;
                anomalies?.Add(new ScrollAnomaly(_next, i, shift, deviation, remaining, hasGap));
            }
        }
        if (items != Scenario.Capacity || latest != _next)
        {
            throw new InvalidOperationException($"期望末行 {_next}，实际 {latest}，共 {items} 行。");
        }
        return (animated, atEnd, gap, rows);
    }

    private static bool HasGap(ListBox list, MessageStackPanel panel, int count)
    {
        double bottom = 0;
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(panel, i) is ListBoxItem { IsVisible: true } row)
            {
                double y = row.TranslatePoint(default, list).Y;
                if (y > bottom + 2)
                {
                    return true;
                }
                bottom = Math.Max(bottom, y + row.ActualHeight);
                if (bottom >= list.ActualHeight - 2)
                {
                    return false;
                }
            }
        }
        return true;
    }
}
