namespace DanmakuLite.Desktop.Tests.Shell;

public sealed class LicenseNoticeTests
{
    [Fact]
    public void PreviewListsItsOwnRendererAndSharedComponentsWithoutChangingWpf()
    {
        IReadOnlyList<LicenseNotice> shared = LicenseNotice.Load();
        IReadOnlyList<LicenseNotice> all = LicenseNotice.Load(typeof(MainWindow).Assembly);
        Assert.Equal(shared, all.Take(shared.Count));
        Assert.DoesNotContain(shared, item => item.Name == "Avalonia");
        Dictionary<string, LicenseNotice> client = all.Skip(shared.Count).ToDictionary(item => item.Name);
        Assert.Contains("AvaloniaUI Project", client["Avalonia"].Text);
        Assert.Contains("Nikita Tsukanov", client["MicroCom.Runtime"].Text);
        Assert.Contains("ANGLE Project Authors", client["ANGLE"].Text);
        Assert.Contains("Xamarin", client["SkiaSharp / HarfBuzzSharp"].Text);
        Assert.All(client.Values, item => Assert.False(string.IsNullOrWhiteSpace(item.Text)));
    }
}
