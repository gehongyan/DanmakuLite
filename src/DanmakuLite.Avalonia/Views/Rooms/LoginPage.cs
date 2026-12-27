using Avalonia.Media.Imaging;
using DanmakuLite.Services.Accounts;

namespace DanmakuLite.Desktop.Views.Rooms;

internal sealed class LoginPage : UserControl
{
    private readonly Image _code = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _status = Ui.Text("");
    private readonly TextBlock _hint = Ui.Text("", "subtle", true);
    private readonly Button _refresh;
    private Bitmap? _bitmap;

    internal QrLoginPresenter Login { get; } = new();

    internal LoginPage()
    {
        _refresh = Ui.Button("刷新二维码", () => _ = Login.StartAsync(), "link");
        _refresh.HorizontalAlignment = HorizontalAlignment.Center;
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.TextAlignment = TextAlignment.Center;
        Border panel = Ui.Card(new Panel { Children = { _code, _status } });
        panel.Width = panel.Height = 186;
        panel.Padding = new Thickness(6);
        TextBlock title = Ui.Text("使用哔哩哔哩 App 扫码", "title");
        title.TextAlignment = TextAlignment.Center;
        StackPanel body = Ui.Stack(9, title, panel, _hint, _refresh);
        body.Margin = new Thickness(10);
        body.VerticalAlignment = VerticalAlignment.Center;
        Content = Ui.Scroll(body);
        Login.Changed += Display;
    }

    private void Display(byte[]? png, string status, string hint, bool refresh)
    {
        _code.Source = null;
        _bitmap?.Dispose();
        _bitmap = null;
        _status.Text = status;
        _hint.Text = hint;
        _refresh.IsEnabled = refresh;
        if (png != null)
        {
            using MemoryStream stream = new(png);
            _code.Source = _bitmap = new Bitmap(stream);
        }
    }
}
