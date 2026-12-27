using System.Drawing;
using DanmakuLite.Interop;
using DanmakuLite.Tests.Views;
using DanmakuLite.Themes;
using Forms = System.Windows.Forms;

namespace DanmakuLite.Tests.Interop;

[Collection(nameof(WpfCollection))]
public sealed class TrayMenuRendererTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task CaptionsUseTheWholeRowAndLeaveRoomForTheIcon(bool light) => host.RunAsync(() =>
    {
        System.Windows.Window owner = new();
        ThemePalette.Apply(owner, light);
        TrayMenuRenderer renderer = new();
        using Forms.ContextMenuStrip menu = new() { Renderer = renderer };
        menu.Items.Add("显示窗口").Tag = "\uE923";
        menu.Items.Add("切换直播间").Tag = "\uE8A9";
        menu.Items.Add("设置").Tag = "\uE713";
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出").Tag = "\uE7E8";
        renderer.Apply(menu, owner);
        menu.CreateControl();
        menu.Size = menu.GetPreferredSize(Size.Empty);
        menu.PerformLayout();
        menu.Items[1].Select();
        using Bitmap bitmap = new(menu.Width, menu.Height);
        List<(Rectangle Text, int Height, int Required, Forms.TextFormatFlags Flags)> rows = [];
        renderer.RenderItemText += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Text))
            {
                int width = Forms.TextRenderer.MeasureText(e.Graphics, e.Text, e.TextFont, Size.Empty,
                    Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.NoPadding).Width;
                rows.Add((e.TextRectangle, e.Item.Height, width, e.TextFormat));
            }
        };
        try
        {
            menu.DrawToBitmap(bitmap, new Rectangle(0, 0, menu.Width, menu.Height));
            Assert.Equal(4, rows.Count);
            Assert.All(rows, row =>
            {
                Assert.Equal(0, row.Text.Top);
                Assert.Equal(row.Height, row.Text.Height);
                Assert.True(row.Text.Left > 0);
                Assert.True(row.Text.Width >= row.Required);
                Assert.True(row.Flags.HasFlag(Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.VerticalCenter));
            });
        }
        finally
        {
            owner.Close();
        }
    });
}
