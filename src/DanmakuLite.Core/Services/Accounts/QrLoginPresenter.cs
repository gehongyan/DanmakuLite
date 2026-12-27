using System.Security.Cryptography;
using QRCoder;

namespace DanmakuLite.Services.Accounts;

// 一次刷新对应一个独立的登录客户端。已取消的二维码绝不覆盖后续登录结果。
internal sealed class QrLoginPresenter
{
    private CancellationTokenSource? _polling;

    internal event Action<Account, string>? Confirmed;
    internal event Action<byte[]?, string, string, bool>? Changed;

    internal void Stop()
    {
        CancellationTokenSource? active = _polling;
        _polling = null;
        active?.Cancel();
        Changed?.Invoke(null, "", "", true);
    }

    internal async Task StartAsync()
    {
        using BilibiliClient pending = new();
        await StartAsync(new QrLoginFlow(pending), pending.ExportSession);
    }

    internal async Task StartAsync(QrLoginFlow flow, Func<string> export)
    {
        Stop();
        using CancellationTokenSource polling = new();
        _polling = polling;
        Changed?.Invoke(null, "正在生成…", "", false);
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
            if (polling == _polling)
            {
                Changed?.Invoke(null, "暂时无法登录", Feedback.Describe(error), true);
            }
        }
        finally
        {
            if (polling == _polling)
            {
                _polling = null;
            }
        }
    }

    private void DisplayCode(string url)
    {
        using QRCodeData data = QRCodeGenerator.GenerateQrCode(url, QRCodeGenerator.ECCLevel.M);
        using PngByteQRCode image = new(data);
        byte[] png = image.GetGraphic(6);
        try
        {
            Changed?.Invoke(png, "", "等待扫码", true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(png);
        }
    }

    private void UpdateStatus(QrState state)
    {
        (string status, string hint) = state switch
        {
            QrState.Scanned => ("已扫码", "请在手机上确认登录"),
            QrState.Expired => ("二维码已失效", "请刷新后重新扫码"),
            QrState.Confirmed => ("正在确认账号…", ""),
            _ => throw new InvalidDataException()
        };
        Changed?.Invoke(null, status, hint, state != QrState.Confirmed);
    }
}
