using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class EmojiImage : UserControl
{
    private ImageHandle? _handle;

    internal EmojiImage(ImageCache images, LiveEmoticon item)
    {
        TextBlock label = Ui.Text(item.Name, "subtle", true);
        label.MaxLines = 2;
        label.TextAlignment = TextAlignment.Center;
        Image image = new() { Width = 42, Height = 42, Stretch = Stretch.Uniform };
        Content = new Panel { Children = { image, label } };
        void Update()
        {
            image.Source = _handle?.Bitmap;
            label.IsVisible = image.Source == null;
        }
        AttachedToVisualTree += (_, _) =>
        {
            _handle = images.Acquire(item.Url, Update);
            Update();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            image.Source = null;
            _handle?.Dispose();
            _handle = null;
        };
    }
}
