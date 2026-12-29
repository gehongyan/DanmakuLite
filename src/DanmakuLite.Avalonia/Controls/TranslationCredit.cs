using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DanmakuLite.Desktop.Controls;

internal sealed class TranslationCredit : Border
{
    private static readonly Lazy<Bitmap> Logo = new(Load);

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
