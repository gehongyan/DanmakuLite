using DanmakuLite.Views;

namespace DanmakuLite.Themes;

internal static class BackdropPoints
{
    // 只在 UI 线程计算坐标。PointToScreen 把每个显示器的 DIP 换算为物理像素。
    internal static Point[] ForWindow(MainWindow window)
    {
        if (!window.IsLoaded || window.Notice.IsVisible || window.Chat.Composer.EmojiPanel.IsVisible)
        {
            return [];
        }

        ChatView chat = window.Chat;
        ListBox list = chat.IsVisible ? chat.Feed : window.Rooms.Matches;
        if (list.IsVisible && list.IsArrangeValid)
        {
            double reserved = chat.Jump.IsVisible ? chat.Jump.ActualHeight + 10 : 0;
            Point[] points = BetweenRows(list, reserved);
            if (points.Length > 0)
            {
                return Array.ConvertAll(points, list.PointToScreen);
            }
        }

        // 最小模式的字幕与输入框之间、输入框下方均有留白。
        if (chat.Composer.IsVisible && chat.Composer.IsArrangeValid)
        {
            return Array.ConvertAll(AroundComposer(chat.Composer), chat.Composer.PointToScreen);
        }

        return [];
    }

    internal static Point[] AroundComposer(FrameworkElement composer) =>
        Across(composer.ActualWidth, [-composer.Margin.Top / 2, composer.ActualHeight + composer.Margin.Bottom / 2]);

    internal static Point[] BetweenRows(ListBox list, double reserved)
    {
        double height = list.ActualHeight - reserved;
        if (height < 12 || list.ActualWidth < 40)
        {
            return [];
        }

        if (!list.HasItems)
        {
            return Across(list.ActualWidth, [height * 0.2, height * 0.8]);
        }

        // 只访问已实现的容器，避免触发虚拟列表加载或影响滚动。行边界位于模板留白处。
        if (FindItemsHost(list) is not { } host)
        {
            return [];
        }

        SortedSet<double> rows = new();
        foreach (ListBoxItem item in host.Children.OfType<ListBoxItem>())
        {
            if (!item.IsArrangeValid || item.ActualHeight < 1)
            {
                continue;
            }

            double top = item.TranslatePoint(default, list).Y;
            rows.Add(Math.Round(top));
            rows.Add(Math.Round(top + item.ActualHeight));
        }
        rows.RemoveWhere(y => y < 2 || y > height - 2);
        if (rows.Count <= 3)
        {
            return Across(list.ActualWidth, rows);
        }

        double[] candidates = rows.ToArray();
        return Across(list.ActualWidth, [candidates[candidates.Length / 6], candidates[candidates.Length / 2],
            candidates[candidates.Length * 5 / 6]]);
    }

    private static Point[] Across(double width, IEnumerable<double> rows) =>
        rows.SelectMany(y => Enumerable.Range(1, 4).Select(i => new Point(width * i / 5, y))).ToArray();

    private static Panel? FindItemsHost(DependencyObject element)
    {
        if (element is Panel { IsItemsHost: true } panel)
        {
            return panel;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            if (FindItemsHost(VisualTreeHelper.GetChild(element, i)) is { } host)
            {
                return host;
            }
        }

        return null;
    }
}
