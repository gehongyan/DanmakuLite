using System.IO;
using System.Windows.Media.Imaging;
using QRCoder;

namespace DanmakuLite.Views;

public partial class LoginView : UserControl
{
    private CancellationTokenSource? _polling;

    public event Action<Account, string>? Confirmed;

    public LoginView() => InitializeComponent();

    public void Stop()
    {
        _polling?.Cancel();
        _polling = null;
        Code.Source = null;
        Overlay.Text = "";
    }

    private void RefreshClick(object sender, RoutedEventArgs e) => Start();

    public async void Start()
    {
        Stop();
        using var polling = _polling = new CancellationTokenSource();
        var ct = polling.Token;
        Overlay.Text = "正在生成…";
        RefreshButton.IsEnabled = false;
        Hint.Text = "";
        using var pending = new BilibiliClient();
        try
        {
            var qr = await pending.CreateQrAsync(ct);
            ct.ThrowIfCancellationRequested();
            using var data = QRCodeGenerator.GenerateQrCode(qr.Url, QRCodeGenerator.ECCLevel.M);
            using var image = new PngByteQRCode(data);
            using var stream = new MemoryStream(image.GetGraphic(6));
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            Code.Source = bitmap;
            RefreshButton.IsEnabled = true;
            Overlay.Text = "";
            Hint.Text = "等待扫码";
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                var state = await pending.PollQrAsync(qr.Key, ct);
                ct.ThrowIfCancellationRequested();
                if (state == QrState.Waiting) continue;
                Code.Source = null;
                if (state == QrState.Expired)
                {
                    Overlay.Text = "二维码已失效";
                    Hint.Text = "请刷新后重新扫码";
                    return;
                }
                if (state == QrState.Scanned)
                {
                    Overlay.Text = "已扫码";
                    Hint.Text = "请在手机上确认登录";
                    continue;
                }
                if (state != QrState.Confirmed) continue;
                RefreshButton.IsEnabled = false;
                Overlay.Text = "正在确认账号…";
                var account = await pending.GetAccountAsync(ct);
                ct.ThrowIfCancellationRequested();
                if (account == null) throw new InvalidDataException();
                Confirmed?.Invoke(account, pending.ExportSession());
                return;
            }
        }
        catch (Exception error)
        {
            if (ct.IsCancellationRequested) return;
            Code.Source = null;
            Overlay.Text = "暂时无法登录";
            Hint.Text = Feedback.Describe(error);
        }
        finally
        {
            if (polling == _polling)
            {
                RefreshButton.IsEnabled = true;
                _polling = null;
            }
        }
    }
}
