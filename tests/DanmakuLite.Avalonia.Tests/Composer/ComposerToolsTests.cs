using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Layout;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Tests.Themes;
using DanmakuLite.Desktop.Views.Composer;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Tests.Shared;

namespace DanmakuLite.Desktop.Tests.Composer;

[Collection(nameof(UiCollection))]
public sealed class ComposerToolsTests(UiHost ui)
{
    [Theory]
    [InlineData(240, true, true, 1.0)]
    [InlineData(240, true, false, 1.0)]
    [InlineData(336, false, false, 1.25)]
    [InlineData(460, false, true, 2.0)]
    public Task ToolsFitTheInputAndDoNotResetComposition(int width, bool mini, bool translate, double scale) =>
        ui.Run(() =>
        {
            using ClientContext context = new(true, 1024, 800);
            ComposerStub api = new();
            using ComposerSession session = api.Open();
            ChatComposer editor = Editor(context, session);
            editor.Configure(compact: false, mini);
            if (translate)
            {
                editor.SetTranslation((text, _) => Task.FromResult(text), false);
            }
            editor.Input.Text = "今晚好";
            using ThemeHost host = new(editor, width, 58);
            host.Window.SetRenderScaling(scale);
            host.Window.Background = Palette.Current.Surface;
            UiHost.Render(host.Window, $"ava-composer-{width}-{translate}");
            Assert.True(editor.Input.Bounds.Width >= 65, $"输入区实际宽度 {editor.Input.Bounds.Width}");
            Assert.Equal(!mini || !translate, Tool(editor, "切换粉丝灯牌").IsVisible);
            Assert.Equal(mini, Tool(editor, "更多操作").IsVisible);
            Assert.Equal(0, api.WallRequests);
            Assert.Equal(0, api.OptionRequests);
            Assert.Equal(0, api.PolicyRequests);
            Assert.Equal(!mini, Tool(editor, "为主播点赞").IsVisible);
            if (!mini)
            {
                Assert.IsType<ComposerBadge>(Tool(editor, "切换粉丝灯牌").Content);
                Assert.True(Tool(editor, "为主播点赞").IsVisible);
                Assert.True(Tool(editor, "弹幕颜色和位置").IsVisible);
                Button like = Tool(editor, "为主播点赞");
                Assert.Equal("\uE8E1", Assert.IsAssignableFrom<TextBlock>(like.Content).Text);
                Button emoji = Tool(editor, "直播间表情 · 点击表情直接发送");
                Assert.True(Tool(editor, "弹幕颜色和位置").Bounds.X < emoji.Bounds.X);
                Assert.True(emoji.Bounds.X < like.Bounds.X);
            }

            editor.Compose();
            TextPresenter presenter = ThemeHost.Part<TextPresenter>(editor.Input, "PART_TextPresenter");
            presenter.PreeditText = "an";
            session.Medals.Apply(new RoomMedals(ComposerStub.Sky, 1, 1));
            session.Styles.Apply(new DanmakuStyle(0xff7199, 4));
            host.Window.UpdateLayout();
            Assert.Equal("an", presenter.PreeditText);
            Assert.True(editor.Input.IsFocused);
            Assert.Equal("今晚好", editor.Input.Text);
            presenter.PreeditText = "";
            editor.SetLoggedIn(false);
            Assert.False(Tool(editor, "切换粉丝灯牌").IsVisible);
            Assert.False(Tool(editor, "为主播点赞").IsVisible);
            Assert.False(Tool(editor, "弹幕颜色和位置").IsVisible);
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PickerUsesTheRoomBadgeAndOnlyUnlockedChoices(bool light) => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800);
        ComposerStub api = new();
        using ComposerSession session = api.Open();
        ChatComposer editor = Editor(context, session);
        editor.Input.Text = "保留草稿";
        editor.VerticalAlignment = VerticalAlignment.Bottom;
        using ThemeHost host = new(editor, 460, 424, light);
        Window window = host.Window;
        window.Background = Palette.Current.Surface;
        window.SetRenderScaling(1.5);
        window.UpdateLayout();
        Click(Tool(editor, "切换粉丝灯牌"));
        await Flush(window);
        ComposerMenu menu = Assert.Single(window.GetVisualDescendants().OfType<ComposerMenu>());
        string theme = light ? "light" : "dark";
        UiHost.Render(window, $"ava-medals-{theme}");
        Assert.Equal(1, api.WallRequests);
        Assert.Equal(0, api.OptionRequests);
        TextBox query = Assert.Single(menu.GetVisualDescendants().OfType<TextBox>());
        query.Focus();
        Point? origin = query.TranslatePoint(default, window);
        query.Text = "柚子";
        await Flush(window);
        Assert.True(query.IsFocused);
        Assert.Equal(origin, query.TranslatePoint(default, window));
        Click(Tool(menu, "佩戴「夜航」"));
        await Flush(window);
        Assert.Equal([(1L, true)], api.Changes);
        Assert.Contains("夜航", Assert.IsType<string>(ToolTip.GetTip(Tool(editor, "切换粉丝灯牌"))));
        Assert.Empty(menu.GetVisualDescendants().OfType<StylePicker>());
        Click(Tool(editor, "弹幕颜色和位置"));
        await Flush(window);
        ComposerMenu style = Assert.Single(window.GetVisualDescendants().OfType<ComposerMenu>());
        Assert.NotSame(menu, style);
        menu = style;
        Assert.Empty(menu.GetVisualDescendants().OfType<MedalPicker>());
        UiHost.Render(window, $"ava-styles-{theme}");
        Assert.Equal(1, api.OptionRequests);
        Assert.False(Choice(menu, "顶部 · 锁定").IsEnabled);
        Click(Choice(menu, "底部"));
        await Flush(window);
        Click(Tool(menu, "粉色"));
        await Flush(window);
        Assert.Equal(new DanmakuStyle(0xff7199, 4), session.Styles.Current);
        Click(Tool(menu, "关闭"));
        await Flush(window);
        Assert.Equal("保留草稿", editor.Input.Text);
        Assert.Empty(window.GetVisualDescendants().OfType<ComposerMenu>());
        Assert.True(editor.Input.IsFocused);
    });

    [Fact]
    public Task MiniToolbarKeepsLikesAndPositionAccessibleAndReleasesPopupOnDisconnect() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800);
        ComposerStub api = new();
        using ComposerSession session = api.Open(live: false);
        ChatComposer editor = Editor(context, session);
        editor.Configure(compact: true, mini: true);
        editor.SetTranslation((text, _) => Task.FromResult(text), false);
        editor.VerticalAlignment = VerticalAlignment.Bottom;
        using ThemeHost host = new(editor, 240, 478);
        Click(Tool(editor, "更多操作"));
        await Flush(host.Window);
        MenuItem[] items = host.Window.GetVisualDescendants().OfType<MenuItem>().ToArray();
        Assert.False(Assert.Single(items, item => Equals(item.Header, "为主播点赞")).IsEnabled);
        MenuItem style = Assert.Single(items, item => Equals(item.Header, "弹幕样式"));
        style.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Flush(host.Window);
        Assert.Single(host.Window.GetVisualDescendants().OfType<StylePicker>());
        Assert.Equal(0, api.WallRequests);
        Assert.Equal(1, api.OptionRequests);
        editor.BindSession(null);
        await Flush(host.Window);
        Assert.Empty(host.Window.GetVisualDescendants().OfType<ComposerMenu>());
    });

    [Fact]
    public Task MedalListOnlyRealizesVisibleRowsAndAppendsOnScroll() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800);
        ComposerStub api = new();
        api.AddMedals(212);
        using ComposerSession session = api.Open();
        ChatComposer editor = Editor(context, session);
        editor.VerticalAlignment = VerticalAlignment.Bottom;
        using ThemeHost host = new(editor, 460, 490);
        Window window = host.Window;
        window.Background = Palette.Current.Surface;
        Click(Tool(editor, "切换粉丝灯牌"));
        await Flush(window);
        ListBox list = Assert.Single(window.GetVisualDescendants().OfType<ListBox>());
        Assert.Equal(50, list.ItemCount);
        Assert.InRange(list.GetRealizedContainers().Count(), 1, 22);
        UiHost.Render(window, "ava-medals-scroll");
        list.ScrollIntoView(49);
        await Flush(window);
        Assert.Equal(100, list.ItemCount);
        Assert.InRange(list.GetRealizedContainers().Count(), 1, 22);
        Assert.Equal(2, api.WallRequests);
        Assert.Empty(api.Changes);
        editor.BindSession(null);
    });

    [Fact]
    public Task LockedMedalKeepsItsHintAndNeverOpensTheWall() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800);
        ComposerStub api = new() { Current = new RoomMedals(ComposerStub.Sky, 1, 0, 10, 20, true) };
        using ComposerSession session = api.Open();
        ChatComposer editor = Editor(context, session);
        using ThemeHost host = new(editor, 460, 58);
        Button medal = Tool(editor, "切换粉丝灯牌");
        Assert.False(medal.IsEnabled);
        Assert.Equal(1, ThemeHost.Part<Border>(medal, "Body").Opacity);
        UiHost.Render(host.Window, "ava-composer-locked");
        Assert.True(ToolTip.GetShowOnDisabled(medal));
        Assert.Contains("本房间", Assert.IsType<string>(ToolTip.GetTip(medal)));
        Click(medal);
        await Flush(host.Window);
        Assert.Empty(host.Window.GetVisualDescendants().OfType<ComposerMenu>());
        Assert.Equal(0, api.WallRequests);
        Assert.True(Tool(editor, "弹幕颜色和位置").IsEnabled);
    });

    [Fact]
    public Task HidingComposerToolsAlsoRemovesOverflowAndKeepsTheLengthLimit() => ui.Run(() =>
    {
        using ClientContext context = new(true, 1024, 800);
        using ComposerSession session = new ComposerStub().Open();
        ChatComposer editor = Editor(context, session);
        editor.Configure(false, true);
        editor.SetTranslation((text, _) => Task.FromResult(text), false);
        editor.Input.Text = "保留草稿";
        using ThemeHost host = new(editor, 240, 58);
        double before = editor.Input.Bounds.Width;
        editor.ApplyOptions(new()
        {
            Medal = false,
            Like = false,
            Counter = false,
            Style = false,
            Emoji = false,
            Translation = false
        });
        host.Window.UpdateLayout();
        Assert.True(editor.Input.Bounds.Width > before);
        Assert.Equal("保留草稿", editor.Input.Text);
        Assert.False(Tool(editor, "更多操作").IsVisible);
        Assert.False(Tool(editor, "切换粉丝灯牌").IsVisible);
        Assert.False(Tool(editor, "直播间表情 · 点击表情直接发送").IsVisible);
        editor.SetLengthLimit(4);
        Assert.False(Tool(editor, "发送弹幕").IsEnabled);
        editor.ApplyOptions(new());
        host.Window.UpdateLayout();
        Assert.True(Tool(editor, "更多操作").IsVisible);
    });

    private static ChatComposer Editor(ClientContext context, ComposerSession session)
    {
        ChatComposer editor = new(context, new ChatViewModel());
        editor.Attach(101, 10);
        editor.SetLoggedIn(true);
        editor.BindSession(session);
        editor.SetLengthLimit(80);
        return editor;
    }

    private static Button Tool(Control owner, string name) => Assert.Single(owner.GetVisualDescendants()
        .OfType<Button>(), button => AutomationProperties.GetName(button) == name);

    private static Button Choice(Control owner, string name) => Assert.Single(owner.GetVisualDescendants()
        .OfType<Button>(), button => Equals(button.Content, name));

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task Flush(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }
}
