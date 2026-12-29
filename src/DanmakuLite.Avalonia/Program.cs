using Avalonia.Controls.ApplicationLifetimes;

namespace DanmakuLite.Desktop;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // 演示进程不读写用户配置、不占用老板键，也不调用直播接口。
        bool demo = args.Contains("--demo", StringComparer.Ordinal);
        using SingleInstance? instance = demo ? null : SingleInstance.TryStart("DanmakuLite");
        if (!demo && instance == null)
        {
            return 0;
        }

        return AppBuilder.Configure(() => new App(instance, demo))
            .UseWin32()
            .UseSkia()
            .UseHarfBuzz()
            .With(App.Fonts())
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnMainWindowClose);
    }
}
