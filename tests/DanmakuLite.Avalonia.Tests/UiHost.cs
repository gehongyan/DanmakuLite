using Avalonia.Media.Imaging;

namespace DanmakuLite.Desktop.Tests;

public sealed class UiHost : IDisposable
{
    private readonly HeadlessUnitTestSession _session =
        HeadlessUnitTestSession.StartNew(typeof(UiHost), AvaloniaTestIsolationLevel.PerAssembly);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHarfBuzz()
        .With(App.Fonts())
        .UseHeadless(new AvaloniaHeadlessPlatformOptions
        {
            UseHeadlessDrawing = false,
            SupportsWindowPositioning = true
        });

    internal Task Run(Action test) => _session.Dispatch(test, CancellationToken.None);

    internal Task RunAsync(Func<Task> test) => _session.Dispatch(async () =>
    {
        await test();
        return true;
    }, CancellationToken.None);

    internal static void Render(Window window, string name)
    {
        window.UpdateLayout();
        using WriteableBitmap? frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Assert.True(frame.PixelSize.Width > 0 && frame.PixelSize.Height > 0);
        if (Environment.GetEnvironmentVariable("DANMAKU_TEST_IMAGES") is { Length: > 0 } target)
        {
            Directory.CreateDirectory(target);
            frame.Save(Path.Combine(target, $"{name}.png"), new PngBitmapEncoderOptions());
        }
    }

    public void Dispose() => _session.Dispose();
}
