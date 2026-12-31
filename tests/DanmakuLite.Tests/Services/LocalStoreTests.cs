using System.IO;
using System.Text;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Translation;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Services;

public sealed class LocalStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));

    [Fact]
    public void HistoryLimitIsSharedAcrossModesAndRestarts()
    {
        LocalStore store = new(_folder);
        AppSettings settings = store.ReadSettings();
        Assert.Equal(500, settings.HistoryLimit);
        Assert.Equal(50, settings.HistoryMinimum);
        foreach (int limit in HistoryLimits.Choices)
        {
            settings.HistoryLimit = limit;
            settings.SwitchPreset(settings.AlternatePreset);
            store.SaveSettings(settings);
            settings = store.ReadSettings();
            Assert.Equal(limit, settings.HistoryLimit);
        }

        settings.HistoryLimit = 200;
        foreach (int minimum in HistoryLimits.Minimums)
        {
            settings.HistoryMinimum = minimum;
            settings.SwitchPreset(settings.AlternatePreset);
            store.SaveSettings(settings);
            settings = store.ReadSettings();
            Assert.Equal(minimum, settings.HistoryMinimum);
            Assert.Equal(Math.Min(minimum, 25), HistoryLimits.EffectiveMinimum(200, settings.HistoryMinimum));
        }

        settings.HistoryLimit = int.MaxValue;
        settings.HistoryMinimum = -1;
        Assert.Equal(500, settings.HistoryLimit);
        Assert.Equal(50, settings.HistoryMinimum);
    }

    [Fact]
    public void MessageRateChoiceSurvivesModeChangesAndRestarts()
    {
        LocalStore store = new(_folder);
        AppSettings settings = store.ReadSettings();
        Assert.Equal(2, settings.MessageRateSeconds);
        foreach (int seconds in MessageRateWindow.Choices)
        {
            settings.MessageRateSeconds = seconds;
            settings.SwitchPreset(settings.AlternatePreset);
            store.SaveSettings(settings);
            settings = store.ReadSettings();
            Assert.Equal(seconds, settings.MessageRateSeconds);
        }
        settings.MessageRateSeconds = -1;
        Assert.Equal(2, settings.MessageRateSeconds);
    }

    [Fact]
    public void UpdateSourceIsSharedAcrossDisplayModesAndRestarts()
    {
        LocalStore store = new(_folder);
        AppSettings settings = store.ReadSettings();
        Assert.Equal(UpdateSource.GitHub, settings.UpdateSource);
        settings.UpdateSource = UpdateSource.Domestic;
        settings.CheckForUpdates = false;
        settings.SwitchPreset("主播");
        store.SaveSettings(settings);
        AppSettings restored = new LocalStore(_folder).ReadSettings();
        restored.SwitchPreset("观众");
        Assert.Equal(UpdateSource.Domestic, restored.UpdateSource);
        Assert.False(restored.CheckForUpdates);
        restored.UpdateSource = UpdateSource.GitHub;
        store.SaveSettings(restored);
        Assert.Equal(UpdateSource.GitHub, new LocalStore(_folder).ReadSettings().UpdateSource);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("-1")]
    [InlineData("2")]
    [InlineData("\"1\"")]
    [InlineData("{}")]
    public void MissingOrInvalidUpdateSourceUsesGitHubWithoutLosingPreferences(string value)
    {
        Directory.CreateDirectory(_folder);
        string field = value == "" ? "" : $"\"UpdateSource\":{value},";
        File.WriteAllText(Path.Combine(_folder, "settings.json"), $"{{{field}\"FontSize\":17}}");
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(UpdateSource.GitHub, settings.UpdateSource);
        Assert.Equal(17, settings.FontSize);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("897")]
    public void InvalidAnimationModeFallsBackToAutomatic(string invalid)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), $$"""{"AnimationMode":{{invalid}},"FontSize":17}""");
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(AnimationMode.Automatic, settings.AnimationMode);
        Assert.Equal(17, settings.FontSize);
    }

    [Fact]
    public void CaptionHeightsRoundTripSeparatelyFromDisplayModesAndTheNormalWindow()
    {
        LocalStore store = new(_folder);
        AppSettings settings = new() { Height = 391, CaptionHistoryHeight = 157, MiniCaptionHistoryHeight = 225 };
        settings.SwitchPreset("主播");
        store.SaveSettings(settings);
        AppSettings restored = new LocalStore(_folder).ReadSettings();
        restored.SwitchPreset("观众");
        Assert.Equal(391, restored.Height);
        Assert.Equal(157, restored.CaptionHistoryHeight);
        Assert.Equal(225, restored.MiniCaptionHistoryHeight);
    }

    [Fact]
    public void SessionIsProtectedOnDiskAndErasedOnLogout()
    {
        LocalStore store = new(_folder);
        Assert.Null(store.ReadSession());
        const string example = "test-only-synthetic-session-123";
        store.SaveSession(example);
        byte[] encrypted = File.ReadAllBytes(Path.Combine(_folder, "session.dat"));
        Assert.DoesNotContain(example, Encoding.UTF8.GetString(encrypted));
        Assert.Equal(example, new LocalStore(_folder).ReadSession());
        store.ClearSession();
        Assert.Null(store.ReadSession());
    }

    [Fact]
    public void TranslationCredentialsAreProtectedAndBoundToTheirServices()
    {
        LocalStore store = new(_folder);
        TranslationProfile profile = store.ReadTranslation();
        const TranslationArea area = TranslationArea.Captions;
        Assert.Equal(TranslationMode.Off, profile.Captions.Mode);
        TranslationOptions options = new(TranslationMode.Baidu, "日语", BaiduAppId: "12345");
        profile = profile.Change(area, options, "example-compatible", "example-baidu", "example-google");
        store.SaveTranslation(profile);
        string path = Path.Combine(_folder, "translation.dat");
        Assert.DoesNotContain("example-", Encoding.UTF8.GetString(File.ReadAllBytes(path)));
        profile = store.ReadTranslation();
        Assert.Equal(options, profile.For(area));
        Assert.Equal("example-baidu", profile.KeyFor(profile.Captions.Mode));
        Assert.Throws<InvalidOperationException>(() =>
            profile.Change(area, options with { BaiduAppId = "67890" }, null));
        Assert.Throws<InvalidOperationException>(() =>
            profile.Change(area, options with { Endpoint = "https://example.com" }, null));
        profile = profile.Change(area, options with { Mode = TranslationMode.OpenAi }, null, "");
        Assert.Equal("example-compatible", profile.KeyFor(profile.Captions.Mode));
        Assert.Equal("", profile.BaiduSecret);
        Assert.Equal("example-google", profile.KeyFor(TranslationMode.Google));
        Assert.Null(profile.KeyFor(TranslationMode.Ollama));
        File.WriteAllText(path, "damaged");
        Assert.Equal(TranslationMode.Off, store.ReadTranslation().Captions.Mode);
    }

    [Fact]
    public void NewInstallDoesNotClaimAGlobalShortcut()
    {
        AppSettings settings = new LocalStore(_folder).ReadSettings();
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
        AppSettings settings = new LocalStore(_folder).ReadSettings();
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
        LocalStore store = new(_folder);
        store.SaveSettings(new AppSettings { HotKey = key, Opacity = 52, ForegroundOpacity = requested });
        AppSettings settings = new LocalStore(_folder).ReadSettings();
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
    public void EventReadModesAreSavedIndependentlyOfVisibilityAndRestoredPerEvent()
    {
        LocalStore store = new(_folder);
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Silent);
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.OnDisplay);
        settings.SetReadMode(LiveEventKind.Enter, ReadMode.Manual);
        store.SaveSettings(settings);
        AppSettings restored = store.ReadSettings();
        Assert.Equal(3, restored.EventReadModes.Count);
        Assert.Equal(ReadMode.Silent, restored.GetReadMode(LiveEventKind.Gift));
        Assert.Equal(ReadMode.OnDisplay, restored.GetReadMode(LiveEventKind.Chat));
        Assert.Equal(ReadMode.Manual, restored.GetReadMode(LiveEventKind.Enter));
        Assert.False(restored.IsEventVisible(LiveEventKind.Enter));
        restored.SwitchPreset("主播");
        Assert.Empty(restored.EventReadModes);
        Assert.Equal(ReadMode.Manual, restored.GetReadMode(LiveEventKind.Gift));
        restored.SetReadMode(LiveEventKind.Gift, ReadMode.Silent);
        Assert.Equal(ReadMode.Silent, restored.GetReadMode(LiveEventKind.Gift));
        restored.SetReadMode(LiveEventKind.Gift, null);
        store.SaveSettings(restored);
        AppSettings saved = store.ReadSettings();
        Assert.Equal(ReadMode.Manual, saved.GetReadMode(LiveEventKind.Gift));
        saved.SwitchPreset("观众");
        Assert.Equal(3, saved.EventReadModes.Count);
        Assert.Equal(ReadMode.Silent, saved.EventReadModes[LiveEventKind.Gift]);
    }

    [Fact]
    public void InvalidOrUnknownEventOverridesDoNotDiscardOtherChoices()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), """
            {"CurrentPreset":"主播","Opacity":45,
             "EventVisibility":{"Chat":false,"RoomChange":true,"Unknown":true,"0":false,
                 "follow":true,"Like":null,"GuardEntry":"bad"},
             "EventReadModes":{"Chat":2,"Gift":0,"Like":99,"Enter":null,
              "SuperChat":"bad","LikeCount":1,"Unknown":1,"Guard":{},"0":1}}
            """);
        AppSettings restored = new LocalStore(_folder).ReadSettings();
        Assert.Equal(45, restored.Opacity);
        Assert.Equal(nameof(LiveEventKind.Chat), Assert.Single(restored.EventVisibility).Key);
        Assert.False(restored.IsEventVisible(LiveEventKind.Chat));
        Assert.Equal(2, restored.EventReadModes.Count);
        Assert.Equal(ReadMode.Manual, restored.GetReadMode(LiveEventKind.Chat));
        Assert.Equal(ReadMode.Silent, restored.GetReadMode(LiveEventKind.Gift));
        Assert.Equal(ReadMode.OnDisplay, restored.GetReadMode(LiveEventKind.Like));
        Assert.Equal(ReadMode.Manual, restored.GetReadMode(LiveEventKind.SuperChat));
    }

    [Fact]
    public void CustomColumnsAndEventReadModeSurviveRestart()
    {
        LocalStore store = new(_folder);
        ChatLayout layout = new()
        { Columns = 3, Chat = 2, Gift = 1, SuperChat = 3, Guard = 1, Entrance = 2, Interaction = 1 };
        AppSettings original = new()
        { ChatLayout = layout };
        original.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        store.SaveSettings(original);
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(layout, settings.ChatLayout);
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Gift));
    }

    [Theory]
    [InlineData("""{"Opacity":45,"ChatLayout":null}""")]
    [InlineData("""{"Opacity":45,"EventReadModes":null}""")]
    [InlineData("""{"Opacity":45,"EventReadModes":[]}""")]
    [InlineData("""{"Opacity":45,"ChatLayout":{"Workspace":{"Root":"bad"}}}""")]
    [InlineData("""{"Opacity":45,"ChatLayout":{"Workspace":{"Root":{"Groups":1},"Floating":[]}}}""")]
    [InlineData("""{"Opacity":45,"ChatLayout":false}""")]
    [InlineData(
        """{"Opacity":45,"ChatLayout":{"Columns":0,"Chat":4,"Gift":-1"""
            + ""","SuperChat":null,"Guard":10,"Entrance":"x","Interaction":0}}""")]
    public void MalformedReadModeAndColumnsFallBackWithoutLosingOtherPreferences(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), json);
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(45, settings.Opacity);
        Assert.Empty(settings.EventReadModes);
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Follow));
        Assert.Equal(new ChatLayout { Columns = 1 }, settings.ChatLayout);
    }

    [Fact]
    public void NewAndLegacySettingsWithoutPresenceUseTheModeDefaults()
    {
        LocalStore store = new(_folder);
        AppSettings fresh = store.ReadSettings();
        Directory.CreateDirectory(_folder);
        File.WriteAllText(
            Path.Combine(_folder, "settings.json"),
            """{"Version":1,"ShowNickname":false,"EventVisibility":null}""");
        AppSettings legacy = store.ReadSettings();
        Assert.False(legacy.ShowNickname);
        Assert.Equal("观众", fresh.CurrentPreset);
        Assert.Equal(1, fresh.ChatLayout.Columns);
        Assert.Equal(ReadMode.Silent, fresh.GetReadMode(LiveEventKind.Follow));
        Assert.Equal("观众", legacy.CurrentPreset);
        Assert.Equal(fresh.ChatLayout, legacy.ChatLayout);
        Assert.Equal(ReadMode.Silent, legacy.GetReadMode(LiveEventKind.Follow));
        foreach (AppSettings settings in new[] { fresh, legacy })
        {
            Assert.Empty(settings.EventReadModes);
            Assert.True(settings.MaintainPresence);
            Assert.Empty(settings.EventVisibility);
            Assert.True(settings.ShowWealthLevel);
            Assert.True(settings.IsEventVisible(LiveEventKind.Chat));
            Assert.False(settings.IsEventVisible(LiveEventKind.Follow));
            Assert.True(settings.IsEventVisible(LiveEventKind.LiveStart));
            Assert.False(settings.IsEventVisible(LiveEventKind.Enter));
            Assert.False(settings.IsEventVisible(LiveEventKind.Like));
            Assert.False(settings.IsEventVisible(LiveEventKind.Online));
            Assert.False(settings.IsEventVisible(LiveEventKind.Rank));
            settings.SwitchPreset("主播");
            Assert.False(settings.MaintainPresence);
            Assert.True(settings.IsEventVisible(LiveEventKind.Follow));
            Assert.True(settings.ShowNickname && settings.ShowWealthLevel);
        }
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("null", false)]
    [InlineData("1", false)]
    public void ExistingPresenceIsTheViewerPreferenceEvenWhenLoadingInStreamerMode(string value, bool expectedViewer)
    {
        Directory.CreateDirectory(_folder);
        LocalStore store = new(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), $$"""
            {"CurrentPreset":"主播","MaintainPresence":{{value}},"Owner":7}
            """);
        AppSettings settings = store.ReadSettings();
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.False(settings.MaintainPresence);
        settings.MaintainPresence = true;
        store.SaveSettings(settings);

        AppSettings restored = store.ReadSettings();
        restored.SwitchAccount(7);
        Assert.True(restored.MaintainPresence);
        restored.SwitchPreset("观众");
        Assert.Equal(expectedViewer, restored.MaintainPresence);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"MaintainPresence":"yes","StreamerMaintainPresence":1}""")]
    public void DamagedPresencePreferencesDoNotStartReportingAfterLogin(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), json);
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        settings.SwitchAccount(7);
        Assert.False(settings.MaintainPresence);
        settings.SwitchPreset("主播");
        Assert.False(settings.MaintainPresence);
    }

    [Fact]
    public void LegacyAppearanceOnlyEditsUseViewerLayoutDefaults()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "settings.json");
        LocalStore store = new(_folder);
        File.WriteAllText(path, """{"Version":1,"FontSize":15}""");
        AppSettings migrated = store.ReadSettings();
        Assert.Equal(15, migrated.FontSize);
        Assert.Equal(1, migrated.ChatLayout.Columns);
        Assert.Equal(ReadMode.Silent, migrated.GetReadMode(LiveEventKind.Follow));
        store.SaveSettings(migrated);
        AppSettings restored = store.ReadSettings();
        Assert.Equal(migrated.CurrentPreset, restored.CurrentPreset);
        Assert.Equal("观众", restored.CurrentPreset);
        Assert.Equal(15, restored.FontSize);
        Assert.Empty(restored.EventReadModes);
        restored.SwitchPreset("主播");
        Assert.Equal(ReadMode.OnDisplay, restored.GetReadMode(LiveEventKind.Follow));
    }

    [Fact]
    public void ExplicitSilentFollowSurvivesRestartEvenWhenItMatchesTheTemplate()
    {
        LocalStore store = new(_folder);
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Silent);
        store.SaveSettings(settings);
        AppSettings restored = store.ReadSettings();
        restored.SwitchPreset("主播");
        Assert.Equal(ReadMode.OnDisplay, restored.GetReadMode(LiveEventKind.Follow));
        restored.SwitchPreset("观众");
        Assert.Equal(ReadMode.Silent, Assert.Single(restored.EventReadModes).Value);
        Assert.Equal(ReadMode.Silent, restored.EventReadModes[LiveEventKind.Follow]);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("-1")]
    [InlineData("\"42\"")]
    public void InvalidOwnerDiscardsUnattributedAccountDataAndKeepsLayouts(string owner)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), $$"""
            {"CurrentPreset":"观众","FontSize":17,"Owner":{{owner}},
             "MaintainPresence":true,"StreamerMaintainPresence":true,
             "Stars":[123],"Recent":[456],"Visits":{"456":4},"HotKey":"Ctrl+F9",
             "AlternateLayout":{"Opacity":55,"ShowComposer":true} }
            """);
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.Equal(17, settings.FontSize);
        Assert.Equal(0, settings.Owner);
        Assert.False(settings.MaintainPresence);
        Assert.Empty(settings.Stars);
        Assert.Empty(settings.Recent);
        Assert.Empty(settings.Visits);
        settings.SwitchPreset("主播");
        Assert.False(settings.MaintainPresence);
        Assert.True(settings.ShowComposer);
        Assert.Equal(80, settings.Opacity);
        Assert.Equal(17, settings.FontSize);
        Assert.Equal("Ctrl+F9", settings.HotKey);
    }

    [Fact]
    public void DamagedSharedFieldsDoNotDiscardHealthyRoomIdsOrTheOtherLayout()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), """
            {"CurrentPreset":"观众","Owner":42,"Stars":null,"Recent":[null,0,-4,"bad",123],
             "Visits":{"x":2,"0":7,"123":5,"0123":9,"124":-9,"125":{},"126":null},
             "HotKey":42,"CheckForUpdates":false,"MaintainPresence":"yes","Left":"x","Top":-5,
             "SpeechLanguage":null,"FfmpegPath":[],"AlternateLayout":{"FontSize":16,"ChatLayout":{"Columns":3}}}
            """);
        LocalStore store = new(_folder);
        AppSettings settings = store.ReadSettings();
        Assert.Equal(42, settings.Owner);
        Assert.Empty(settings.Stars);
        Assert.Equal(123, Assert.Single(settings.Recent));
        Assert.Equal(5, Assert.Single(settings.Visits).Value);
        Assert.Empty(settings.HotKey);
        Assert.False(settings.CheckForUpdates);
        Assert.False(settings.MaintainPresence);
        Assert.Null(settings.Left);
        Assert.Equal(-5, settings.Top);
        Assert.Null(settings.FfmpegPath);
        store.SaveSettings(settings);
        AppSettings restored = store.ReadSettings();
        restored.SwitchPreset("主播");
        Assert.Equal(3, restored.ChatLayout.Columns);
        Assert.Equal(14, restored.FontSize);
        Assert.Equal(5, restored.Visits[123]);
    }

    [Fact]
    public void ComposerToolsFollowTheirModeAndResetIndependently()
    {
        LocalStore store = new(_folder);
        AppSettings settings = new();
        settings.Composer = settings.Composer with { Medal = false, Like = false, Counter = false };
        settings.SwitchPreset("主播");
        Assert.True(settings.Composer.Medal && settings.Composer.Like && settings.Composer.Counter);
        settings.Composer = settings.Composer with { Style = false, Emoji = false, Translation = false };
        store.SaveSettings(settings);

        AppSettings saved = store.ReadSettings();
        Assert.False(saved.Composer.Style || saved.Composer.Emoji || saved.Composer.Translation);
        saved.ResetPreset();
        Assert.True(saved.Composer.Style && saved.Composer.Emoji && saved.Composer.Translation);
        saved.SwitchPreset("观众");
        Assert.False(saved.Composer.Medal || saved.Composer.Like || saved.Composer.Counter);
        Assert.True(saved.Composer.Emoji);
    }

    [Fact]
    public void BothModesSurviveRestartsAndResetOnlyAffectsTheSelectedMode()
    {
        LocalStore store = new(_folder);
        AppSettings settings = new()
        {
            HotKey = "Ctrl+Alt+H",
            Owner = 42,
            Stars = [123],
            MaintainPresence = false,
            Left = 91,
            Top = 35,
            ShowTime = true,
            ShowWealthLevel = false,
            OnlyUnread = true,
            ShowComposer = false,
            ShowMessagePins = true
        };
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.Manual);
        settings.SetEventVisible(LiveEventKind.Online, true);
        settings.SwitchPreset("主播");
        settings.ChatLayout = new ChatLayout { Columns = 3 };
        settings.ShowComposer = true;
        settings.ShowMessagePins = false;
        settings.ShowGiftCount = false;
        settings.MaintainPresence = true;
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Manual);
        settings.SetEventVisible(LiveEventKind.Online, false);
        store.SaveSettings(settings);

        static void AssertStreamer(AppSettings saved)
        {
            Assert.Equal("主播", saved.CurrentPreset);
            Assert.Equal(3, saved.ChatLayout.Columns);
            Assert.True(saved.ShowComposer && saved.MaintainPresence && saved.ShowWealthLevel);
            Assert.False(saved.ShowMessagePins || saved.ShowTime || saved.ShowGiftCount || saved.OnlyUnread);
            Assert.True(saved.IsEventVisible(LiveEventKind.LikeCount));
            Assert.False(saved.IsEventVisible(LiveEventKind.Online));
            Assert.Equal(ReadMode.OnDisplay, saved.GetReadMode(LiveEventKind.Chat));
            Assert.Equal(ReadMode.Manual, saved.GetReadMode(LiveEventKind.Follow));
        }

        AppSettings saved = store.ReadSettings();
        AssertStreamer(saved);
        saved.SwitchPreset("观众");
        Assert.False(saved.ShowComposer);
        Assert.True(saved.ShowMessagePins);
        Assert.Equal(1, saved.ChatLayout.Columns);
        Assert.True(saved.ShowTime && saved.ShowGiftCount && saved.OnlyUnread);
        Assert.False(saved.ShowWealthLevel || saved.MaintainPresence);
        Assert.True(saved.IsEventVisible(LiveEventKind.Online));
        Assert.False(saved.IsEventVisible(LiveEventKind.LikeCount));
        Assert.Equal(ReadMode.Manual, saved.GetReadMode(LiveEventKind.Chat));
        Assert.Equal(ReadMode.Silent, saved.GetReadMode(LiveEventKind.Follow));
        Assert.Equal(91, saved.Left);
        Assert.Equal("Ctrl+Alt+H", saved.HotKey);
        saved.ResetPreset();
        store.SaveSettings(saved);

        AppSettings viewer = store.ReadSettings();
        Assert.Equal("观众", viewer.CurrentPreset);
        Assert.True(viewer.ShowComposer && viewer.ShowWealthLevel && viewer.MaintainPresence);
        Assert.False(viewer.ShowMessagePins || viewer.ShowTime || viewer.OnlyUnread);
        Assert.Empty(viewer.EventReadModes);
        Assert.Empty(viewer.EventVisibility);
        Assert.Equal("Ctrl+Alt+H", viewer.HotKey);
        Assert.Equal(91, viewer.Left);
        Assert.Equal(42, viewer.Owner);
        Assert.Equal(123, Assert.Single(viewer.Stars));
        viewer.SwitchPreset("主播");
        AssertStreamer(viewer);
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(_folder, "settings.json")));
        JsonElement other = document.RootElement.GetProperty("AlternateLayout");
        Assert.False(other.GetProperty(nameof(AppSettings.ShowMessagePins)).GetBoolean());
        Assert.False(other.GetProperty(nameof(AppSettings.EventVisibility)).GetProperty(nameof(LiveEventKind.Online))
            .GetBoolean());
        Assert.False(other.TryGetProperty(nameof(AppSettings.FontSize), out _));
        Assert.False(other.TryGetProperty(nameof(AppSettings.Width), out _));
        Assert.False(other.TryGetProperty(nameof(AppSettings.OnTop), out _));
        Assert.False(other.TryGetProperty(nameof(AppSettings.AnimationMode), out _));
        Assert.False(other.TryGetProperty(nameof(AppSettings.HotKey), out _));
    }

    [Fact]
    public void FloatingWorkspaceAndExplicitReadModesSurviveSwitchingAndRestarting()
    {
        AppSettings settings = new()
        { FontSize = 16 };
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Silent);
        settings.SetReadMode(LiveEventKind.Like, ReadMode.Manual);
        settings.SetEventVisible(LiveEventKind.Enter, true);
        ChatLayout layout = new()
        { Columns = 3 };
        settings.ChatLayout = layout with
        {
            Workspace = WorkspaceLayout.Create(layout, 3).Float(FeedGroup.Gift, -180, 24)
        };
        settings.SwitchPreset("主播");
        LocalStore store = new(_folder);
        store.SaveSettings(settings);
        AppSettings restored = store.ReadSettings();
        Assert.Equal("主播", restored.CurrentPreset);
        Assert.Null(restored.ChatLayout.Workspace);
        Assert.Equal(ReadMode.OnDisplay, restored.GetReadMode(LiveEventKind.Follow));
        Assert.Equal(ReadMode.OnDisplay, restored.GetReadMode(LiveEventKind.Like));
        restored.SwitchPreset("观众");
        Assert.Equal(16, restored.FontSize);
        Assert.Equal(3, restored.ChatLayout.Columns);
        Assert.NotNull(restored.ChatLayout.Workspace);
        Assert.Equal(-180, Assert.Single(restored.ChatLayout.Workspace.Floating).Left);
        Assert.True(restored.IsEventVisible(LiveEventKind.Enter));
        Assert.Equal(ReadMode.Silent, restored.EventReadModes[LiveEventKind.Follow]);
        Assert.Equal(ReadMode.Manual, restored.GetReadMode(LiveEventKind.Like));
    }

    [Fact]
    public void InvalidModeAndDamagedAlternateLayoutPreserveHealthyPreferences()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), """
            {"CurrentPreset":"bad","FontSize":16,"Stars":[123],"ShowComposer":false,"OnlyUnread":true,
             "ChatLayout":{"Columns":3},"AlternateLayout":{"FontSize":999,"ShowGiftIcon":false,
              "EventVisibility":{"Online":true,"RoomChange":true,"Unknown":false},
              "EventReadModes":{"GuardChat":0,"RoomChange":2,"LikeCount":2},
              "ChatLayout":{"Columns":1,"Workspace":{"Root":null}}}}
            """);
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.False(settings.ShowComposer);
        Assert.True(settings.ShowGiftIcon);
        Assert.True(settings.OnlyUnread);
        Assert.Empty(settings.EventVisibility);
        Assert.Empty(settings.EventReadModes);
        Assert.Equal(3, settings.ChatLayout.Columns);
        settings.SwitchPreset("主播");
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.Equal(16, settings.FontSize);
        Assert.False(settings.ShowGiftIcon);
        Assert.Equal(1, settings.ChatLayout.Columns);
        Assert.Null(settings.ChatLayout.Workspace);
        Assert.False(settings.OnlyUnread);
        Assert.Equal(nameof(LiveEventKind.Online), Assert.Single(settings.EventVisibility).Key);
        Assert.True(settings.IsEventVisible(LiveEventKind.Online));
        Assert.Equal(LiveEventKind.GuardChat, Assert.Single(settings.EventReadModes).Key);
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.GuardChat));
        Assert.Equal(123, Assert.Single(settings.Stars));
    }

    [Fact]
    public void OnlyEventOverridesPersistAndResetDoesNotChangeAccountPresence()
    {
        LocalStore store = new(_folder);
        AppSettings settings = new()
        { MaintainPresence = false };
        settings.SetEventVisible(LiveEventKind.Chat, true);
        settings.SetEventVisible(LiveEventKind.Follow, true);
        settings.SetEventVisible(LiveEventKind.Enter, true);
        settings.SetEventVisible(LiveEventKind.Online, true);
        store.SaveSettings(settings);
        AppSettings saved = new LocalStore(_folder).ReadSettings();
        Assert.Equal(3, saved.EventVisibility.Count);
        Assert.False(saved.MaintainPresence);
        Assert.True(saved.IsEventVisible(LiveEventKind.Follow));
        Assert.True(saved.IsEventVisible(LiveEventKind.Enter));
        Assert.True(saved.IsEventVisible(LiveEventKind.Online));
        Assert.False(saved.IsEventVisible(LiveEventKind.HighEnergy));
        saved.SetEventVisible(LiveEventKind.Online, false);
        Assert.DoesNotContain(nameof(LiveEventKind.Online), saved.EventVisibility.Keys);
        saved.ResetEventVisibility();
        store.SaveSettings(saved);

        AppSettings reset = new LocalStore(_folder).ReadSettings();
        Assert.Empty(reset.EventVisibility);
        Assert.False(reset.MaintainPresence);
        Assert.False(reset.IsEventVisible(LiveEventKind.Follow));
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
        LocalStore store = new(_folder);
        store.SaveSettings(new AppSettings
        {
            HighContrast = enabled,
            AnimationMode = enabled ? AnimationMode.Always : AnimationMode.Off,
            Opacity = 0,
            ForegroundOpacity = 47
        });
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(enabled, settings.HighContrast);
        Assert.Equal(enabled ? AnimationMode.Always : AnimationMode.Off, settings.AnimationMode);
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
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(expected, settings.Opacity);
        Assert.Equal(5, settings.ForegroundOpacity);
    }

    [Fact]
    public void PreviousTimeAndMedalChoicesSurviveUpgradeAndNewComponentsDefaultToVisible()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(
            Path.Combine(_folder, "settings.json"),
            """{"Version":1,"ShowTime":true,"ShowMedals":false}""");
        LocalStore store = new(_folder);
        AppSettings settings = store.ReadSettings();
        Assert.True(settings.ShowTime);
        Assert.False(settings.ShowMedals);
        Assert.True(settings.ShowNickname
            && settings.ShowGuardIcon
            && settings.ShowMedalLevel
            && settings.ShowEmoticons);
        Assert.True(settings.ShowGiftIcon
            && settings.ShowGiftCount
            && settings.ShowSuperChatLabel
            && settings.ShowSuperChatPrice);
        Assert.True(settings.ShowGiftPrice && settings.ShowBlindBox);

        settings.ShowNickname = settings.ShowGuardIcon = settings.ShowMedalLevel = settings.ShowEmoticons = false;
        settings.ShowGiftIcon = settings.ShowGiftCount = settings.ShowSuperChatLabel =
            settings.ShowSuperChatPrice = false;
        settings.ShowGiftPrice = settings.ShowBlindBox = false;
        store.SaveSettings(settings);
        AppSettings saved = new LocalStore(_folder).ReadSettings();
        Assert.True(saved.ShowTime);
        Assert.False(saved.ShowMedals);
        Assert.False(saved.ShowNickname || saved.ShowGuardIcon || saved.ShowMedalLevel || saved.ShowEmoticons);
        Assert.False(saved.ShowGiftIcon || saved.ShowGiftCount || saved.ShowSuperChatLabel || saved.ShowSuperChatPrice);
        Assert.False(saved.ShowGiftPrice || saved.ShowBlindBox);
    }

    [Fact]
    public void InvalidEscapedCharactersDoNotDiscardIndependentFields()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"),
            """{"HotKey":"\uD800","MaintainPresence":false,"FontSize":18,"Owner":4,"Stars":[5]}""");

        AppSettings settings = new LocalStore(_folder).ReadSettings();

        Assert.Empty(settings.HotKey);
        Assert.False(settings.MaintainPresence);
        Assert.Equal(18, settings.FontSize);
        Assert.Equal(4, settings.Owner);
        Assert.Equal(5, Assert.Single(settings.Stars));
    }

    [Theory]
    [InlineData("""{"Owner":5,"Owner":9,"MaintainPresence":true,"Stars":[15]}""")]
    [InlineData("""{"\uD800":5,"MaintainPresence":true,"Stars":[15]}""")]
    public void AmbiguousOrUnreadableKeysDoNotEnablePresence(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), json);

        AppSettings settings = new LocalStore(_folder).ReadSettings();

        Assert.False(settings.MaintainPresence);
        Assert.Empty(settings.Stars);
    }

    [Fact]
    public void InvalidSettingsDoNotPreventStartupOrTheNextSave()
    {
        LocalStore store = new(_folder);
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{");
        Assert.Equal(336, store.ReadSettings().Width);
        store.SaveSettings(new AppSettings { Stars = [123], FontSize = 999, Opacity = -1, Width = 50 });
        AppSettings settings = store.ReadSettings();
        Assert.Equal(123, Assert.Single(settings.Stars));
        Assert.Equal(19, settings.FontSize);
        Assert.Equal(0, settings.Opacity);
        Assert.Equal(240, settings.Width);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }

        File.Delete(Path.Combine(_folder, "session.dat"));
        File.Delete(Path.Combine(_folder, "translation.dat"));
        File.Delete(Path.Combine(_folder, "settings.json"));
        Directory.Delete(_folder);
    }
}
