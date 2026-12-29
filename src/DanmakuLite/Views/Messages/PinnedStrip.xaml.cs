using System.ComponentModel;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Views.Messages;

internal partial class PinnedStrip
{
    private const int MinimumRowHeight = 40;
    private readonly List<ChatLine> _lines = [];
    private readonly Dictionary<ChatLine, double> _heights = [];
    private bool _expanded;

    public static readonly DependencyProperty OptionsProperty = DependencyProperty.Register(
        nameof(Options), typeof(ChatViewModel), typeof(PinnedStrip));

    public ChatViewModel? Options
    {
        get => (ChatViewModel?)GetValue(OptionsProperty);
        private set => SetValue(OptionsProperty, value);
    }

    internal event Action<ChatLine>? UnpinRequested;
    internal event Action<ChatLine>? ReadRequested;

    public PinnedStrip() => InitializeComponent();

    internal void SetAvailableHeight(double height)
    {
        if (height > 0)
        {
            PinnedScroll.MaxHeight = Math.Clamp(Math.Floor(height * .4) - 30, MinimumRowHeight, 180);
        }
    }

    internal void Update(IReadOnlyList<ChatLine> lines, ChatViewModel model)
    {
        ChatViewModel? previous = Options;
        bool modelChanged = !ReferenceEquals(previous, model);
        if (modelChanged)
        {
            if (previous != null)
            {
                PropertyChangedEventManager.RemoveHandler(previous, ModelChanged, "");
            }

            Options = model;
            PropertyChangedEventManager.AddHandler(model, ModelChanged, "");
        }
        bool changed = lines.Count != _lines.Count;
        for (int i = 0; !changed && i < lines.Count; i++)
        {
            changed = !ReferenceEquals(lines[i], _lines[i]);
        }

        if (!changed && !modelChanged)
        {
            // 手动已读开关可能变化，不必重建文本或滚动容器。
            foreach (HeaderedContentControl row in PinnedRows.Children)
            {
                if (row.DataContext is ChatLine line && (bool)row.Tag != line.CanMarkRead)
                {
                    row.Tag = line.CanMarkRead;
                }
            }

            return;
        }

        double offset = PinnedScroll.VerticalOffset;
        RememberHeights();
        int top = RowAt(offset);
        ChatLine? anchor = _expanded && offset > 0 && top < _lines.Count ? _lines[top] : null;
        bool newPreview = !ReferenceEquals(_lines.FirstOrDefault(), lines.FirstOrDefault());
        double withinRow = offset - HeightOf(0, top);
        if (modelChanged)
        {
            _heights.Clear();
        }
        else
        {
            foreach (ChatLine removed in _heights.Keys.Where(line => !lines.Contains(line)).ToArray())
            {
                _heights.Remove(removed);
            }
        }
        _lines.Clear();
        _lines.AddRange(lines);
        if (_lines.Count < 2)
        {
            _expanded = false;
        }

        CountLabel.Text = $"已置顶 {_lines.Count} 条";
        Visibility = _lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (!_expanded && newPreview && offset > 0)
        {
            PinnedScroll.ScrollToTop();
        }
        if (anchor != null && _expanded)
        {
            int next = _lines.IndexOf(anchor);
            if (next >= 0)
            {
                double target = HeightOf(0, next) + withinRow;
                if (target != offset)
                {
                    offset = target;
                    PinnedScroll.ScrollToVerticalOffset(offset);
                }
            }
        }
        RefreshRows(offset, modelChanged);
    }

    private void ExpandClick(object sender, RoutedEventArgs e)
    {
        if (_lines.Count < 2)
        {
            return;
        }

        _expanded = !_expanded;
        RefreshRows(0);
        PinnedScroll.ScrollToTop();
    }

