using System.Drawing;
using System.Drawing.Drawing2D;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DanmakuLite.Interop;

// 托盘菜单由 WinForms 管理，每次展开时从主窗口读取当前配色。
internal sealed class TrayMenuRenderer : Forms.ToolStripRenderer
{
    private Drawing.Color _frame, _line, _accent, _hover;
    private int? _dpi;

    private int Pixels(int dip) => (dip * (_dpi ?? 96) + 48) / 96;

    internal void Apply(Forms.ContextMenuStrip menu, Window owner)
    {
        Drawing.Color Read(string key, Drawing.Color fallback)
        {
            if (owner.TryFindResource(key) is not SolidColorBrush brush)
            {
                return fallback;
            }

            System.Windows.Media.Color color = brush.Color;
            return Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
        }

        menu.BackColor = Drawing.Color.FromArgb(255, Read("Panel", Drawing.SystemColors.Menu));
        menu.ForeColor = Read("Ink", Drawing.SystemColors.MenuText);
        _frame = Read("FrameLine", Drawing.SystemColors.WindowFrame);
        _line = Read("Line", Drawing.SystemColors.ControlDark);
        _accent = Read("Mint", menu.ForeColor);
        _hover = Read("AccentPanel", Drawing.Color.FromArgb(32, _accent));
        if (_dpi == menu.DeviceDpi)
        {
            return;
        }

        _dpi = menu.DeviceDpi;
        menu.Padding = new Forms.Padding(menu.Padding.Left, Pixels(5), menu.Padding.Right, Pixels(5));
        foreach (Forms.ToolStripMenuItem item in menu.Items.OfType<Forms.ToolStripMenuItem>())
        {
            item.Padding = new Forms.Padding(0, Pixels(6), 0, Pixels(6));
        }
    }

    protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e) =>
        e.Graphics.Clear(e.BackColor);

    protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
    {
        using Drawing.Pen pen = new(_frame);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected)
        {
            return;
        }

        Rectangle bounds = new(Pixels(4), 0, e.Item.Width - Pixels(8), e.Item.Height);
        using GraphicsPath path = new();
        path.AddRoundedRectangle(bounds, new Drawing.Size(Pixels(6), Pixels(6)));
        using SolidBrush brush = new(_hover);
        SmoothingMode previous = e.Graphics.SmoothingMode;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(brush, path);
        e.Graphics.SmoothingMode = previous;
    }

    protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
    {
        // WinForms 还会为右侧的快捷键触发一次空文本绘制，图标只跟随主标题画一次。
        if (string.IsNullOrEmpty(e.Text))
        {
            return;
        }

        // 系统提供的文字矩形没有包含菜单项上下的留白。让文字和图标共用整行的中线。
        int left = Pixels(30);
        int width = Math.Max(0, e.Item.Width - left - Pixels(9));
        e.TextRectangle = new Rectangle(left, 0, width, e.Item.Height);
        e.TextFormat = Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.VerticalCenter
            | Forms.TextFormatFlags.NoPadding | Forms.TextFormatFlags.EndEllipsis | Forms.TextFormatFlags.NoPrefix;
        e.TextColor = e.Item.ForeColor;
        base.OnRenderItemText(e);
        if (e.Item.Tag is not string glyph)
        {
            return;
        }

        using Font font = new("Segoe MDL2 Assets", Pixels(14), GraphicsUnit.Pixel);
        Rectangle bounds = new(Pixels(4), 0, Pixels(26), e.Item.Height);
        Forms.TextRenderer.DrawText(e.Graphics, glyph, font, bounds, _accent,
            Forms.TextFormatFlags.HorizontalCenter
                | Forms.TextFormatFlags.SingleLine
                | Forms.TextFormatFlags.VerticalCenter
                | Forms.TextFormatFlags.NoPadding);
    }

    protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
    {
        using Drawing.Pen pen = new(_line);
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(pen, Pixels(12), y, e.Item.Width - Pixels(12), y);
    }
}
