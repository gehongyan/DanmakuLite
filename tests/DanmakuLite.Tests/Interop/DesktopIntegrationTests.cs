using System.Windows.Interop;
using DanmakuLite.Interop;
using DanmakuLite.Tests.Views;
using static DanmakuLite.Interop.NativeMethods;

namespace DanmakuLite.Tests.Interop;

[Collection(nameof(WpfCollection))]
public sealed class DesktopIntegrationTests(WpfTestHost host)
{
    [Fact]
    public Task DisablingMaximizePreservesTheResizableFrameAndOtherStyles() => host.RunAsync(() =>
    {
        const int thickFrame = 0x00040000;
        const int systemMenu = 0x00080000;
        using var source = new HwndSource(new HwndSourceParameters("Resize")
        {
            WindowStyle = thickFrame | systemMenu | WsMaximizeBox,
            Width = 336,
            Height = 448
        });
        int original = GetWindowLongW(source.Handle, GwlStyle);
        Assert.NotEqual(0, original & WsMaximizeBox);
        DesktopIntegration.DisableMaximize(source.Handle);
        int current = GetWindowLongW(source.Handle, GwlStyle);
        Assert.Equal(original & ~WsMaximizeBox, current);
        Assert.NotEqual(0, current & thickFrame);
    });

    [Theory]
    [InlineData(0xF030, true, true)]
    [InlineData(0xF03F, false, true)]
    [InlineData(0xF008, true, false)]
    [InlineData(0xF008, false, true)]
    [InlineData(0xF012, true, false)]
    [InlineData(0xF020, true, false)]
    [InlineData(0xF120, false, false)]
    public void SystemCommandsBlockMaximizingAndOnlyRestrictResizingOnFixedPages(
        int command, bool resizeEnabled, bool blocked) =>
        Assert.Equal(blocked, DesktopIntegration.BlockSystemCommand(command, resizeEnabled));
}
