namespace DanmakuLite.Services.Accounts;

internal interface IAccountState
{
    Account? Current { get; }
    bool Restoring { get; }
}
