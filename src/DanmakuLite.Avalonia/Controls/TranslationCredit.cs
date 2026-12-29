using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DanmakuLite.Desktop.Controls;

internal sealed class TranslationCredit : Border
{
    private static readonly Lazy<Bitmap> Logo = new(() => Load("GoogleTranslateShort"));
    private static readonly Lazy<Bitmap> FullLogo = new(() => Load("GoogleTranslate"));

    static TranslationCredit()
    {
        HorizontalAlignmentProperty.OverrideDefaultValue<TranslationCredit>(HorizontalAlignment.Right);
        VerticalAlignmentProperty.OverrideDefaultValue<TranslationCredit>(VerticalAlignment.Center);
        BackgroundProperty.OverrideDefaultValue<TranslationCredit>(Brushes.White);
        PaddingProperty.OverrideDefaultValue<TranslationCredit>(new Thickness(3, 1));
        CornerRadiusProperty.OverrideDefaultValue<TranslationCredit>(new CornerRadius(2));
    }

    internal TranslationCredit()
    {
        IsVisible = false;
        Ui.Hint(this, "Powered by Google Translate");
    }

    internal void Show(bool visible, bool full = false)
    {
        if (visible)
        {
            Child ??= new Image
            {
                Source = full ? FullLogo.Value : Logo.Value,
                Height = full ? 16 : 12,
                Stretch = Stretch.Uniform
            };
        }
        IsVisible = visible;
    }

    private static Bitmap Load(string name)
    {
        string path = $"avares://DanmakuLite.Avalonia/Assets/{name}.png";
        using Stream stream = AssetLoader.Open(new Uri(path));
        return new Bitmap(stream);
    }
}
