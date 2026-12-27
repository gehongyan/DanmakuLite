using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using DanmakuLite.Effects;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.Views;

namespace DanmakuLite.Controls;

/// <summary>悬停时加载表情预览，关闭时取消未完成的请求。</summary>
public sealed class EmoticonPreview : ToolTip
{
    private CancellationTokenSource? _loading;
    private FrameworkElement? _owner;

    /// <summary>创建延迟加载的表情预览浮层。</summary>
    public EmoticonPreview()
    {
        Placement = PlacementMode.Top;
        IsHitTestVisible = Focusable = HasDropShadow = false;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(8);
        FontSize = 12;
    }

    /// <inheritdoc/>
    protected override async void OnOpened(RoutedEventArgs e)
    {
        base.OnOpened(e);
        if (PlacementTarget is not FrameworkElement owner)
        {
            return;
        }

        _owner = owner;
        owner.DataContextChanged += OwnerChanged;
        owner.Unloaded += OwnerUnloaded;

        (string? title, string? url) = Source(owner);
        (Brush? background, double opacity, bool highContrast) = Appearance(owner);
        Background = background;
        Foreground = owner.TryFindResource("Ink") as Brush ?? SystemColors.InfoTextBrush;
        TextBlock label = new()
        { Text = title, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        TextContrastEffect.Apply(label, highContrast, opacity, background is SolidColorBrush { Color.R: > 128 });
        StackPanel content = new()
        { MaxWidth = 160, Children = { label } };
        Content = content;

        // ToolTip 单独渲染。只在实际悬停时按原地址读取大图，失败时保留标题。
        using CancellationTokenSource request = _loading = new CancellationTokenSource();
        BitmapSource? bitmap = await CdnThumbnail.GetPreviewAsync(url, request.Token);
        if (_loading != request)
        {
            return;
        }

        _loading = null;
        if (bitmap == null)
        {
            return;
        }

        Image image = new()
        {
            Source = bitmap,
            Stretch = Stretch.Uniform,
            MaxWidth = 160,
            MaxHeight = 160,
            Margin = new Thickness(0, 0, 0, 5),
            Opacity = opacity
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        content.Children.Insert(0, image);
    }

    /// <inheritdoc/>
    protected override void OnClosed(RoutedEventArgs e)
    {
        _loading?.Cancel();
        _loading = null;
        if (_owner != null)
        {
            _owner.DataContextChanged -= OwnerChanged;
            _owner.Unloaded -= OwnerUnloaded;
            _owner = null;
        }
        Content = null;
        base.OnClosed(e);
    }

    private void OwnerChanged(object sender, DependencyPropertyChangedEventArgs e) => IsOpen = false;
    private void OwnerUnloaded(object sender, RoutedEventArgs e) => IsOpen = false;

    internal static (string? Title, string? Url) Source(FrameworkElement owner) => owner switch
    {
        EmoticonImage image => (image.Label, image.Url),
        { DataContext: LiveEmoticon item } => (item.Name, item.Url),
        { DataContext: EmoticonPack pack } => (pack.Title, pack.Cover),
        _ => default
    };

    internal static (Brush Background, double Opacity, bool HighContrast) Appearance(FrameworkElement owner)
    {
        for (DependencyObject? node = owner; node is Visual;
             node = VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node))
        {
            if (node is EmoticonPicker picker)
            {
                return Readable(picker.Frame.Background, picker.ForegroundLayer);
            }

            if (node is MainWindow window)
            {
                return Readable(window.Frame.Background, window.ForegroundLayer);
            }
        }
        return (owner.TryFindResource("Panel") as Brush ?? SystemColors.InfoBrush, 1, false);

        static (Brush, double, bool) Readable(Brush background, UIElement layer)
        {
            TextContrastEffect? contrast = layer.Effect as TextContrastEffect;
            double opacity = Math.Max(EmoticonPicker.MinimumForeground, contrast?.ForegroundOpacity ?? layer.Opacity);
            return (background is SolidColorBrush solid ? EmoticonPicker.ReadableBackground(solid) : background,
                opacity, contrast != null);
        }
    }
}
