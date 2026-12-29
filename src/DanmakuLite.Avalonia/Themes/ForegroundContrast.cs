using Avalonia.Controls.Templates;
using Avalonia.Media.Immutable;

namespace DanmakuLite.Desktop.Themes;

internal sealed class ForegroundContrast : Decorator
{
    internal static readonly AttachedProperty<TextOutline?> OutlineProperty =
        AvaloniaProperty.RegisterAttached<ForegroundContrast, Visual, TextOutline?>("Outline", inherits: true);

    private TopLevel? _window;
    private bool _enabled;
    private bool _light;

    internal ForegroundContrast(Control body)
    {
        DataTemplates.Add(new FuncDataTemplate<string>((text, _) => new OverlayText { Text = text }));
        Child = body;
    }

    internal void Apply(AppSettings settings, bool enabled = true)
    {
        _enabled = enabled && settings.HighContrast;
        _light = Palette.Current.Light;
        UpdateOutline();
        // 高对比模式先合并文字和描边，再一起应用前景透明度。普通模式无需中间图层。
        double opacity = enabled ? settings.ForegroundOpacity / 100d : 1;
        Opacity = _enabled ? 1 : opacity;
        if (!_enabled || opacity >= 1)
        {
            OpacityMask = null;
        }
        else if (OpacityMask?.Opacity != opacity)
        {
            OpacityMask = new ImmutableSolidColorBrush(Colors.White, opacity);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        if (_window != null)
        {
            _window.ScalingChanged += ScalingChanged;
        }
        UpdateOutline();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_window != null)
        {
            _window.ScalingChanged -= ScalingChanged;
            _window = null;
        }
        base.OnDetachedFromVisualTree(e);
    }

    private void ScalingChanged(object? sender, EventArgs e) => UpdateOutline();

    private void UpdateOutline()
    {
        double scale = _window?.RenderScaling ?? 1;
        if (!_enabled)
        {
            ClearValue(OutlineProperty);
        }
        else if (GetValue(OutlineProperty) is not { } outline || outline.Light != _light || outline.Scale != scale)
        {
            SetValue(OutlineProperty, new TextOutline(_light, scale));
        }
    }
}
