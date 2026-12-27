using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab.AvaloniaApp;

internal sealed class AvaloniaFeed : FeedWindow<TimelineEntry>
{
    private readonly Window _window;
    private readonly Border _root;
    private readonly ListBox _list;
    private ScrollViewer Scroller => _list.Scroll as ScrollViewer
        ?? throw new InvalidOperationException("缺少 Avalonia 滚动容器。");
    public override string Backend => $"Skia / {_window.ActualTransparencyLevel}";
    public override double Scale => _window.RenderScaling;

    internal AvaloniaFeed(string variant)
    {
        Seed();
        _list = new ListBox
        {
            ItemsSource = Items,
            ItemTemplate = new FuncDataTemplate<TimelineEntry>((_, _) =>
                variant == "draw" ? new DrawnRow() : new ControlRow(), supportsRecycling: true),
            ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel { CacheLength = 0 }),
            // 与 WPF 的 1 DIP 内边框及右侧 5 DIP 滚动条预留对齐。
            Margin = new Thickness(11, 6, 16, 6),
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            FontSize = 14,
            FontFamily = new FontFamily(Scenario.Family),
            Foreground = Brushes.White,
            Background = Brushes.Transparent,
            Styles =
            {
                new Style(s => s.OfType<ListBoxItem>())
                {
                    Setters =
                    {
                        new Setter(TemplatedControl.PaddingProperty, new Thickness(0)),
                        new Setter(Layoutable.MarginProperty, new Thickness(0)),
                        new Setter(Layoutable.MinHeightProperty, 0d),
                        new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch)
                    }
                }
            }
        };
        if (variant is "grayscale" or "subpixel")
        {
            TextOptions.SetTextRenderingMode(_list, variant == "grayscale"
                ? TextRenderingMode.Antialias : TextRenderingMode.SubpixelAntialias);
        }
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Hidden);
        _root = new Border { Background = Brush.Parse(Scenario.Background), Child = _list };
        _window = new Window
        {
            Title = "浮幕 Avalonia 离线实验",
            WindowStartupLocation = WindowStartupLocation.Manual,
            WindowDecorations = WindowDecorations.None,
            ShowActivated = false,
            ShowInTaskbar = false,
            Background = Brushes.Transparent,
            TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
            Width = Scenario.Width,
            Height = Scenario.Height,
            UseLayoutRounding = true,
            Content = _root
        };
        PixelRect bounds = (_window.Screens.Primary ?? throw new InvalidOperationException("缺少主屏幕。")).Bounds;
        _window.Position = new PixelPoint(bounds.Right - 2, bounds.Bottom - 2);
        _window.Show();
    }

    protected override TimelineEntry ConvertItem(TimelineEntry entry) => entry;

    public override async Task LayoutAsync()
    {
        _window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
    }

    public override void Follow() => _list.ScrollIntoView(Items.Count - 1);

    public override void Scroll(double delta) => Scroller.Offset += new Vector(0, delta);

    public override void Resize(int width, int height)
    {
        _window.Width = width;
        _window.Height = height;
    }

    public override ViewState Inspect()
    {
        Control? last = _list.ContainerFromIndex(Items.Count - 1);
        double bottom = last?.TranslatePoint(new Point(0, last.Bounds.Height), _list)?.Y ?? -1;
        double edge = bottom - _list.Bounds.Height;
        bool valid = ReferenceEquals(last?.DataContext, Items[^1]) && Math.Abs(edge) <= 2;
        int count = 0;
        long tail = 0;
        foreach (Control row in _list.GetRealizedContainers())
        {
            count++;
            if (row.DataContext is TimelineEntry entry)
            {
                tail = Math.Max(tail, entry.Sequence);
            }
        }
        return new ViewState(count, valid, Scroller.Offset.Y,
            _list.Bounds.Width, _list.Bounds.Height, edge, tail, DrawnRow.Paints);
    }

    public override void Capture(string path)
    {
        PixelSize size = PixelSize.FromSize(_root.Bounds.Size, Scale);
        using RenderTargetBitmap image = new(size, new Vector(96 * Scale, 96 * Scale));
        image.Render(_root);
        image.Save(path, new PngBitmapEncoderOptions());
    }
}
