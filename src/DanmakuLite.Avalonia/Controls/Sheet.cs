using Avalonia.Platform;

namespace DanmakuLite.Desktop.Controls;

// 所有需要确认的操作共用本地模态窗口，Esc 和标题栏关闭都视为取消。
internal sealed class Sheet : Window
{
    private readonly TextBlock _error = Ui.Text("", null, true);
    private readonly Button _accept;
    private readonly Button _cancel;

    internal Sheet(string title, Control body, string confirm, double width = 395, double maximumHeight = 620)
    {
        Title = title;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        MinWidth = 285;
        Width = width;
        MinHeight = 140;
        MaxHeight = maximumHeight;
        SizeToContent = SizeToContent.Height;
        CanResize = true;
        Background = Palette.Current.Surface;
        Palette.SetTextRendering(this);
        using Stream icon = AssetLoader.Open(new Uri("avares://DanmakuLite.Avalonia/Assets/Floating.ico"));
        Icon = new WindowIcon(icon);
        _error.Foreground = Palette.Current.Gold;
        _error.IsVisible = false;
        body.AddHandler(TextBox.TextChangedEvent, (_, _) => _error.IsVisible = false);
        body.AddHandler(Avalonia.Controls.Primitives.SelectingItemsControl.SelectionChangedEvent,
            (_, _) => _error.IsVisible = false);
        _cancel = Ui.Button("取消", () => Close(false), "soft");
        _accept = Ui.Button(confirm, Accept, "primary");
        _cancel.MinWidth = _accept.MinWidth = 70;
        Grid footer = Ui.Row("*,Auto,Auto", _error, _cancel, _accept);
        footer.ColumnSpacing = 8;
        footer.Margin = new Thickness(16, 12);
        ScrollViewer scroll = Ui.Scroll(body);
        scroll.Padding = new Thickness(16, 16, 16, 8);
        Content = Ui.Rows("*,Auto,Auto", scroll, Ui.Rule(), footer);
    }

    internal Func<string?>? Validate { get; init; }

    internal static Task<bool> Ask(Window owner, string title, string message, string confirm)
    {
        Sheet dialog = new(title, Ui.Text(message, null, true), confirm);
        return dialog.ShowDialog<bool>(owner);
    }

    internal Task ShowInfo(Window owner)
    {
        _cancel.IsVisible = false;
        return ShowDialog<bool>(owner);
    }

    private void Accept()
    {
        string? error = Validate?.Invoke();
        if (error == null)
        {
            Close(true);
        }
        else
        {
            _error.Text = error;
            _error.IsVisible = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape)
        {
            e.Handled = true;
            Close(false);
        }
    }
}
