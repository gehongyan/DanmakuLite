using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DanmakuLite.Desktop.Controls;

internal sealed class TranslationCredit : Border
{
    private static readonly Lazy<Bitmap> Logo = new(Load);

    internal TranslationCredit()
    {
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Center;
        Background = Brushes.White;
        Padding = new Thickness(3, 1);
        CornerRadius = new CornerRadius(2);
        Ui.Hint(this, "Powered by Google Translate");
    }

    internal void Show(bool visible)
    {
        if (visible)
        {
            Child ??= new Image { Source = Logo.Value, Height = 12, Stretch = Stretch.Uniform };
        }
        IsVisible = visible;
    }

    private static Bitmap Load()
    {
        const string path = "avares://DanmakuLite.Avalonia/Assets/GoogleTranslateShort.png";
        using Stream stream = AssetLoader.Open(new Uri(path));
        return new Bitmap(stream);
    }
}
