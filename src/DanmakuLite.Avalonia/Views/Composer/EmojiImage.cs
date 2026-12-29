using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Views.Composer;

/// <summary>缩略图随虚拟化行回收，只有打开预览时才获取较大的图片。</summary>
internal sealed class EmojiImage : UserControl
{
    private ImageHandle? _handle;

    internal EmojiImage(ImageCache images, string label, string? url, bool preview = false)
    {
        TextBlock text = Ui.Text(label, null, true);
        text.TextAlignment = TextAlignment.Center;
        text.FontSize = 12;
        Image image = new() { Stretch = Stretch.Uniform };
        if (preview)
        {
            image.MaxWidth = image.MaxHeight = 160;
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
            _handle = images.Acquire(url, Update, preview);
            Update();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            image.Source = null;
            _handle?.Dispose();
            _handle = null;
        };
    }

    internal static void Preview(Button button, ImageCache images, string label, string? url)
    {
        AutomationProperties.SetName(button, label);
        ToolTip.SetPlacement(button, PlacementMode.Top);
        ToolTip.SetTip(button, new ToolTip
        {
            Padding = new Thickness(8),
            BorderThickness = default,
            Content = new EmojiImage(images, label, url, preview: true) { MaxWidth = 160 }
        });
    }
}
