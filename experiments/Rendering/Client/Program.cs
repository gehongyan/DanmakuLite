using Avalonia;
using Avalonia.Threading;
using DanmakuLite.Desktop;

namespace RenderLab.Client;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is not [string target])
        {
            Console.Error.WriteLine("请提供测试结果目录");
            return 2;
        }

        Directory.CreateDirectory(target);
        AppBuilder.Configure<App>().UseWin32().UseSkia().UseHarfBuzz().SetupWithoutStarting();
        using CancellationTokenSource stop = new(TimeSpan.FromMinutes(2));
        int exit = 1;
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                await new ClientRun(Path.GetFullPath(target)).RunAsync(stop.Token);
                exit = 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
            }
            finally
            {
                stop.Cancel();
            }
        });
        Dispatcher.UIThread.MainLoop(stop.Token);
        return exit;
    }
}
