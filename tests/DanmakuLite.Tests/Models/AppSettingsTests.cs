using System.Text.Json;
using DanmakuLite.Models;

namespace DanmakuLite.Tests.Models;

public class AppSettingsTests
{
    [Fact]
    public void WealthLevelIsOptInForExistingSettingsAndPersistsIndependently()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("""{"ShowNickname":false,"ShowMedals":false}""")!;
        Assert.False(settings.ShowWealthLevel);
        settings.ShowWealthLevel = true;
        var restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.True(restored.ShowWealthLevel);
        Assert.False(restored.ShowNickname);
        Assert.False(restored.ShowMedals);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(88)]
    public void SigningOutOrChangingAccountClearsOnlyAccountData(long newOwner)
    {
        var settings = new AppSettings
        {
            Owner = 42, Stars = [201, 202], Recent = [202, 301],
            Opacity = 65, FontSize = 17, HotKey = "Alt+Shift+M"
        };

        settings.SwitchAccount(newOwner);

        Assert.Equal(newOwner, settings.Owner);
        Assert.Empty(settings.Stars);
        Assert.Empty(settings.Recent);
        Assert.Equal(65, settings.Opacity);
        Assert.Equal(17, settings.FontSize);
        Assert.Equal("Alt+Shift+M", settings.HotKey);
    }

    [Fact]
    public void RestoringTheSameAccountPreservesStarsAndVisitOrder()
    {
        var settings = new AppSettings { Owner = 42, Stars = [201], Recent = [302, 201] };

        settings.SwitchAccount(42);

        Assert.Equal(201, Assert.Single(settings.Stars));
        Assert.Equal([302L, 201L], settings.Recent);
    }

    [Fact]
    public void RevisitsMoveToTheFrontAndOnlyTheFiftyNewestDistinctRoomsRemain()
    {
        var settings = new AppSettings { Stars = [2] };
        for (int room = 1; room <= 50; room++) settings.Visit(room);

        settings.Visit(1);
        settings.Visit(51);

        long[] expected = [51, 1, .. Enumerable.Range(3, 48).Reverse().Select(id => (long)id)];
        Assert.Equal(expected, settings.Recent);
        Assert.Equal(2, Assert.Single(settings.Stars));
    }
}
