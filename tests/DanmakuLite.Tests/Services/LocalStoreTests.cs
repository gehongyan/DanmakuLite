using System.IO;
using System.Text;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Services;
using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Services;

public sealed class LocalStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));

    [Fact]
    public void SessionIsProtectedOnDiskAndErasedOnLogout()
    {
        var store = new LocalStore(_folder);
        Assert.Null(store.ReadSession());
        const string example = "test-only-synthetic-session-123";
        store.SaveSession(example);
        var encrypted = File.ReadAllBytes(Path.Combine(_folder, "session.dat"));
        Assert.DoesNotContain(example, Encoding.UTF8.GetString(encrypted));
        Assert.Equal(example, new LocalStore(_folder).ReadSession());
        store.ClearSession();
        Assert.Null(store.ReadSession());
    }

    [Fact]
    public void TranslationCredentialsAreProtectedAndBoundToTheirServices()
    {
        var store = new LocalStore(_folder);
        var profile = store.ReadTranslation();
        const TranslationArea area = TranslationArea.Captions;
        Assert.Equal(TranslationMode.Off, profile.Captions.Mode);
        var options = new TranslationOptions(TranslationMode.Baidu, "日语", BaiduAppId: "12345");
        profile = profile.Change(area, options, "example-compatible", "example-baidu", "example-google");
        store.SaveTranslation(profile);
        var path = Path.Combine(_folder, "translation.dat");
        Assert.DoesNotContain("example-", Encoding.UTF8.GetString(File.ReadAllBytes(path)));
        profile = store.ReadTranslation();
        Assert.Equal(options, profile.For(area));
        Assert.Equal("example-baidu", profile.KeyFor(profile.Captions.Mode));
        Assert.Throws<InvalidOperationException>(() => profile.Change(area, options with { BaiduAppId = "67890" }, null));
        Assert.Throws<InvalidOperationException>(() => profile.Change(area, options with { Endpoint = "https://example.com" }, null));
        profile = profile.Change(area, options with { Mode = TranslationMode.OpenAI }, null, "");
        Assert.Equal("example-compatible", profile.KeyFor(profile.Captions.Mode));
        Assert.Empty(profile.BaiduSecret!);
        Assert.Equal("example-google", profile.KeyFor(TranslationMode.Google));
        Assert.Null(profile.KeyFor(TranslationMode.Ollama));
        File.WriteAllText(path, "damaged");
        Assert.Equal(TranslationMode.Off, store.ReadTranslation().Captions.Mode);
    }

    [Fact]
    public void NewInstallDoesNotClaimAGlobalShortcut()
    {
        var settings = new LocalStore(_folder).ReadSettings();
        Assert.Empty(settings.HotKey);
        Assert.Equal(100, settings.ForegroundOpacity);
    }

    [Theory]
    [InlineData("Ctrl+Alt+Z", "")]
    [InlineData("Ctrl+Alt+H", "Ctrl+Alt+H")]
    [InlineData("Alt+Shift+M", "Alt+Shift+M")]
    [InlineData("bad value", "")]
    public void LegacySettingsReleaseRiderDefaultWithoutLosingOtherPreferences(string previous, string expected)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"),
            $$"""{"Opacity":45,"HotKey":"{{previous}}","Stars":[123],"FontSize":17}""");
        var settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(expected, settings.HotKey);
        Assert.Equal(45, settings.Opacity);
        Assert.Equal(100, settings.ForegroundOpacity);
        Assert.Equal(17, settings.FontSize);
        Assert.Equal(123, Assert.Single(settings.Stars));
    }

    [Theory]
    [InlineData("Ctrl+Alt+Z", 66, 66)]
    [InlineData("", 0, 5)]
    [InlineData("", 15, 15)]
    [InlineData("Ctrl+Shift+F9", 110, 100)]
    public void ExplicitHotKeyAndIndependentOpacitySurviveRestart(string key, int requested, int expected)
    {
        var store = new LocalStore(_folder);
        store.SaveSettings(new AppSettings { HotKey = key, Opacity = 52, ForegroundOpacity = requested });
        var settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(key, settings.HotKey);
        Assert.Equal(52, settings.Opacity);
        Assert.Equal(expected, settings.ForegroundOpacity);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(99, 0)]
    public void ExplicitThemeIsRememberedAndUnknownValuesDoNotEnableSampling(int value, int expected)
    {
        new LocalStore(_folder).SaveSettings(new AppSettings { Theme = (WindowTheme)value });
        Assert.Equal((WindowTheme)expected, new LocalStore(_folder).ReadSettings().Theme);
    }

    [Fact]
    public void NewAndLegacySettingsUseConservativeEventAndPresenceDefaults()
    {
        var store = new LocalStore(_folder);
        var fresh = store.ReadSettings();
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), """{"Version":1,"ShowNickname":false,"EventVisibility":null}""");
        var legacy = store.ReadSettings();
        Assert.False(legacy.ShowNickname);
        foreach (var settings in new[] { fresh, legacy })
        {
            Assert.False(settings.MaintainPresence);
            Assert.Empty(settings.EventVisibility);
            Assert.True(settings.IsEventVisible(LiveEventKind.Chat));
            Assert.True(settings.IsEventVisible(LiveEventKind.Follow));
            Assert.True(settings.IsEventVisible(LiveEventKind.LiveStart));
            Assert.False(settings.IsEventVisible(LiveEventKind.Enter));
            Assert.False(settings.IsEventVisible(LiveEventKind.Like));
            Assert.False(settings.IsEventVisible(LiveEventKind.Online));
            Assert.False(settings.IsEventVisible(LiveEventKind.Rank));
        }
    }

    [Fact]
    public void OnlyEventOverridesPersistAndResetDoesNotChangeAccountPresence()
    {
        var store = new LocalStore(_folder);
        var settings = new AppSettings { MaintainPresence = true };
        settings.SetEventVisible(LiveEventKind.Chat, true);
        settings.SetEventVisible(LiveEventKind.Follow, false);
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetEventVisible(LiveEventKind.Online, true);
        store.SaveSettings(settings);
        var saved = new LocalStore(_folder).ReadSettings();
        Assert.Equal(3, saved.EventVisibility.Count);
        Assert.True(saved.MaintainPresence);
        Assert.False(saved.IsEventVisible(LiveEventKind.Follow));
        Assert.True(saved.IsEventVisible(LiveEventKind.Enter));
        Assert.True(saved.IsEventVisible(LiveEventKind.Online));
        Assert.False(saved.IsEventVisible(LiveEventKind.HighEnergy));
        saved.SetEventVisible(LiveEventKind.Online, false);
        Assert.DoesNotContain(nameof(LiveEventKind.Online), saved.EventVisibility.Keys);
        saved.ResetEventVisibility();
        store.SaveSettings(saved);

        var reset = new LocalStore(_folder).ReadSettings();
        Assert.Empty(reset.EventVisibility);
        Assert.True(reset.MaintainPresence);
        Assert.True(reset.IsEventVisible(LiveEventKind.Follow));
        Assert.False(reset.IsEventVisible(LiveEventKind.Enter));
    }

    [Fact]
    public void LegacyAutomaticModeStillFollowsTheBackdrop()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), """{"Version":1,"Theme":2}""");
        Assert.Equal(WindowTheme.FollowBackground, new LocalStore(_folder).ReadSettings().Theme);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ContrastChoiceAndBothOpacityValuesSurviveRestart(bool enabled)
    {
        var store = new LocalStore(_folder);
        store.SaveSettings(new AppSettings { HighContrast = enabled, Opacity = 0, ForegroundOpacity = 47 });
        var settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(enabled, settings.HighContrast);
        Assert.Equal(0, settings.Opacity);
        Assert.Equal(47, settings.ForegroundOpacity);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(44, 44)]
    [InlineData(100, 100)]
    [InlineData(110, 100)]
    public void BackgroundOpacitySurvivesRestartAtMinimumForeground(int requested, int expected)
    {
        new LocalStore(_folder).SaveSettings(new AppSettings { Opacity = requested, ForegroundOpacity = 5 });
        var settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(expected, settings.Opacity);
        Assert.Equal(5, settings.ForegroundOpacity);
    }

    [Fact]
    public void PreviousTimeAndMedalChoicesSurviveUpgradeAndNewComponentsDefaultToVisible()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), """{"Version":1,"ShowTime":true,"ShowMedals":false}""");
        var store = new LocalStore(_folder);
        var settings = store.ReadSettings();
        Assert.True(settings.ShowTime);
        Assert.False(settings.ShowMedals);
        Assert.True(settings.ShowNickname && settings.ShowGuardIcon && settings.ShowMedalLevel && settings.ShowEmoticons);
        Assert.True(settings.ShowGiftIcon && settings.ShowGiftCount && settings.ShowSuperChatLabel && settings.ShowSuperChatPrice);
        Assert.True(settings.ShowGiftPrice && settings.ShowBlindBox);

        settings.ShowNickname = settings.ShowGuardIcon = settings.ShowMedalLevel = settings.ShowEmoticons = false;
        settings.ShowGiftIcon = settings.ShowGiftCount = settings.ShowSuperChatLabel = settings.ShowSuperChatPrice = false;
        settings.ShowGiftPrice = settings.ShowBlindBox = false;
        store.SaveSettings(settings);
        var saved = new LocalStore(_folder).ReadSettings();
        Assert.True(saved.ShowTime);
        Assert.False(saved.ShowMedals);
        Assert.False(saved.ShowNickname || saved.ShowGuardIcon || saved.ShowMedalLevel || saved.ShowEmoticons);
        Assert.False(saved.ShowGiftIcon || saved.ShowGiftCount || saved.ShowSuperChatLabel || saved.ShowSuperChatPrice);
        Assert.False(saved.ShowGiftPrice || saved.ShowBlindBox);
    }

    [Fact]
    public void InvalidSettingsDoNotPreventStartupOrTheNextSave()
    {
        var store = new LocalStore(_folder);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{");
        Assert.Equal(336, store.ReadSettings().Width);
        store.SaveSettings(new AppSettings { Stars = [123], FontSize = 999, Opacity = -1, Width = 50 });
        var settings = store.ReadSettings();
        Assert.Equal(123, Assert.Single(settings.Stars));
        Assert.Equal(19, settings.FontSize);
        Assert.Equal(0, settings.Opacity);
        Assert.Equal(240, settings.Width);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_folder)) return;
        File.Delete(Path.Combine(_folder, "session.dat"));
        File.Delete(Path.Combine(_folder, "translation.dat"));
        File.Delete(Path.Combine(_folder, "settings.json"));
        Directory.Delete(_folder);
    }
}
