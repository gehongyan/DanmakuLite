using System.Globalization;
using System.IO;
using System.Text;

namespace DanmakuLite.Services.Diagnostics;

// 只管理自己命名的托管记录，用户手动导出的报告不参与轮换。
internal sealed class PerformanceFiles(string root, long fileLimit = 8 * 1024 * 1024)
{
    private const int MaxFiles = 5;
    private const string Prefix = "performance-";
    private const string Timestamp = "yyyyMMdd-HHmmss";
    internal string DirectoryPath { get; } = Path.Combine(root, "Diagnostics");
    internal long FileLimit { get; } = fileLimit;

    internal StreamWriter Create()
    {
        EnsureDirectory(root);
        EnsureDirectory(DirectoryPath);
        DateTime now = DateTime.UtcNow;
        string date = now.ToString(Timestamp, CultureInfo.InvariantCulture);
        string id = Guid.NewGuid().ToString("N")[..8];
        string file = Path.Combine(DirectoryPath, $"{Prefix}{date}-{id}.csv");
        FileStream stream = new(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096, true);
        try
        {
            Prune(file, now.AddDays(-14));
            return new StreamWriter(stream, new UTF8Encoding(false));
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static void EnsureDirectory(string path)
    {
        DirectoryInfo directory = new(path);
        if (!Path.IsPathFullyQualified(path) || directory.LinkTarget != null)
        {
            throw new IOException("无法使用性能记录目录。");
        }
        directory.Create();
        directory.Refresh();
        if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new IOException("无法使用性能记录目录。");
        }
    }

    private void Prune(string current, DateTime cutoff)
    {
        int kept = 1;
        DirectoryInfo folder = new(DirectoryPath);
        foreach (FileInfo file in folder.EnumerateFiles("performance-*.csv")
            .Where(item => IsRecording(item.Name) && item.FullName != current
                && !item.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(item => item.LastWriteTimeUtc))
        {
            if (file.LastWriteTimeUtc < cutoff || kept >= MaxFiles)
            {
                file.Delete();
            }
            else
            {
                kept++;
            }
        }
    }

    internal static bool IsRecording(string name) =>
        name.Length == 40 && name.StartsWith(Prefix, StringComparison.Ordinal)
        && name.EndsWith(".csv", StringComparison.Ordinal) && name[27] == '-'
        && DateTime.TryParseExact(name.AsSpan(12, 15), Timestamp, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _)
        && !name.AsSpan(28, 8).ContainsAnyExcept("0123456789abcdef");
}
