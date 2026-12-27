using System.Windows;

namespace RenderLab.WpfApp;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application app = new()
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown,
            Resources = new ResourceDictionary
            {
                Source = new Uri("/DanmakuLite;component/Themes/Controls.xaml", UriKind.Relative)
            }
        };
        app.Startup += async (_, _) =>
        {
            try
            {
                WpfFeed feed = new(args[0]);
                await Replay.RunAsync(feed, args);
                app.Shutdown(0);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                app.Shutdown(1);
            }
        };
        return app.Run();
    }
}
