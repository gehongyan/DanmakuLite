using DanmakuLite.Controls;

namespace DanmakuLite.Tests.Controls;

public class AvatarTests
{
    [Theory]
    [InlineData("https://i0.hdslb.com/avatar.png", "https://i0.hdslb.com/avatar.png")]
    [InlineData("//i1.biliimg.com/face.jpg", "https://i1.biliimg.com/face.jpg")]
    public void CdnAddressesUseHttps(string address, string expected)
    {
        Assert.Equal(expected, Avatar.ParseUrl(address)?.AbsoluteUri);
    }

    [Theory]
    [InlineData("http://i0.hdslb.com/avatar.png")]
    [InlineData("https://i0.hdslb.com.invalid/avatar.png")]
    [InlineData("https://fakebiliimg.com/avatar.png")]
    [InlineData("https://i0.hdslb.com@other.invalid/avatar.png")]
    [InlineData("https://user@i0.hdslb.com/avatar.png")]
    [InlineData("https://i0.hdslb.com:9000/avatar.png")]
    [InlineData("file:///image.png")]
    public void InvalidAvatarAddressesAreRejectedBeforeDownloading(string address)
    {
        Assert.Null(Avatar.ParseUrl(address));
    }
}
