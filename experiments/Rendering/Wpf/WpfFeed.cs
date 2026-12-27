using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models.Layout;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.Views;

namespace RenderLab.WpfApp;

internal sealed class WpfFeed : FeedWindow<ChatLine>
{
    private readonly Window _window;
    private readonly Border _root;
    private readonly MessageListBox _list = new(new PaneFeed(FeedGroup.Messages));
    private IScrollInfo? _panel;
    public override string Backend => $"WPF Tier {RenderCapability.Tier >> 16}";
    public override double Scale => VisualTreeHelper.GetDpi(_list).DpiScaleX;

    internal WpfFeed(string variant)
    {
        // 两条路径共用现有浮幕的虚拟列表、样式与视图模型，只有行模板不同。
        ChatView view = new();
        ChatViewModel model = (ChatViewModel)view.DataContext;
        model.ShowWealthLevel = true;
        model.ShowGiftIcon = false;
        _list.DataContext = model;
        _list.FontSize = 14;
        _list.FontFamily = new FontFamily(Scenario.Family);
        _list.Margin = new Thickness(10, 5, 10, 5);
        if (variant.StartsWith("reuse-", StringComparison.Ordinal))
        {
            _list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(FeedPanel)));
            variant = variant["reuse-".Length..];
        }
        if (variant == "draw")
        {
            Uri uri = new("/DanmakuLite.RenderLab.Wpf;component/DrawnTemplate.xaml", UriKind.Relative);
            _list.ItemTemplate = (DataTemplate)Application.LoadComponent(uri);
        }
        else
        {
            _list.ItemTemplateSelector = view.PaneHost.Templates;
        }
        Seed();
        _list.ItemsSource = Items;
        _root = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Scenario.Background)),
            Child = _list
        };
        _window = new Window
        {
            Title = "浮幕 WPF 离线实验",
            WindowStyle = WindowStyle.None,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowInTaskbar = false,
            ShowActivated = false,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            // 完全移出屏幕会使 WPF 停止使用 GPU。仅让窗口一角与桌面相交。
            Left = SystemParameters.PrimaryScreenWidth - 1,
            Top = SystemParameters.PrimaryScreenHeight - 1,
            Width = Scenario.Width,
            Height = Scenario.Height,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            Content = _root
        };
        if (variant is "display" or "display-cleartype")
        {
            TextOptions.SetTextFormattingMode(_list, TextFormattingMode.Display);
            TextOptions.SetTextHintingMode(_list, TextHintingMode.Fixed);
        }
        TextOptions.SetTextRenderingMode(_list, variant is "cleartype" or "display-cleartype"
            ? TextRenderingMode.ClearType : TextRenderingMode.Grayscale);
        _window.Show();
    }

    protected override ChatLine ConvertItem(TimelineEntry entry) => new(entry);

    private IScrollInfo Panel => _panel ??= FindPanel(_list)
        ?? throw new InvalidOperationException("缺少 WPF 虚拟化面板。");

    private static IScrollInfo? FindPanel(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is VirtualizingPanel and IScrollInfo panel)
            {
                return panel;
            }
            if (FindPanel(child) is { } descendant)
            {
                return descendant;
            }
        }
        return null;
    }

    public override async Task LayoutAsync()
    {
        _window.UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.Background);
    }

    public override void Follow() => Panel.SetVerticalOffset(double.PositiveInfinity);

    public override void Scroll(double delta) => Panel.SetVerticalOffset(Panel.VerticalOffset + delta);

    public override void Resize(int width, int height)
    {
        _window.Width = width;
        _window.Height = height;
    }

    public override ViewState Inspect()
    {
        FrameworkElement? last = _list.ItemContainerGenerator.ContainerFromIndex(Items.Count - 1) as FrameworkElement;
        double bottom = last?.TranslatePoint(new Point(0, last.ActualHeight), _list).Y ?? -1;
        double edge = bottom - _list.ActualHeight;
        bool valid = last?.DataContext == Items[^1] && Math.Abs(edge) <= 2;
        int count = VisualTreeHelper.GetChildrenCount((DependencyObject)Panel);
        long tail = 0;
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild((DependencyObject)Panel, i) is FrameworkElement { DataContext: ChatLine line })
            {
                tail = Math.Max(tail, line.Sequence);
            }
        }
        return new ViewState(count, valid, Panel.VerticalOffset,
            ((FrameworkElement)Panel).ActualWidth, Panel.ViewportHeight, edge, tail, DrawnRow.Paints,
            (Panel as FeedPanel)?.Prepared);
    }

    public override void Capture(string path)
    {
        RenderTargetBitmap image = new((int)Math.Round(_root.ActualWidth * Scale),
            (int)Math.Round(_root.ActualHeight * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        image.Render(_root);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }
}
