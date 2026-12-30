using System;
using System.IO;
using System.Threading;

[assembly: System.Reflection.AssemblyFileVersion("1.2.4.0")]

internal static class StartupProbe
{
    private static int Main(string[] args)
    {
        string root = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).FullName;
        string mode = File.ReadAllText(Path.Combine(root, "scenario.txt"));
        string result = Path.Combine(root, "result.txt");
        if (args.Length == 2 && args[0] == "--tray")
        {
            using (var requested = new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\DanmakuLite-Test-" + args[1] + ".RequestExit"))
            {
                File.WriteAllText(result, "in tray");
                for (int i = 0; i < 300 && !File.Exists(Path.Combine(root, "stop.txt")); ++i)
                {
                    if (requested.WaitOne(100))
                    {
                        File.WriteAllText(result, "exit requested");
                        return 0;
                    }
                }
                return 0;
            }
        }
        if (args.Length != 2 || args[0] != "--update-ready")
        {
            File.WriteAllText(result, args.Length == 0 ? "normal" : args[0]);
            return 0;
        }

        if (mode == "exit")
        {
            return 1;
        }
        if (mode == "hang")
        {
            Thread.Sleep(60000);
            return 2;
        }

        using (EventWaitHandle ready = EventWaitHandle.OpenExisting(@"Local\DanmakuLite.Ready." + args[1]))
        {
            ready.Set();
        }
        if (mode == "crash-after-ready")
        {
            return 3;
        }

        File.WriteAllText(result, "ready");
        Thread.Sleep(1200);
        return 0;
    }
}
