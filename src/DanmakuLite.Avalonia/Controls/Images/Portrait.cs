using System.Globalization;

namespace DanmakuLite.Desktop.Controls.Images;

internal sealed class Portrait : Border
{
    private readonly TextBlock _letter = new OverlayText
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        FontWeight = FontWeight.SemiBold
    };
    private readonly Image _avatar = new() { Stretch = Stretch.UniformToFill };
    private readonly ImageCache _cache;
    private ImageHandle? _handle;
    private string? _url;

    static Portrait()
    {
        VerticalAlignmentProperty.OverrideDefaultValue<Portrait>(VerticalAlignment.Center);
        ClipToBoundsProperty.OverrideDefaultValue<Portrait>(true);
    }

    internal Portrait(ImageCache cache, double size)
    {
        _cache = cache;
        Resize(size);
        _letter.Foreground = Brushes.DarkSlateGray;
        Background = Brushes.PaleTurquoise;
        Child = new Panel { Children = { _letter, _avatar } };
        AttachedToVisualTree += (_, _) => Load();
        DetachedFromVisualTree += (_, _) => Unload();
    }

    internal void Resize(double size)
    {
        Width = Height = size;
        CornerRadius = new CornerRadius(size / 2);
        _letter.FontSize = size / 2;
    }

    internal void Set(string name, string? url)
    {
        string trimmed = name.Trim();
        _letter.Text = trimmed.Length == 0 ? "?" : StringInfo.GetNextTextElement(trimmed);
        if (_url != url)
        {
            Unload();
            _url = url;
            Load();
        }
    }

    private void Load()
    {
        if (VisualRoot != null && _handle == null)
        {
            _handle = _cache.Acquire(_url, Refresh, avatar: true);
            Refresh();
        }
    }

    private void Refresh()
    {
        _avatar.Source = _handle?.Bitmap;
        _letter.IsVisible = _avatar.Source == null;
        Background = _avatar.Source == null ? Brushes.PaleTurquoise : Brushes.Transparent;
    }

    private void Unload()
    {
        _avatar.Source = null;
        _handle?.Dispose();
        _handle = null;
    }
}
