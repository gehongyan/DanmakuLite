using Avalonia.Controls.Presenters;

namespace DanmakuLite.Desktop.Controls;

// TextPresenter 自己负责选区、预编辑和光标。这里只在下层复用它最终显示的排版。
internal sealed class InputOutline : Decorator
{
    static InputOutline()
    {
        AffectsRender<InputOutline>(ForegroundContrast.OutlineProperty);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChildProperty)
        {
            if (change.OldValue is TextPresenter old)
            {
                old.PropertyChanged -= TextChanged;
            }
            if (change.NewValue is TextPresenter current)
            {
                current.PropertyChanged += TextChanged;
            }
        }
    }

    private void TextChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (GetValue(ForegroundContrast.OutlineProperty) != null)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (Child is not TextPresenter text || GetValue(ForegroundContrast.OutlineProperty) is not { } outline)
        {
            return;
        }

        double height = text.Bounds.Height - text.TextLayout.Height;
        double offset = height < 0 ? text.VerticalAlignment switch
        {
            VerticalAlignment.Center => height / 2,
            VerticalAlignment.Bottom => height,
            _ => 0
        } : 0;
        outline.Draw(context, text.TextLayout, text.Bounds.TopLeft + new Point(0, offset));
    }
}
