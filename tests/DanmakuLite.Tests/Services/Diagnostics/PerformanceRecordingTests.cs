using System.Diagnostics;
using System.Globalization;
using System.IO;
using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.Tests.Services.Diagnostics;

public sealed class PerformanceRecordingTests : IDisposable
{
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task ReportUsesUtcAndInvariantNumbersAndDoesNotSerializeUserData()
    {
        PerformanceReading start = default;
        PerformanceReading end = start with
        {
            Timestamp = 5 * Stopwatch.Frequency,
            Time = new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.FromHours(8)),
            Feed = new FeedTotals(13, 10, 3, 2, 10, 500),
            Images = new ImageTotals(128, -1, 1, 2)
        };
        PerformanceSample interval = PerformanceSample.Between(start, end, 1.2, default, default);
        Assert.Equal(2.6, interval.ReceivedPerSecond);
        Assert.Equal(50, interval.DiskHitRate);
        using MemoryStream export = new();
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            await PerformanceCsv.ExportAsync(export, [interval]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
        export.Position = 0;
        using StreamReader input = new(export);
        Assert.Equal(PerformanceCsv.Header, await input.ReadLineAsync());
        string line = Assert.IsType<string>(await input.ReadLineAsync());
        Assert.Equal(PerformanceCsv.Header.Split(',').Length, line.Split(',').Length);
        Assert.StartsWith("2026-12-31T13:00:00.0000000Z,5.000,13,10,2.600,2.000,", line);
        Assert.EndsWith(",128,,1,2", line);
        Assert.Null(await input.ReadLineAsync());
    }

    [Fact]
    public async Task RotationOnlyDeletesManagedFiles()
    {
        PerformanceFiles files = new(_folder, PerformanceCsv.Header.Length + 12);
        Directory.CreateDirectory(files.DirectoryPath);
        string keep = Path.Combine(files.DirectoryPath, "performance-personal.csv");
        File.WriteAllText(keep, "keep");
        string expired = Path.Combine(files.DirectoryPath, "performance-20250101-010203-abcdef12.csv");
        File.WriteAllText(expired, "");
        File.SetLastWriteTimeUtc(expired, DateTime.UtcNow.AddDays(-15));
        PerformanceRecording recording = new(files);
        for (int i = 0; i < 9; i++)
        {
            recording.Append(new PerformanceSample { Seconds = 5, Time = DateTimeOffset.UtcNow });
        }
        recording.Finish();
        Assert.Null(await recording.Completion);
        Assert.False(File.Exists(expired));
        Assert.Equal("keep", File.ReadAllText(keep));
        string[] logs = Directory.GetFiles(files.DirectoryPath).Where(path => path != keep).ToArray();
        Assert.Equal(5, logs.Length);
        foreach (string path in logs)
        {
            Assert.True(PerformanceFiles.IsRecording(Path.GetFileName(path)));
            Assert.Equal(2, File.ReadAllLines(path).Length);
        }
    }

    [Fact]
    public async Task InvalidDirectoryDoesNotCrashTheWriter()
    {
        Directory.CreateDirectory(_folder);
        PerformanceFiles files = new(_folder);
        File.WriteAllText(files.DirectoryPath, "keep");
        PerformanceRecording recording = new(files);
        recording.Finish();
        Assert.NotNull(await recording.Completion);
        Assert.Equal("keep", File.ReadAllText(files.DirectoryPath));
    }
}
