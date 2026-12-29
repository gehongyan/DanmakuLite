using Avalonia.Platform;

namespace DanmakuLite.Desktop.Controls;

// 所有需要确认的操作共用本地模态窗口，Esc 和标题栏关闭都视为取消。
internal sealed class Sheet : Window
{
    private readonly TextBlock _error = Ui.Text(string.Empty, null, true);
    private readonly Button _accept;
    private readonly Button _cancel;

    static Sheet()
    {
        WindowStartupLocationProperty.OverrideDefaultValue<Sheet>(WindowStartupLocation.CenterOwner);
        ShowInTaskbarProperty.OverrideDefaultValue<Sheet>(false);
        MinWidthProperty.OverrideDefaultValue<Sheet>(285);
        WidthProperty.OverrideDefaultValue<Sheet>(395);
        MinHeightProperty.OverrideDefaultValue<Sheet>(140);
        MaxHeightProperty.OverrideDefaultValue<Sheet>(620);
        SizeToContentProperty.OverrideDefaultValue<Sheet>(SizeToContent.Height);
    }

    internal Sheet(string title, Control body, string confirm, Control? auxiliary = null)
    {
        Title = title;
        Palette.SetTextRendering(this);
        using Stream icon = AssetLoader.Open(new Uri("avares://DanmakuLite.Avalonia/Assets/Floating.ico"));
        Icon = new WindowIcon(icon);
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("Gold"));
        _error.IsVisible = false;
        body.AddHandler(TextBox.TextChangedEvent, (_, _) => _error.IsVisible = false);
        body.AddHandler(Avalonia.Controls.Primitives.SelectingItemsControl.SelectionChangedEvent,
            (_, _) => _error.IsVisible = false);
        _cancel = Ui.Button("取消", () => Close(false));
        _accept = Ui.Button(confirm, Accept, "primary");
        _accept.IsDefault = true;
        _cancel.Width = 66;
        _accept.Width = 80;
        if (auxiliary != null)
        {
            auxiliary.HorizontalAlignment = HorizontalAlignment.Left;
        }
        Grid footer = Ui.Row("*,Auto,Auto", auxiliary ?? _error, _cancel, _accept);
        footer.ColumnSpacing = 8;
        footer.Margin = new Thickness(18, 10, 18, 16);
        ScrollViewer scroll = Ui.Scroll(body);
        body.Margin = new Thickness(18, 14, 18, 0);
        if (auxiliary == null)
        {
            Content = Ui.Rows("*,Auto", scroll, footer);
        }
        else
        {
            _error.Margin = new Thickness(18, 8, 18, 0);
            Content = Ui.Rows("*,Auto,Auto", scroll, _error, footer);
        }
    }

    internal Func<string?>? Validate { get; init; }
    internal bool CanAccept
    {
        set => _accept.IsEnabled = value;
    }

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
