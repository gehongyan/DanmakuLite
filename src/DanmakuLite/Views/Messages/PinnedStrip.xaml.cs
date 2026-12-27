using System.ComponentModel;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Views.Messages;

internal partial class PinnedStrip
{
    private const int RowHeight = 40;
    private readonly List<ChatLine> _lines = [];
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
            PinnedScroll.MaxHeight = Math.Clamp(Math.Floor(height * .4) - 30, RowHeight, 180);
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
            // 手动已读开关和仅看未读筛选可能变化，不必重建文本或滚动容器。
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
        int top = (int)(offset / RowHeight);
        ChatLine? anchor = _expanded && offset > 0 && top < _lines.Count ? _lines[top] : null;
        _lines.Clear();
        _lines.AddRange(lines);
        if (_lines.Count < 2)
        {
            _expanded = false;
        }

        CountLabel.Text = $"已置顶 {_lines.Count} 条";
        Visibility = _lines.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (anchor != null && _expanded)
        {
            int next = _lines.IndexOf(anchor);
            if (next >= 0 && next != top)
            {
                offset += (next - top) * RowHeight;
                PinnedScroll.ScrollToVerticalOffset(offset);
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
        if (_expanded && (e.VerticalChange != 0 || e.ViewportHeightChange != 0))
        {
            RefreshRows(e.VerticalOffset, scrolling: true);
        }
    }

    private void RefreshRows(double offset, bool refreshText = false, bool scrolling = false)
    {
        // 固定行高，上下留出未渲染行的高度。多保留两行以覆盖首尾的半行，滚动时复用控件。
        int total = _expanded ? _lines.Count : Math.Min(1, _lines.Count);
        double height = PinnedScroll.ViewportHeight > 0 ? PinnedScroll.ViewportHeight : PinnedScroll.MaxHeight;
        int count = Math.Min(total, (int)Math.Ceiling(height / RowHeight) + 2);
        int first = Math.Clamp((int)(offset / RowHeight) - 1, 0, total - count);
        Thickness margin = new(0, first * RowHeight, 0, (total - first - count) * RowHeight);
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
                PinnedRows.Children.Add(new HeaderedContentControl { Height = RowHeight });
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
        if (e.PropertyName is nameof(ChatViewModel.ShowTime) or nameof(ChatViewModel.ShowNickname) or
            nameof(ChatViewModel.ShowGiftIcon)
            or nameof(ChatViewModel.ShowGiftCount)
            or nameof(ChatViewModel.ShowGiftPrice)
            or
            nameof(ChatViewModel.ShowBlindBox)
            or nameof(ChatViewModel.ShowSuperChatLabel)
            or nameof(ChatViewModel.ShowSuperChatPrice))
        {
            RefreshRows(PinnedScroll.VerticalOffset, refreshText: true);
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
