using System.IO;
using System.Net.Http;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Services.Accounts;
using DanmakuLite.Services.Persistence;

namespace DanmakuLite.Tests.Services;

public sealed class AccountSessionTests : IDisposable
{
    private const string Previous =
        """[{"Name":"SESSDATA","Value":"simulated-a"},{"Name":"DedeUserID","Value":"71"}]""";
    private const string Replacement =
        """[{"Name":"SESSDATA","Value":"simulated-b"},{"Name":"DedeUserID","Value":"72"}]""";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("DanmakuLite-");
    private readonly BilibiliClient _client = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LateVerificationCannotChangeANewerIdentity(bool failed)
    {
        LocalStore store = new(_folder.FullName);
        store.SaveSession(Previous);
        TaskCompletionSource<Account?> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken active = default;
        AccountSession accounts = new(store, _client, token =>
        {
            active = token;
            return response.Task;
        });
        int starts = 0;
        Task<AccountRestoration?> old = accounts.RestoreAsync(() => starts++);
        Assert.True(accounts.Restoring);
        Assert.Null(await accounts.RestoreAsync(() => starts++));
        Assert.Equal(1, starts);

        Account viewer = new(72, "新观众", null);
        Assert.Null(accounts.SignIn(viewer, Replacement));
        Assert.True(active.IsCancellationRequested);
        Assert.False(accounts.Restoring);
        if (failed)
        {
            response.SetException(new HttpRequestException("private"));
        }
        else
        {
            response.SetResult(new Account(71, "原观众", null));
        }

        Assert.Null(await old);
        Assert.Same(viewer, accounts.Current);
        Assert.Contains("simulated-b", _client.ExportSession());
        Assert.Equal(Replacement, store.ReadSession());
        Assert.Null(accounts.SignOut());
        Assert.Empty(_client.ExportSession());
        Assert.Null(store.ReadSession());
    }

    [Fact]
    public async Task NetworkFailurePreservesStoredCredentialsAndAllowsRetry()
    {
        LocalStore store = new(_folder.FullName);
        store.SaveSession(Previous);
        Account viewer = new(71, "观众", null);
        int calls = 0;
        AccountSession accounts = new(store, _client, _ => ++calls == 1
            ? Task.FromException<Account?>(new HttpRequestException("private"))
            : Task.FromResult<Account?>(viewer));

        AccountRestoration? result = await accounts.RestoreAsync(() => { });
        Assert.NotNull(result);
        Assert.Equal("网络连接失败，请检查网络后重试", result.Error);
        Assert.False(accounts.Restoring);
        Assert.Null(accounts.Current);
        Assert.Empty(_client.ExportSession());
        Assert.Equal(Previous, store.ReadSession());

        result = await accounts.RestoreAsync(() => { });
        Assert.Same(viewer, result?.Account);
        Assert.Same(viewer, accounts.Current);
        Assert.Contains("simulated-a", _client.ExportSession());
    }

    [Fact]
    public async Task ExpiredSessionIsClearedAndMissingSessionSkipsNetwork()
    {
        LocalStore store = new(_folder.FullName);
        store.SaveSession(Previous);
        int calls = 0;
        AccountSession accounts = new(store, _client, _ =>
        {
            calls++;
            return Task.FromResult<Account?>(null);
        });

        AccountRestoration? result = await accounts.RestoreAsync(() => { });
        Assert.Equal("登录已过期，请重新扫码", result?.Error);
        Assert.False(accounts.Restoring);
        Assert.Null(accounts.Current);
        Assert.Empty(_client.ExportSession());
        Assert.Null(store.ReadSession());
        Assert.Null(await accounts.RestoreAsync(() => Assert.Fail("没有会话时不应请求账号信息")));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void InvalidSessionCannotReplaceTheCurrentAccount()
    {
        LocalStore store = new(_folder.FullName);
        AccountSession accounts = new(store, _client);
        Account viewer = new(71, "观众", null);
        Assert.Null(accounts.SignIn(viewer, Previous));
        Assert.Throws<InvalidDataException>(() => accounts.SignIn(new Account(72, "无效", null), "invalid"));
        Assert.Same(viewer, accounts.Current);
        Assert.Contains("simulated-a", _client.ExportSession());
        Assert.Equal(Previous, store.ReadSession());
    }

    public void Dispose()
    {
        _client.Dispose();
        _folder.Delete(recursive: true);
    }
}
