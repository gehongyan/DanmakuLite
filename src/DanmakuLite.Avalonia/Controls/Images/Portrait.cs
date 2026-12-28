using System.Globalization;

namespace DanmakuLite.Desktop.Controls.Images;

internal sealed class Portrait : Border
{
    private readonly TextBlock _letter = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        FontWeight = FontWeight.SemiBold
    };
    private readonly Image _avatar = new() { Stretch = Stretch.UniformToFill };
    private readonly ImageCache _cache;
    private ImageHandle? _handle;
    private string? _url;

    internal Portrait(ImageCache cache, double size)
    {
        _cache = cache;
        Width = Height = size;
        VerticalAlignment = VerticalAlignment.Center;
        CornerRadius = new CornerRadius(size / 2);
        ClipToBounds = true;
        _letter.FontSize = size * 0.46;
        _letter.Classes.Add("mint");
        Bind(BackgroundProperty, this.GetResourceObservable("AccentPanel"));
        Child = new Panel { Children = { _letter, _avatar } };
        AttachedToVisualTree += (_, _) => Load();
        DetachedFromVisualTree += (_, _) => Unload();
    }

    internal void Set(string name, string? url)
    {
        _letter.Text = string.IsNullOrEmpty(name) ? "浮" : StringInfo.GetNextTextElement(name);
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
    }

    private void Unload()
    {
        _avatar.Source = null;
        _handle?.Dispose();
        _handle = null;
    }
}
