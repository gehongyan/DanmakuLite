using System.IO;
using DanmakuLite.Delta;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

internal sealed class DeltaWorkspace : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("浮幕 增量-");
    internal const string Client = "DanmakuLite.exe";
    internal InstalledLayout Layout { get; }
    internal string Target { get; }
    internal string Cache { get; }
    internal string Source => Layout.Source;
    internal string Standby => Layout.Destination;

    internal DeltaWorkspace()
    {
        Layout = new InstalledLayout(_directory.FullName, "A");
        Target = _directory.CreateSubdirectory("target").FullName;
        Cache = _directory.CreateSubdirectory("updates").FullName;
        Directory.CreateDirectory(Source);
        Directory.CreateDirectory(Standby);
        File.WriteAllText(Path.Combine(Source, Client), "original");
        File.WriteAllText(Path.Combine(Target, Client), "updated");
    }

    internal byte[] Patch()
    {
        using MemoryStream buffer = new();
        DeltaPackage.Create(Source, Target, buffer, default);
        return buffer.ToArray();
    }

    internal void Apply(byte[] bytes, CancellationToken token = default)
    {
        using MemoryStream input = new(bytes);
        DeltaPackage.Apply(Source, Standby, input, Client, token);
    }

    public void Dispose() => _directory.Delete(true);
}
