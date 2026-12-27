namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class PinnedItem : UserControl
{
    internal PinnedItem(RowHost rows)
    {
        TextBlock text = Ui.Text("", "mint");
        text.Margin = new Thickness(6, 0);
        Button release = Ui.Icon("\uE77A", "取消置顶", () =>
        {
            if (DataContext is ChatLine line)
            {
                rows.Pin(line);
            }
        });
        Border body = new()
        {
            Child = Ui.Row("Auto,*,Auto", Ui.Glyph("\uE718", 13), text, release),
            Padding = new Thickness(7, 0, 1, 0),
            Margin = new Thickness(0, 1),
            CornerRadius = new CornerRadius(6)
        };
        body.Bind(Border.BackgroundProperty, body.GetResourceObservable("AccentPanel"));
        Content = body;
        Ui.AttachMenu(this, () => DataContext is ChatLine line ? rows.Menu(line) : []);
        void Refresh()
        {
            if (DataContext is ChatLine line)
            {
                text.Text = rows.Font.Display.ShowNickname ? $"{line.Nickname}  {line.Text}" : line.TextWithoutNames;
                ToolTip.SetTip(this, text.Text);
            }
        }
        DataContextChanged += (_, _) => Refresh();
        AttachedToVisualTree += (_, _) =>
        {
            rows.Changed += Refresh;
            Refresh();
        };
        DetachedFromVisualTree += (_, _) => rows.Changed -= Refresh;
    }
}
