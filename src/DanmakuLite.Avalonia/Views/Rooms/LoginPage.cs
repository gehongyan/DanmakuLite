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
        _status.TextWrapping = TextWrapping.Wrap;
        _status.TextAlignment = TextAlignment.Center;
        _status.FontSize = 15;
        _status.FontWeight = FontWeight.SemiBold;
        _status.Foreground = new SolidColorBrush(Color.Parse("#202F42"));
        _status.Text = "正在获取二维码…";
        _hint.FontSize = 13;
        _hint.Margin = new Thickness(0, 13, 0, 7);
        _hint.TextAlignment = TextAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetName(_code, "哔哩哔哩登录二维码");
        RenderOptions.SetBitmapInterpolationMode(_code, BitmapInterpolationMode.None);
        Border panel = new()
        {
            Width = 178,
            Height = 178,
            Background = Brushes.White,
            Padding = new Thickness(7),
            CornerRadius = new CornerRadius(12),
            Child = new Panel { Children = { _code, _status } }
        };
        TextBlock title = Ui.Text("哔哩哔哩扫码登录", "title");
        title.FontSize = 18;
        title.TextAlignment = TextAlignment.Center;
        TextBlock help = Ui.Text("使用哔哩哔哩客户端扫一扫", "subtle");
        help.FontSize = 13;
        help.TextAlignment = TextAlignment.Center;
        help.Margin = new Thickness(0, 6, 0, 14);
        TextBlock note = Ui.Text("登录状态仅保存在此 Windows 账户下", "subtle");
        note.FontSize = 11;
        note.Margin = new Thickness(0, 12, 0, 0);
        note.TextAlignment = TextAlignment.Center;
        StackPanel body = Ui.Stack(0, title, help, panel, _hint, _refresh, note);
        body.Margin = new Thickness(15, 18, 15, 10);
        body.MaxWidth = 290;
        body.HorizontalAlignment = HorizontalAlignment.Center;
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
