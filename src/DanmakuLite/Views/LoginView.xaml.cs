using System.IO;
using System.Windows.Media.Imaging;
using DanmakuLite.Services.Accounts;
using QRCoder;

namespace DanmakuLite.Views;

/// <summary>显示一次性登录二维码与手机端确认进度。</summary>
public partial class LoginView
{
    private CancellationTokenSource? _polling;

    /// <summary>账号验证通过后交付本次会话，只应在本机受保护的存储中保存。</summary>
    public event Action<Account, string>? Confirmed;

    /// <summary>创建扫码登录页，显示前不请求二维码。</summary>
    public LoginView() => InitializeComponent();

    /// <summary>停止当前轮询并清除二维码，忽略尚未返回的响应。</summary>
    public void Stop()
    {
        CancellationTokenSource? active = _polling;
        _polling = null;
        active?.Cancel();
        Code.Source = null;
        Overlay.Text = "";
        Hint.Text = "";
        RefreshButton.IsEnabled = true;
    }

    private void RefreshClick(object sender, RoutedEventArgs e) => Start();

    /// <summary>使用新会话替换先前的扫码请求。</summary>
    public async void Start()
    {
        using BilibiliClient pending = new();
        await StartAsync(new QrLoginFlow(pending), pending.ExportSession);
    }

    internal async Task StartAsync(QrLoginFlow flow, Func<string> export)
    {
        Stop();
        using CancellationTokenSource polling = new();
        _polling = polling;
        Overlay.Text = "正在生成…";
        RefreshButton.IsEnabled = false;
        try
        {
            Account? account = await flow.RunAsync(DisplayCode, UpdateStatus, polling.Token);
            if (polling != _polling || account == null)
            {
                return;
            }

            string session = export();
            if (string.IsNullOrWhiteSpace(session))
            {
                throw new InvalidDataException();
            }

            Confirmed?.Invoke(account, session);
        }
        catch (Exception error)
        {
            if (polling != _polling)
            {
                return;
            }

            Code.Source = null;
            Overlay.Text = "暂时无法登录";
            Hint.Text = Feedback.Describe(error);
        }
        finally
        {
            if (polling == _polling)
            {
                _polling = null;
                RefreshButton.IsEnabled = true;
            }
        }
    }

    private void DisplayCode(string url)
    {
        using QRCodeData data = QRCodeGenerator.GenerateQrCode(url, QRCodeGenerator.ECCLevel.M);
        using PngByteQRCode image = new(data);
        using MemoryStream stream = new(image.GetGraphic(6));
        BitmapImage bitmap = new();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        Code.Source = bitmap;
        RefreshButton.IsEnabled = true;
        Overlay.Text = "";
        Hint.Text = "等待扫码";
    }

    private void UpdateStatus(QrState state)
    {
        Code.Source = null;
        RefreshButton.IsEnabled = state != QrState.Confirmed;
        (Overlay.Text, Hint.Text) = state switch
        {
            QrState.Scanned => ("已扫码", "请在手机上确认登录"),
            QrState.Expired => ("二维码已失效", "请刷新后重新扫码"),
            QrState.Confirmed => ("正在确认账号…", ""),
            _ => throw new InvalidDataException()
        };
    }
}
