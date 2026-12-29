namespace DanmakuLite.Desktop.Shell;

// Windows 托盘使用 NativeMenuItem 作为 MenuFlyoutPresenter 行的数据上下文。
internal sealed class TrayAction : NativeMenuItem
{
    public string Glyph { get; }

    internal TrayAction(string title, string glyph, Action action) : base(title)
    {
        Glyph = glyph;
        Click += (_, _) => action();
    }
}
