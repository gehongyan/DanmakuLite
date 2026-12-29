using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace DanmakuLite.Desktop;

internal sealed partial class App : Application
{
    private readonly SingleInstance? _instance;
    private readonly bool _demo;

    public App()
    {
    }

    internal App(SingleInstance? instance, bool demo)
    {
        _instance = instance;
        _demo = demo;
    }

    internal static FontManagerOptions Fonts() => new()
    {
        FontFallbacks =
        [
            new FontFallback
            {
                FontFamily = new FontFamily("Segoe UI Symbol"),
                UnicodeRange = new UnicodeRange(0x1F600, 0x1F64F)
            }
        ]
    };

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Palette.Apply(this, new AppSettings(), false);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MainWindow window = new(_demo);
            desktop.MainWindow = window;
            _instance?.Listen(() => Dispatcher.UIThread.Post(window.RestoreWindow));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