    private void PinnedScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ViewportWidthChange != 0)
        {
            ReflowRows(refreshText: false);
            return;
        }
        RememberHeights();
        if (_expanded && (e.VerticalChange != 0 || e.ViewportHeightChange != 0))
        {
            RefreshRows(e.VerticalOffset, scrolling: true);
        }
    }

    // 换行数变化时按首条可见记录重新定位，避免旧的像素偏移落到另一条消息上。
    private void ReflowRows(bool refreshText)
    {
        double offset = PinnedScroll.VerticalOffset;
        int top = _expanded ? RowAt(offset) : 0;
        double progress = top < _lines.Count ? (offset - HeightOf(0, top)) / RowHeight(top) : 0;
        _heights.Clear();
        if (!refreshText)
        {
            RememberHeights();
        }

        double target = top < _lines.Count ? HeightOf(0, top) + progress * RowHeight(top) : 0;
        if (target != offset)
        {
            PinnedScroll.ScrollToVerticalOffset(target);
        }
        RefreshRows(target, refreshText);
    }

    // 只测量可见区域附近的行。滚出视口后保留已知高度，未见过的行按最小高度占位。
    private void RememberHeights()
    {
        foreach (HeaderedContentControl row in PinnedRows.Children)
        {
            if (row.DataContext is ChatLine line && row.IsArrangeValid)
            {
                if (row.ActualHeight > MinimumRowHeight)
                {
                    _heights[line] = row.ActualHeight;
                }
                else
                {
                    _heights.Remove(line);
                }
            }
        }
    }

    private double RowHeight(int index) => _heights.GetValueOrDefault(_lines[index], MinimumRowHeight);

    private double HeightOf(int first, int end)
    {
        double height = 0;
        for (int i = first; i < end; i++)
        {
            height += RowHeight(i);
        }
        return height;
    }

    private int RowAt(double offset)
    {
        double bottom = 0;
        for (int i = 0; i < _lines.Count; i++)
        {
            bottom += RowHeight(i);
            if (offset < bottom)
            {
                return i;
            }
        }
        return _lines.Count;
    }

    private void RefreshRows(double offset, bool refreshText = false, bool scrolling = false)
    {
        // 多保留两行以覆盖首尾的半行，滚动时复用控件。
        int total = _expanded ? _lines.Count : Math.Min(1, _lines.Count);
        double height = PinnedScroll.ViewportHeight > 0 ? PinnedScroll.ViewportHeight : PinnedScroll.MaxHeight;
        int count = Math.Min(total, (int)Math.Ceiling(height / MinimumRowHeight) + 2);
        int first = _expanded ? Math.Clamp(RowAt(offset) - 1, 0, total - count) : 0;
        Thickness margin = new(0, HeightOf(0, first), 0, HeightOf(first + count, total));
        if (scrolling && margin == PinnedRows.Margin && count == PinnedRows.Children.Count)
        {
            return;
        }

        PinnedRows.Margin = margin;
        ExpandLabel.Text = _expanded ? "收起" : "展开";
        ExpandLabel.Visibility = _lines.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ExpandButton.IsHitTestVisible = _lines.Count > 1;
        while (PinnedRows.Children.Count > count)
        {
            int last = PinnedRows.Children.Count - 1;
            HeaderedContentControl row = (HeaderedContentControl)PinnedRows.Children[last];
            PropertyChangedEventManager.RemoveHandler(
                (ChatLine)row.DataContext,
                TranslationChanged,
                nameof(ChatLine.Translation));
            PinnedRows.Children.RemoveAt(last);
        }
        for (int i = 0; i < count; i++)
        {
            ChatLine line = _lines[first + i];
            if (i == PinnedRows.Children.Count)
            {
                PinnedRows.Children.Add(new HeaderedContentControl { MinHeight = MinimumRowHeight });
            }

            HeaderedContentControl row = (HeaderedContentControl)PinnedRows.Children[i];
            row.Tag = line.CanMarkRead;
            if (!ReferenceEquals(row.DataContext, line))
            {
                if (row.DataContext is ChatLine previous)
                {
                    PropertyChangedEventManager.RemoveHandler(
                        previous,
                        TranslationChanged,
                        nameof(ChatLine.Translation));
                }

                row.DataContext = line;
                PropertyChangedEventManager.AddHandler(line, TranslationChanged, nameof(ChatLine.Translation));
                UpdateText(row, line);
            }
            else if (refreshText)
            {
                UpdateText(row, line);
            }
        }
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ChatViewModel.ShowTime) or nameof(ChatViewModel.ShowNickname)
            or nameof(ChatViewModel.ShowGiftIcon)
            or nameof(ChatViewModel.ShowGiftCount)
            or nameof(ChatViewModel.ShowGiftPrice)
            or nameof(ChatViewModel.ShowBlindBox)
            or nameof(ChatViewModel.ShowSuperChatLabel)
            or nameof(ChatViewModel.ShowSuperChatPrice))
        {
            ReflowRows(refreshText: true);
        }
    }

    private void TranslationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ChatLine line)
        {
            return;
        }

        foreach (HeaderedContentControl row in PinnedRows.Children)
        {
            if (row.DataContext == line)
            {
                UpdateText(row, line);
            }
        }
    }

    private void UpdateText(HeaderedContentControl row, ChatLine line)
    {
        if (Options is not { } model)
        {
            return;
        }

        List<string> heading = [];
        if (line.IsAnchor)
        {
            heading.Add("主播");
        }

        string body = model.ShowNickname ? line.Text : line.TextWithoutNames;
        switch (line.Kind)
        {
            case MessageKind.Gift:
                if (model.ShowGiftIcon)
                {
                    heading.Add(line.GiftIconUrl == null ? "🎁 礼物" : "礼物");
                }

                if (model.ShowGiftCount)
                {
                    heading.Add(line.Count);
                }

                if (model.ShowGiftPrice && line.GiftPrice != null)
                {
                    heading.Add(line.GiftPrice);
                }

                if (model.ShowBlindBox && line.BoxSource != null)
                {
                    body += $" · {line.BoxSource}";
                    if (model.ShowGiftPrice && line.BoxPrice != null)
                    {
                        body += $" {line.BoxPrice}";
                    }
                }
                break;
            case MessageKind.SuperChat:
                if (model.ShowSuperChatLabel)
                {
                    heading.Add("SC");
                }

                if (model.ShowSuperChatPrice)
                {
                    heading.Add(line.Price);
                }

                break;
            case MessageKind.Interaction:
                heading.Add(line.EventLabel);
                if (line.IsEntrance && (!model.ShowNickname || line.Nickname.Length == 0))
                {
                    body = line.IsAnchor ? "进入了直播间" : "有观众进入了直播间";
                }

                break;
            case MessageKind.Chat:
                if (line.Event == LiveEventKind.Mirror)
                {
                    heading.Add("跨房");
                }

                if (line.Translation != null && (model.ShowNickname || line.Text == line.TextWithoutNames))
                {
                    body = line.ShowOriginal ? $"{body}\n{line.Translation}" : line.Translation;
                }

                break;
        }
        if (model.ShowTime)
        {
            heading.Add(line.Time.TrimEnd());
        }

        if (model.ShowNickname && line.Nickname.Length > 0)
        {
            heading.Add(line.Nickname);
        }

        string title = string.Join("  ", heading);
        row.Header = title.ReplaceLineEndings(" ");
        row.Content = body.ReplaceLineEndings(" ");
        row.ToolTip ??= new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
        ((TextBlock)row.ToolTip).Text = title.Length == 0 ? body : $"{title}\n{body}";
    }

    private void UnpinClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatLine line })
        {
            UnpinRequested?.Invoke(line);
        }
    }

    private void ReadClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatLine { CanMarkRead: true } line })
        {
            ReadRequested?.Invoke(line);
        }
    }
}
