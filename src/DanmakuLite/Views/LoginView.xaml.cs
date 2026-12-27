using System.IO;
using System.Windows.Media.Imaging;
using DanmakuLite.Services.Accounts;

namespace DanmakuLite.Views;

/// <summary>显示一次性登录二维码与手机端确认进度。</summary>
public partial class LoginView
{
    private readonly QrLoginPresenter _login = new();

    /// <summary>账号验证通过后交付本次会话，只应在本机受保护的存储中保存。</summary>
    public event Action<Account, string>? Confirmed;

    /// <summary>创建扫码登录页，显示前不请求二维码。</summary>
    public LoginView()
    {
        InitializeComponent();
        _login.Confirmed += (account, session) => Confirmed?.Invoke(account, session);
        _login.Changed += Display;
    }

    /// <summary>取消扫码并清除窗口中的一次性凭据。</summary>
    public void Stop() => _login.Stop();

    private void RefreshClick(object sender, RoutedEventArgs e) => Start();

    /// <summary>使用新会话替换先前的扫码请求。</summary>
    public void Start() => _ = _login.StartAsync();

    internal Task StartAsync(QrLoginFlow flow, Func<string> export) => _login.StartAsync(flow, export);

    private void Display(byte[]? png, string status, string hint, bool refresh)
    {
        Code.Source = null;
        Overlay.Text = status;
        Hint.Text = hint;
        RefreshButton.IsEnabled = refresh;
        if (png == null)
        {
            return;
        }

        using MemoryStream stream = new(png);
        BitmapImage bitmap = new();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        Code.Source = bitmap;
    }
}
