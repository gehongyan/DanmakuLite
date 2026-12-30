using System.Reflection;

namespace DanmakuLite.Updates;

/// <summary>每个稳定版有四个固定的 Windows x64 安装包。通道由运行中的客户端决定。</summary>
internal sealed class UpdateChannel
{
    internal static UpdateChannel Wpf { get; } = new("wpf-fdd", "WPF", false);
    internal static UpdateChannel WpfStandalone { get; } = new("wpf-scd", "WPF", true);
    internal static UpdateChannel Avalonia { get; } = new("avalonia-fdd", "Avalonia", false);
    internal static UpdateChannel AvaloniaStandalone { get; } = new("avalonia-scd", "Avalonia", true);
    internal static IReadOnlyList<UpdateChannel> All { get; } =
        Array.AsReadOnly<UpdateChannel>([Wpf, WpfStandalone, Avalonia, AvaloniaStandalone]);

    internal static UpdateChannel Current { get; } = Detect(Assembly.GetEntryAssembly());
    internal string Id { get; }
    internal string Name { get; }
    internal bool SelfContained { get; }
    internal long MaxBytes => this == Wpf ? 32L * 1024 * 1024 : 128L * 1024 * 1024;
    internal bool IsWpf => this == Wpf || this == WpfStandalone;
    internal string Executable => IsWpf ? "DanmakuLite.exe" : "DanmakuLite.Avalonia.exe";
    internal string Requirement => SelfContained
        ? "自带运行时，无需安装 .NET"
        : this == Wpf ? "需要 .NET 10 桌面运行时 x64" : "需要 .NET 10 运行时 x64";

    private UpdateChannel(string id, string client, bool selfContained)
    {
        Id = id;
        SelfContained = selfContained;
        Name = $"{client} · {(selfContained ? "自包含" : "依赖框架")}";
    }

    internal static UpdateChannel Detect(Assembly? entry)
    {
        bool standalone = entry?.GetCustomAttributes<AssemblyMetadataAttribute>().Any(item =>
            item.Key == "DanmakuLite.SelfContained" && bool.TryParse(item.Value, out bool value) && value) == true;
        return entry?.GetName().Name == "DanmakuLite.Avalonia"
            ? standalone ? AvaloniaStandalone : Avalonia
            : standalone ? WpfStandalone : Wpf;
    }

    internal string InstallerName(Version version)
    {
        string suffix = this == Wpf ? "" : "-" + Id;
        return $"DanmakuLite-{version}{suffix}-win-x64-Setup.exe";
    }

    internal string DeltaName(Version version, Version from) =>
        $"DanmakuLite-{version}-{Id}-from-{from}-win-x64.dldelta";

    // 兼容原有客户端的四个根字段。新增的通道分别验签，通道名与固定的文件名一一对应。
    internal string SigningScope => this == Wpf ? "DanmakuLite/win-x64" : $"DanmakuLite/win-x64/{Id}";

    internal static UpdateChannel FromOptions(bool wpf, bool selfContained) =>
        wpf ? selfContained ? WpfStandalone : Wpf : selfContained ? AvaloniaStandalone : Avalonia;

    public override string ToString() => Name;
}
