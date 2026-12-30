using Avalonia.Automation;
using Avalonia.Media.Imaging;

namespace DanmakuLite.Desktop.Controls.Images;

/// <summary>缩略图随虚拟化行回收，只有打开预览时才获取较大的图片。</summary>
internal sealed class EmojiImage : UserControl
{
    internal const int ShowDelay = 1000;
    internal const int BetweenShowDelay = 100;

    private IImageHandle? _handle;

    internal EmojiImage(ImageCache images, string label, string? url, bool preview = false,
        string? animation = null)
    {
        TextBlock text = Ui.Text(label, null, true);
        text.TextAlignment = TextAlignment.Center;
        text.FontSize = 12;
        Image image = new() { Stretch = Stretch.Uniform };
        if (preview)
        {
            image.MaxWidth = image.MaxHeight = 160;
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            Content = Ui.Stack(5, image, text);
        }
        else
        {
            text.MaxLines = 2;
            Content = new Panel { Children = { image, text } };
        }

        void Update()
        {
            image.Source = _handle?.Bitmap;
            image.IsVisible = image.Source != null;
            text.IsVisible = preview || !image.IsVisible;
        }

        AttachedToVisualTree += (_, _) =>
        {
            _handle = images.AcquireInline(url, Update, this, animation, preview);
            Update();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            image.Source = null;
            _handle?.Dispose();
            _handle = null;
        };
    }

    internal static void Preview(Control target, ImageCache images, string label, string? url)
    {
        AutomationProperties.SetName(target, label);
        ToolTip.SetPlacement(target, PlacementMode.TopEdgeAlignedLeft);
        ToolTip.SetVerticalOffset(target, 0);
        ToolTip.SetShowDelay(target, ShowDelay);
        ToolTip.SetBetweenShowDelay(target, BetweenShowDelay);
        ToolTip.SetTip(target, label);
        ToolTip.AddToolTipOpeningHandler(target, (_, _) =>
        {
            if (ToolTip.GetTip(target) is not ToolTip)
            {
                ToolTip.SetTip(target, CreatePreview(images, label, url));
            }
        });
    }

    internal static ToolTip CreatePreview(ImageCache images, string label, string? url) => new()
    {
        IsHitTestVisible = false,
        Focusable = false,
        Padding = new Thickness(8),
        BorderThickness = default,
        Content = new EmojiImage(images, label, url, preview: true) { MaxWidth = 160 }
    };
}
