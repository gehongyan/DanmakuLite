using System.IO;
using System.Security.Cryptography;
using DanmakuLite.Services.Persistence;

namespace DanmakuLite.Services.Accounts;

// 登录、退出和恢复都在窗口线程上提交。只有仍持有本次恢复请求的调用才能替换当前账号。
internal sealed class AccountSession(
    LocalStore store,
    BilibiliClient client,
    Func<CancellationToken, Task<Account?>> verify) : IAccountState
{
    private CancellationTokenSource? _restoring;

    internal AccountSession(LocalStore store, BilibiliClient client)
        : this(store, client, client.GetAccountAsync)
    {
    }

    public Account? Current { get; private set; }

    public bool Restoring => _restoring != null;

    internal async Task<AccountRestoration?> RestoreAsync(Action started)
    {
        if (Current != null || Restoring)
        {
            return null;
        }

        using CancellationTokenSource request = new();
        _restoring = request;
        try
        {
            string? session = store.ReadSession();
            if (string.IsNullOrEmpty(session))
            {
                return null;
            }

            client.ImportSession(session);
            started();
            request.Token.ThrowIfCancellationRequested();
            Account? account = await verify(request.Token);
            if (_restoring != request)
            {
                return null;
            }

            if (account == null)
            {
                string? warning = SignOut();
                return new(null, warning ?? "登录已过期，请重新扫码");
            }

            Current = account;
            return new(account, null);
        }
        catch (Exception error)
        {
            if (_restoring != request)
            {
                return null;
            }
            // 网络中断时保留磁盘上的会话，避免临时错误导致用户下次启动必须重新扫码。
            client.ClearSession();
            string message = error is CryptographicException or InvalidDataException or IOException
                ? "无法读取保存的登录状态，请重新扫码"
                : Feedback.Describe(error);
            return new(null, message);
        }
        finally
        {
            if (_restoring == request)
            {
                _restoring = null;
            }
        }
    }

    internal void CancelRestore()
    {
        CancellationTokenSource? pending = _restoring;
        _restoring = null;
        pending?.Cancel();
    }

    internal string? SignIn(Account account, string session)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(account.UserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(session);
        CancelRestore();
        client.ImportSession(session);
        Current = account;
        try
        {
            store.SaveSession(session);
            return null;
        }
        catch (Exception error) when (error is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return "已登录，未能保存登录状态";
        }
    }

    internal string? SignOut()
    {
        CancelRestore();
        Current = null;
        client.ClearSession();
        try
        {
            store.ClearSession();
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "未能删除本地登录文件，请检查目录权限";
        }
    }
}
