namespace DanmakuLite.Controls;

// 作为标题栏 DockPanel 的最后一项，按头像、主播名和快捷按钮之外的实际剩余宽度决定是否显示。
internal sealed class RoomDetails : Grid
{
    internal TextBlock Title { get; } = new() { FontSize = 13, FontWeight = FontWeights.Medium };
    internal TextBlock Area { get; } = new() { FontSize = 11, Margin = new Thickness(0, 1, 0, 0) };
    private readonly Border _body = new()
    {
        BorderThickness = new Thickness(1, 0, 0, 0),
        Padding = new Thickness(10, 0, 6, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Visibility = Visibility.Collapsed
    };
    private string _summary = "";

    public RoomDetails()
    {
        Title.TextTrimming = Area.TextTrimming = TextTrimming.CharacterEllipsis;
        Title.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        Area.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        _body.SetResourceReference(Border.BorderBrushProperty, "Line");
        _body.Child = new StackPanel { Children = { Title, Area } };
        Children.Add(_body);
        SizeChanged += (_, _) => UpdateVisibility();
    }

    internal void SetRoom(Room? room)
    {
        Title.Text = room?.Title.ReplaceLineEndings(" ").Trim() ?? "";
        Area.Text = room?.Area.ReplaceLineEndings(" ").Trim() ?? "";
        Title.Visibility = Title.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Area.Visibility = Area.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _summary = room == null ? "" : string.Join("\n", new[] { $"{room.Name} · {room.RoomId}", Title.Text, Area.Text }
            .Where(line => line.Length != 0));
        _body.ToolTip = Hint();
        UpdateVisibility();
    }

    private void UpdateVisibility() =>
        _body.Visibility = ActualWidth >= 108 && (Title.Text.Length != 0 || Area.Text.Length != 0)
            ? Visibility.Visible : Visibility.Collapsed;

    internal TextBlock Hint(string action = "") => new()
    {
        Text = _summary.Length == 0 ? action : action.Length == 0 ? _summary : $"{_summary}\n{action}",
        MaxWidth = 320,
        TextWrapping = TextWrapping.Wrap
    };
}
