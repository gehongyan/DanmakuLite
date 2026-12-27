using System.IO;

namespace DanmakuLite.Services.Accounts;

// 每次刷新都使用独立的临时会话。账号校验完成之前，主客户端不接触这次扫码的凭据。
internal sealed class QrLoginFlow(
    Func<CancellationToken, Task<QrLogin>> create,
    Func<string, CancellationToken, Task<QrState>> poll,
    Func<CancellationToken, Task<Account?>> verify,
    Func<TimeSpan, CancellationToken, Task> delay)
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    internal QrLoginFlow(BilibiliClient client)
        : this(client.CreateQrAsync, client.PollQrAsync, client.GetAccountAsync, Task.Delay)
    {
    }

    internal async Task<Account?> RunAsync(
        Action<string> display,
        Action<QrState> update,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        QrLogin qr = await create(token);
        token.ThrowIfCancellationRequested();
        display(qr.Url);
        QrState previous = QrState.Waiting;
        while (true)
        {
            await delay(PollInterval, token);
            token.ThrowIfCancellationRequested();
            QrState state = await poll(qr.Key, token);
            token.ThrowIfCancellationRequested();
            if (state == previous || state == QrState.Waiting)
            {
                continue;
            }

            previous = state;
            update(state);
            token.ThrowIfCancellationRequested();
            switch (state)
            {
                case QrState.Scanned:
                    continue;
                case QrState.Expired:
                    return null;
                case QrState.Confirmed:
                    Account? account = await verify(token);
                    token.ThrowIfCancellationRequested();
                    return account is { UserId: > 0 } ? account : throw new InvalidDataException();
                default:
                    throw new InvalidDataException();
            }
        }
    }
}
