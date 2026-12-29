using Avalonia.Media;

namespace DanmakuLite.Desktop.Tests.Themes;

internal sealed class ThemeHost : IDisposable
{
    internal Window Window { get; }

    internal ThemeHost(Control content, double width = 230, double height = 84, bool light = false)
    {
        Palette.Apply(Application.Current!, new AppSettings(), light);
        Window = new Window
        {
            Width = width,
            Height = height,
            Content = content,
            WindowDecorations = WindowDecorations.None
        };
        Palette.SetTextRendering(Window);
        Window.Show();
        Window.UpdateLayout();
        Window.MouseMove(new Point(1, 1));
    }

    internal Point Hover(Control control)
    {
        Window.UpdateLayout();
        Point center = new(control.Bounds.Width / 2, control.Bounds.Height / 2);
        Point at = control.TranslatePoint(center, Window) ?? throw new InvalidOperationException("控件尚未加载。");
        Window.MouseMove(at);
        Assert.True(control.IsPointerOver, $"{control.GetType().Name} 未命中 {at}。");
        return at;
    }

    internal static T Part<T>(Control control, string name) where T : Control =>
        Assert.Single(control.GetVisualDescendants().OfType<T>(), part => part.Name == name);

    internal static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    public void Dispose()
    {
        Window.Close();
        Palette.Apply(Application.Current!, new AppSettings(), false);
    }
}
