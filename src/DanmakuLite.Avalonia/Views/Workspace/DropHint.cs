namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class DropHint : Border
{
    private readonly TextBlock _label = Ui.Text("", null, true);

    static DropHint()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<DropHint>(false);
        CornerRadiusProperty.OverrideDefaultValue<DropHint>(new CornerRadius(9));
        BorderThicknessProperty.OverrideDefaultValue<DropHint>(new Thickness(1));
    }

    internal DropHint()
    {
        IsVisible = false;
        _label.FontSize = 13;
        _label.Bind(TextBlock.ForegroundProperty, _label.GetResourceObservable("OnMint"));
        Border badge = new()
        {
            Child = _label,
            Padding = new Thickness(10, 5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(6)
        };
        badge.Bind(BackgroundProperty, badge.GetResourceObservable("Mint"));
        Child = badge;
        Bind(BackgroundProperty, this.GetResourceObservable("AccentPanel"));
        Bind(BorderBrushProperty, this.GetResourceObservable("Mint"));
    }

    internal void Show(DockPosition position, Size bounds, string label)
    {
        _label.Text = label;
        Margin = position switch
        {
            DockPosition.Left => new Thickness(3, 3, bounds.Width / 2, 3),
            DockPosition.Right => new Thickness(bounds.Width / 2, 3, 3, 3),
            DockPosition.Top => new Thickness(3, 3, 3, bounds.Height / 2),
            DockPosition.Bottom => new Thickness(3, bounds.Height / 2, 3, 3),
            _ => new Thickness(3)
        };
        IsVisible = true;
    }
}
