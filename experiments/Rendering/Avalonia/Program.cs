using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace RenderLab.AvaloniaApp;

internal sealed class Program : Application
{
    [STAThread]
    private static int Main(string[] args) => AppBuilder.Configure<Program>()
        .UseWin32().UseSkia().UseHarfBuzz().StartWithClassicDesktopLifetime(args);

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    string[] args = lifetime.Args ?? [];
                    bool stock = args[0] is "stock-draw" or "stock-controls";
                    AvaloniaFeed feed = new(stock ? args[0]["stock-".Length..] : args[0], stock);
                    if (args is [_, "--verify", string directory])
                    {
                        await feed.VerifyAsync(directory);
                    }
                    else
                    {
                        await Replay.RunAsync(feed, args);
                    }
                    lifetime.Shutdown(0);
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                    lifetime.Shutdown(1);
                }
            });
        }
        base.OnFrameworkInitializationCompleted();
    }
}
