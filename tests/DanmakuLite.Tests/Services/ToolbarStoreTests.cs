using System.IO;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Persistence;

namespace DanmakuLite.Tests.Services;

public sealed class ToolbarStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_folder, "settings.json");

    private AppSettings Read(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(SettingsPath, json);
        return new LocalStore(_folder).ReadSettings();
    }

    private AppSettings Restart(AppSettings settings)
    {
        new LocalStore(_folder).SaveSettings(settings);
        return new LocalStore(_folder).ReadSettings();
    }

    private static void AssertDefaults(AppSettings settings, params ToolbarAction[] visible)
    {
        Assert.Equal(visible, settings.Toolbar.Where(item => item.Visibility == ToolbarVisibility.Visible)
            .Select(item => item.Action));
        Assert.Equal(Enum.GetValues<ToolbarAction>().Except(visible),
            settings.Toolbar.Where(item => item.Visibility == ToolbarVisibility.Overflow).Select(item =>
                item.Action).Order());
        Assert.Equal(Enum.GetValues<ToolbarAction>(), settings.Toolbar.Select(item => item.Action).Order());
        int current = Array.FindIndex(settings.Toolbar, item => item.Action == ToolbarAction.MarkCurrentRead);
        Assert.Equal(ToolbarAction.OnlyUnread, settings.Toolbar[current - 1].Action);
        Assert.Equal(ToolbarVisibility.Overflow, settings.Toolbar[current].Visibility);
        Assert.Equal(ToolbarAction.MarkRead, settings.Toolbar[current + 1].Action);
        Assert.Equal(ToolbarAction.Hide, settings.Toolbar[^2].Action);
        Assert.Equal(new ToolbarItem(ToolbarAction.Exit, ToolbarVisibility.Overflow), settings.Toolbar[^1]);
        Assert.Equal(settings.DefaultToolbar, settings.Toolbar);
    }

    [Fact]
    public void BothModesStartWithIndependentDefaultsAndResetOnlyTheActiveToolbar()
    {
        AppSettings settings = Restart(new AppSettings());
        AssertDefaults(settings, ToolbarAction.Pin, ToolbarAction.Mini, ToolbarAction.Captions,
            ToolbarAction.AddPanel, ToolbarAction.Settings, ToolbarAction.Hide);
        ToolbarItem[] viewer = settings.Toolbar;
        viewer[0] = viewer[0] with { Visibility = ToolbarVisibility.OnHover };
        settings.SwitchPreset("主播");
        Assert.NotSame(viewer, settings.Toolbar);
        AssertDefaults(settings, ToolbarAction.Pin, ToolbarAction.Pause, ToolbarAction.OnlyUnread,
            ToolbarAction.MarkRead, ToolbarAction.AddPanel, ToolbarAction.Settings, ToolbarAction.Hide);
        Array.Reverse(settings.Toolbar);
        settings = Restart(settings);
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.Equal(Enumerable.Reverse(settings.DefaultToolbar).ToArray(), settings.Toolbar);
        settings.ResetPreset();
        Assert.Equal(settings.DefaultToolbar, settings.Toolbar);
        settings.SwitchPreset("观众");
        Assert.Equal(viewer, settings.Toolbar);
        settings.ResetPreset();
        Assert.Equal(settings.DefaultToolbar, settings.Toolbar);
        Assert.NotSame(viewer, settings.Toolbar);
    }

    [Fact]
    public void OrderAndVisibilityPersistSeparatelyAcrossModeChangesAndRestarts()
    {
        AppSettings settings = new();
        (settings.Toolbar[0], settings.Toolbar[1]) = (settings.Toolbar[1], settings.Toolbar[0]);
        ToolbarItem[] expectedViewer = settings.Toolbar.ToArray();
        settings.SwitchPreset("主播");
        settings.Toolbar[0] = settings.Toolbar[0] with { Visibility = ToolbarVisibility.OnHover };
        int switchMode = Array.FindIndex(settings.Toolbar, item => item.Action == ToolbarAction.Presets);
        settings.Toolbar[switchMode] = settings.Toolbar[switchMode] with { Visibility = ToolbarVisibility.Visible };
        ToolbarItem[] expectedStreamer = settings.Toolbar.ToArray();
        settings = Restart(settings);
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.Equal(expectedStreamer, settings.Toolbar);
        settings.SwitchPreset("观众");
        Assert.Equal(expectedViewer, settings.Toolbar);
        settings = Restart(settings);
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.Equal(expectedViewer, settings.Toolbar);
        settings.SwitchPreset("主播");
        Assert.Equal(expectedStreamer, settings.Toolbar);
    }

    [Fact]
    public void AddedActionsKeepTheirDefaultPositionWithoutReplacingSavedVisibility()
    {
        AppSettings settings = Read("""
            {"CurrentPreset":"主播","Toolbar":[{"Action":6,"Visibility":1},
                {"Action":8,"Visibility":0},
                {"Action":9,"Visibility":2}]}
            """);
        ToolbarItem[] toolbar = settings.Toolbar;
        Assert.Equal(settings.DefaultToolbar.Select(i => i.Action), toolbar.Select(i => i.Action));
        Assert.Contains(new ToolbarItem(ToolbarAction.MarkCurrentRead, ToolbarVisibility.Overflow), toolbar);
        Assert.Contains(new ToolbarItem(ToolbarAction.MarkRead, ToolbarVisibility.OnHover), toolbar);
        Assert.Contains(new ToolbarItem(ToolbarAction.AddPanel, ToolbarVisibility.Visible), toolbar);
        Assert.Equal(new ToolbarItem(ToolbarAction.Hide, ToolbarVisibility.Overflow), toolbar[^2]);
        Assert.Equal(new ToolbarItem(ToolbarAction.Exit, ToolbarVisibility.Overflow), toolbar[^1]);
    }

    [Fact]
    public void PartialDamageKeepsFirstValidItemsInOrderAndAppendsMissingDefaults()
    {
        AppSettings settings = Read("""
            {"CurrentPreset":"主播","FontSize":17,"Toolbar":[
                {"Action":6,"Visibility":1},null,"bad",{"Action":999,"Visibility":0},
                {"Action":6,"Visibility":0},{"Action":0,"Visibility":99},
                {"Action":1,"Visibility":"0"},{"Action":0,"Visibility":2},
                {"Action":3,"Visibility":0},{"Action":7},{"Visibility":1},{"Action":-1,"Visibility":2}
            ]}
            """);
        ToolbarItem[] first =
        [
            new(ToolbarAction.MarkRead, ToolbarVisibility.OnHover),
            new(ToolbarAction.Pin, ToolbarVisibility.Overflow),
            new(ToolbarAction.Composer, ToolbarVisibility.Visible)
        ];
        ToolbarItem[] expected = first.Concat(settings.DefaultToolbar.Where(item =>
            first.All(x => x.Action != item.Action)))
            .ToArray();
        Assert.Equal(expected, settings.Toolbar);
        Assert.Equal(Enum.GetValues<ToolbarAction>(), settings.Toolbar.Select(item => item.Action).Order());
        Assert.Equal(17, settings.FontSize);
        Assert.Equal(expected, Restart(settings).Toolbar);
    }

    [Theory]
    [InlineData("观众", "主播")]
    [InlineData("主播", "观众")]
    public void MissingToolbarUsesTheCorrectDefaultsForEachLayout(string active, string other)
    {
        AppSettings settings = Read($$$"""
            {"CurrentPreset":"{{{active}}}","ShowComposer":false,
             "AlternateLayout":{"ShowComposer":true,"ChatLayout":{"Columns":3}}
            }
            """);
        Assert.Equal(ToolbarItem.Defaults(active), settings.Toolbar);
        Assert.False(settings.ShowComposer);
        Assert.Equal(active == "主播", settings.ShowMessagePins);
        settings = Restart(settings);
        settings.SwitchPreset(other);
        Assert.Equal(ToolbarItem.Defaults(other), settings.Toolbar);
        Assert.Equal(other == "主播", settings.ShowMessagePins);
        Assert.Equal(3, settings.ChatLayout.Columns);
        Assert.True(settings.ShowComposer);
    }

    [Fact]
    public void MalformedOrEmptyToolbarFallsBackWithoutLosingLayoutPreferences()
    {
        AppSettings settings = Read("""
            {"CurrentPreset":"主播","ShowComposer":true,"Toolbar":[],
             "AlternateLayout":{"ChatLayout":{"Columns":2},"Toolbar":"bad"}}
            """);
        Assert.Equal(ToolbarItem.Defaults("主播"), settings.Toolbar);
        Assert.True(settings.ShowComposer);
        settings.SwitchPreset("观众");
        Assert.Equal(ToolbarItem.Defaults("观众"), settings.Toolbar);
        Assert.Equal(2, settings.ChatLayout.Columns);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AllShortcutsCanStayInOverflowWithoutTogglingPinOrUnreadFiltering(bool pinned, bool onlyUnread)
    {
        AppSettings settings = new()
        { OnTop = pinned, OnlyUnread = !onlyUnread };
        settings.SwitchPreset("主播");
        settings.OnlyUnread = onlyUnread;
        ToolbarItem[] hidden = settings.Toolbar.Select(item => item with { Visibility = ToolbarVisibility.Overflow })
            .Reverse().ToArray();
        settings.Toolbar = hidden;
        settings = Restart(settings);
        Assert.Equal(hidden, settings.Toolbar);
        Assert.All(settings.Toolbar, item => Assert.Equal(ToolbarVisibility.Overflow, item.Visibility));
        Assert.Equal(pinned, settings.OnTop);
        Assert.Equal(onlyUnread, settings.OnlyUnread);
        settings.SwitchPreset("观众");
        Assert.Equal(!onlyUnread, settings.OnlyUnread);
        settings.OnTop = !pinned;
        settings = Restart(settings);
        settings.SwitchPreset("主播");
        Assert.Equal(hidden, settings.Toolbar);
        Assert.Equal(!pinned, settings.OnTop);
        Assert.Equal(onlyUnread, settings.OnlyUnread);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }

        File.Delete(SettingsPath);
        Directory.Delete(_folder);
    }
}
