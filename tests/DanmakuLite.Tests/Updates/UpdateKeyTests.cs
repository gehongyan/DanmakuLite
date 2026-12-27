using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

public sealed class UpdateKeyTests
{
    [Fact]
    public void MissingKeyStopsUpdatesBeforeAnyDownload()
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            UpdateClient.ReadPublicKey(typeof(UpdateKeyTests).Assembly));
        Assert.Contains("缺少更新验签公钥", error.Message);
    }

    [Fact]
    public void PackagedKeyAndApplicationVersionAreAvailable()
    {
        string key = UpdateClient.ReadPublicKey(typeof(UpdateClient).Assembly);
        Assert.NotEmpty(Convert.FromBase64String(key));
        Assert.StartsWith(AppVersion.Current.ToString(), AppVersion.Display);
    }
}
