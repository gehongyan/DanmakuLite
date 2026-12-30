using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Resources;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public class ChatViewTests(WpfTestHost host)
{
    [Fact]
    public Task HiddenComposerDoesNotReserveALoginOverlayAboveTheExpandButton() => host.RunAsync(() =>
    {
        ChatView view = new();
        view.Configure(new AppSettings { ShowComposer = false }, compact: false);
        view.Status(live: true, loggedIn: false);
        Size size = new(380, 360);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();

        double bottom = view.ExpandComposer.TranslatePoint(new Point(0, view.ExpandComposer.ActualHeight), view).Y;
        Assert.Equal(Visibility.Visible, view.ExpandComposer.Visibility);
        Assert.Equal(size.Height, bottom, precision: 1);
    });

    [Fact]
    public Task WindowIconIsAvailableAsAWpfResource() => host.RunAsync(() =>
    {
        Uri icon = new("/DanmakuLite;component/Assets/Floating.ico", UriKind.Relative);
        StreamResourceInfo? resource = Application.GetResourceStream(icon);
        Assert.NotNull(resource);
        using Stream stream = resource.Stream;
        Assert.True(stream.Length > 0);
    });

    private static ChatView CreateView(MessageTimeline? timeline = null)
    {
        ChatView view = new();
        view.Attach(101, timeline ?? new MessageTimeline());
        view.Status(live: true, loggedIn: true);
        view.Measure(new Size(336, 388));
        view.Arrange(new Rect(0, 0, 336, 388));
        view.UpdateLayout();
        return view;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task GuestComposerOnlyOffersScanToLogin(bool compact, bool inputOnly) => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        view.Configure(new AppSettings(), compact, inputOnly);
        view.Composer.Input.Text = "未发的草稿";
        int logins = 0, sends = 0;
        view.LoginRequested += () => logins++;
        view.SendRequested += _ => sends++;
        view.Status(live: true, loggedIn: false);
        view.Measure(new Size(238, 120));
        view.Arrange(new Rect(0, 0, 238, 120));
        view.UpdateLayout();
        Assert.False(view.Composer.Editor.IsEnabled);
        Assert.False(view.Composer.Input.IsEnabled);
        Assert.False(view.Composer.Send.IsEnabled);
        Assert.False(view.Composer.EmojiButton.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.Composer.TextEntry.Visibility);
        Assert.Equal(Visibility.Visible, view.Composer.LoginPrompt.Visibility);
        Assert.True(view.Composer.LoginPrompt.IsEnabled);
        Point promptEnd = view.Composer.LoginPrompt.TranslatePoint(
            new Point(view.Composer.LoginPrompt.ActualWidth, 0),
            view);
        Button next = inputOnly ? view.Composer.Send : view.Composer.EmojiButton;
        Assert.True(promptEnd.X <= next.TranslatePoint(new Point(), view).X);
        Click(view.Composer.Send);
        Click(view.Composer.EmojiButton);
        Assert.Equal(0, sends);
        Assert.Equal(Visibility.Collapsed, view.Composer.EmojiPanel.Visibility);
        Assert.Equal(0, logins);
        Click(view.Composer.LoginPrompt);
        Assert.Equal(1, logins);
        view.Status(live: false, loggedIn: false);
        Assert.False(view.Composer.Editor.IsEnabled);
        Assert.Equal(Visibility.Visible, view.Composer.LoginPrompt.Visibility);
        Click(view.Composer.Send);
        Click(view.Composer.EmojiButton);
        Assert.Equal(0, sends);
        Assert.Equal(Visibility.Collapsed, view.Composer.EmojiPanel.Visibility);
        view.Status(live: false, loggedIn: true);
        Assert.True(view.Composer.Editor.IsEnabled);
        Assert.True(view.Composer.Input.IsEnabled);
        Assert.True(view.Composer.Send.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.Composer.LoginPrompt.Visibility);
        Click(view.Composer.Send);
        Assert.Equal(1, sends);
        view.Status(live: true, loggedIn: true);
        Assert.True(view.Composer.Editor.IsEnabled);
        Assert.True(view.Composer.Input.IsEnabled);
        Assert.Equal(Visibility.Visible, view.Composer.TextEntry.Visibility);
        Assert.Equal("未发的草稿", view.Composer.Input.Text);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task PickingAnEmoticonSendsItOnceWithoutReplacingTheDraft(bool live) => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        view.Status(live, loggedIn: true);
        Assert.True(view.Composer.EmojiButton.IsEnabled);
        view.Composer.Input.Text = "稍后发";
        LiveEmoticon item = new("房间专属", "比心", "room_101_1", null, category: EmoticonCategory.Room);
        view.Composer.EmojiPanel.LoadItems = (_, _) => Task.FromResult<IReadOnlyList<LiveEmoticon>>([item]);
        List<LiveEmoticon?> sent = new();
        view.SendRequested += selected =>
        {
            sent.Add(selected);
            view.BeginSend(selected != null);
        };
        Click(view.Composer.EmojiButton);
        EmoticonPicker panel = view.Composer.EmojiPanel;
        panel.Measure(new Size(268, 400));
        panel.Arrange(new Rect(panel.DesiredSize));
        panel.UpdateLayout();
        Assert.True(panel.RoomTab.IsChecked);
        Button button = FindButton(panel.Rows);
        Click(button);
        Assert.Same(item, Assert.Single(sent));
        Assert.Equal(Visibility.Visible, view.Composer.TextEntry.Visibility);
        Assert.Equal(Visibility.Collapsed, panel.Visibility);
        Assert.False(view.Composer.Input.IsReadOnly);
        Assert.Equal("稍后发", view.Composer.Input.Text);
        Click(button);
        Click(view.Composer.Send);
        Assert.Single(sent);
        view.EndSend(success: true);
        Assert.Equal("稍后发", view.Draft);
        Click(view.Composer.Send);
        Assert.Equal(2, sent.Count);
        Assert.Null(sent[1]);
    });

    [Fact]
    public Task FourCategoriesStaySeparateAndUnavailableChargePacksDisappearOnRefresh() => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        EmoticonPicker panel = view.Composer.EmojiPanel;
        List<LiveEmoticon> items =
        [
            new("通用表情", "好", "official_1", null),
            new("房间专属", "好", "room_1", null, category: EmoticonCategory.Room),
            new("充电表情", "好", "upower_1", null, category: EmoticonCategory.Charge),
            new("装扮", "好", "upower_2", null, 2, true)
        ];
        panel.LoadItems = (_, _) => Task.FromResult<IReadOnlyList<LiveEmoticon>>([.. items]);
        Click(view.Composer.EmojiButton);
        Assert.Equal(Visibility.Visible, panel.ChargeTab.Visibility);
        Assert.Equal("通用", panel.GeneralTab.Content);
        Assert.Equal("房间专属", panel.RoomTab.Content);
        Assert.Equal("充电", panel.ChargeTab.Content);
        Assert.Equal("装扮收藏集", panel.PersonalTab.Content);
        void Select(RadioButton button)
        {
            button.IsChecked = true;
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        LiveEmoticon Only() => Assert.Single(panel.Rows.Items.Cast<EmoticonRow>().SelectMany(r => r.Items));
        Assert.Same(items[0], Only());
        Select(panel.RoomTab);
        Assert.Same(items[1], Only());
        Select(panel.PersonalTab);
        Assert.Same(items[3], Assert.Single(Assert.Single(panel.Packages.Items.Cast<EmoticonPack>()).Items));
        Select(panel.ChargeTab);
        Assert.Same(items[2], Only());
        items.RemoveAt(2);
        Click(panel.Refresh);
        Assert.Equal(Visibility.Collapsed, panel.ChargeTab.Visibility);
        Assert.True(panel.GeneralTab.IsChecked);
        Assert.Same(items[0], Only());
    });

    private static Button FindButton(DependencyObject root)
    {
        Queue<DependencyObject> queue = new();
        queue.Enqueue(root);
        while (queue.TryDequeue(out DependencyObject? element))
        {
            if (element is Button button)
            {
                return button;
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                queue.Enqueue(VisualTreeHelper.GetChild(element, i));
            }
        }
        throw new InvalidOperationException("找不到表情按钮。");
    }

    [Fact]
    public Task PersonalTabSearchesNamesAndKeepsSameTitlePackagesSeparate() => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        EmoticonPicker picker = view.Composer.EmojiPanel;
        LiveEmoticon[] items =
        [
            new("通用", "欢迎", "official_1", null),
            new("月光旅行", "比心", "upower_1", null, 11, true),
            new("月光旅行", "鼓掌", "upower_2", null, 12, true),
            new("夏日收藏集", "比心", "upower_3", null, 13, true)
        ];
        picker.LoadItems = (_, _) => Task.FromResult<IReadOnlyList<LiveEmoticon>>([.. items]);
        Click(view.Composer.EmojiButton);
        Assert.Equal("通用", Assert.IsType<EmoticonRow>(Assert.Single(picker.Rows.Items.Cast<object>())).Title);
        picker.PersonalTab.IsChecked = true;
        picker.PersonalTab.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(3, picker.Packages.Items.Count);
        picker.Search.Text = "月光";
        EmoticonRow[] results = picker.Rows.Items.Cast<EmoticonRow>().ToArray();
        Assert.Equal([11L, 12L], results.Select(row => row.Items.Single().PackageId));
        picker.Search.Text = "不存在";
        Assert.Equal(Visibility.Visible, picker.Hint.Visibility);
        Assert.Equal(Visibility.Visible, picker.SearchBox.Visibility);
        picker.Search.Text = "比心";
        Assert.Equal(
        [
            "upower_1",
            "upower_3"
        ], picker.Rows.Items.Cast<EmoticonRow>().SelectMany(r => r.Items).Select(i => i.Unique));
        Click(picker.ClearSearch);
        Assert.Equal(Visibility.Visible, picker.Packages.Visibility);
        Assert.Empty(picker.Search.Text);
        view.CloseComposer();
        Assert.Empty(picker.Packages.Items);
    });

    [Fact]
    public Task OpeningAPackRechecksPermissionAndForgetsItAfterChangingRooms() => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        EmoticonPicker picker = view.Composer.EmojiPanel;
        LiveEmoticon official = new("通用", "欢迎", "official_1", null);
        LiveEmoticon first = new("夏日装扮", "加油", "upower_1", null, 11, true);
        LiveEmoticon second = new("冬日收藏集", "加油", "upower_2", null, 12, true);
        List<LiveEmoticon> items = [official, first, second];
        picker.LoadItems = (_, _) => Task.FromResult<IReadOnlyList<LiveEmoticon>>([.. items]);
        Click(view.Composer.EmojiButton);
        picker.PersonalTab.IsChecked = true;
        picker.PersonalTab.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Layout()
        {
            picker.Measure(new Size(268, 400));
            picker.Arrange(new Rect(picker.DesiredSize));
            picker.UpdateLayout();
        }
        Layout();
        Click(FindButton(picker.Packages));
        Assert.Equal("夏日装扮", picker.PackTitle.Text);
        Assert.Equal(Visibility.Visible, picker.PackHeader.Visibility);
        Assert.Equal(Visibility.Collapsed, picker.SearchBox.Visibility);
        Click(picker.PackBack);
        Layout();
        Click(FindButton(picker.Packages));
        Layout();
        LiveEmoticon? sent = null;
        view.SendRequested += item => sent = item;
        Click(FindButton(picker.Rows));
        Assert.Same(first, sent);
        Click(view.Composer.EmojiButton);
        Assert.Equal(Visibility.Visible, picker.PackHeader.Visibility);
        items.Remove(first);
        Click(picker.Refresh);
        Assert.Equal(Visibility.Collapsed, picker.PackHeader.Visibility);
        Assert.Equal(12, picker.Packages.Items.Cast<EmoticonPack>().Single().Id);
        Assert.Empty(picker.Rows.Items);
        view.Attach(202, new MessageTimeline());
        view.Status(true, true);
        Click(view.Composer.EmojiButton);
        Assert.True(picker.GeneralTab.IsChecked);
        Assert.Equal(Visibility.Collapsed, picker.Packages.Visibility);
        view.CloseComposer();
    });

    [Fact]
    public Task ClosingOrSwitchingRoomsCancelsEmoticonLoading() => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        CancellationToken pending = default;
        long requested = 0;
        view.Composer.EmojiPanel.LoadItems = (room, token) =>
        {
            pending = token;
            requested = room;
            TaskCompletionSource<IReadOnlyList<LiveEmoticon>> source =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
            token.Register(() => source.SetCanceled(token));
            return source.Task;
        };
        Click(view.Composer.EmojiButton);
        Assert.Equal(101, requested);
        Assert.False(pending.IsCancellationRequested);
        view.Attach(202, new MessageTimeline());
        Assert.True(pending.IsCancellationRequested);
        view.Status(true, true);
        Click(view.Composer.EmojiButton);
        Assert.Equal(202, requested);
        Assert.True(view.CloseComposer());
        Assert.True(pending.IsCancellationRequested);
        Assert.Equal(Visibility.Collapsed, view.Composer.EmojiPanel.Visibility);
        Assert.Empty(view.Composer.EmojiPanel.Rows.Items);
    });

    private static ChatLine[] Lines(ChatView view) => view.Feed.Items.Cast<ChatLine>().ToArray();

    private static MessageTimeline MixedFeed()
    {
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小夏", "晚上好", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.Gift, "小冬", "鲜花", DateTimeOffset.UnixEpoch, Count: 3));
        timeline.Accept(new LiveMessage(MessageKind.SuperChat, "小秋", "加油", DateTimeOffset.UnixEpoch, "sc1", Price: 30));
        return timeline;
    }

    private static IEnumerable<TextBlock> Texts(DependencyObject element) => Elements<TextBlock>(element);

    private static IEnumerable<T> Elements<T>(DependencyObject element) where T : FrameworkElement
    {
        if (element is T text)
        {
            yield return text;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            foreach (T child in Elements<T>(VisualTreeHelper.GetChild(element, i)))
            {
                yield return child;
            }
        }
    }

    [Fact]
    public Task InteractionTabAndOtherFiltersRefreshWhenVisibleKindsChange() => host.RunAsync(() =>
    {
        MessageTimeline timeline = MixedFeed();
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "春", "关注了主播", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.Follow });
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "", "开播了", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.LiveStart });
        ChatView view = CreateView(timeline);
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Follow, true);
        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Interaction].Visibility);
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Room].Visibility);
        Assert.Equal(5, Lines(view).Length);
        view.Tabs[FeedGroup.Interaction].IsChecked = true;
        Assert.Equal("关注", Assert.Single(Lines(view)).EventLabel);

        settings.SetEventVisible(LiveEventKind.Follow, false);
        view.Configure(settings, compact: false);
        Assert.True(view.Tabs.All.IsChecked);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Interaction].Visibility);
        view.Tabs[FeedGroup.Room].IsChecked = true;
        ChatLine room = Assert.Single(Lines(view));
        Assert.Equal(LiveEventKind.LiveStart, room.Event);
        Assert.Equal("直播", room.EventLabel);
        Assert.Empty(room.Nickname);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        settings.SetEventVisible(LiveEventKind.Gift, false);
        view.Configure(settings, compact: false);
        Assert.True(view.Tabs.All.IsChecked);
        Assert.Equal(Visibility.Collapsed, view.Tabs[FeedGroup.Gift].Visibility);
        Assert.Equal(
        [
            MessageKind.Chat,
            MessageKind.SuperChat,
            MessageKind.Interaction
        ], Lines(view).Select(line => line.Kind));
        settings.ResetEventVisibility();
        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Visible, view.Tabs[FeedGroup.Gift].Visibility);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Assert.Equal("鲜花", Assert.Single(Lines(view)).Text);
        view.Tabs.All.IsChecked = true;
        Assert.Equal(4, Lines(view).Length);
        Assert.DoesNotContain(Lines(view), line => line.Event == LiveEventKind.Follow);
    });

    [Fact]
    public Task StatisticsRefreshIndependentlyOfVisibleMessagesAndClearWithTheRoom() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline);
        void Set(LiveEventKind kind, string text) =>
            timeline.Accept(new LiveMessage(MessageKind.Statistic, "", text, DateTimeOffset.UnixEpoch)
            {
                Event = kind
            });
        Set(LiveEventKind.Online, "129");
        Set(LiveEventKind.Watched, "1.2万");
        Set(LiveEventKind.LikeCount, "301");
        view.TogglePause();
        Assert.Equal(Visibility.Collapsed, view.StatisticsBar.Visibility);
        Assert.Empty(view.StatisticsText.Text);

        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Online, true);
        settings.SetEventVisible(LiveEventKind.Watched, true);
        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Visible, view.StatisticsBar.Visibility);
        Assert.Contains("在线 129", view.StatisticsText.Text);
        Assert.Contains("看过 1.2万", view.StatisticsText.Text);
        Assert.DoesNotContain("301", view.StatisticsText.Text);
        Assert.Empty(Lines(view));

        Set(LiveEventKind.Online, "131");
        view.TogglePause();
        Assert.DoesNotContain("129", view.StatisticsText.Text);
        Assert.Contains("在线 131", view.StatisticsText.Text);
        Assert.Empty(Lines(view));
        timeline.ClearStatistics();
        view.TogglePause();
        Assert.Equal(Visibility.Collapsed, view.StatisticsBar.Visibility);
        Assert.Empty(view.StatisticsText.Text);

        view.Configure(settings, compact: true, inputOnly: true);
        Set(LiveEventKind.Watched, "421");
        Assert.Equal(Visibility.Collapsed, view.StatisticsBar.Visibility);
        view.Configure(settings, compact: true);
        Assert.Equal(Visibility.Visible, view.StatisticsBar.Visibility);
        Assert.Equal("看过 421", view.StatisticsText.Text);
        view.Attach(202, MixedFeed());
        Assert.Equal(Visibility.Collapsed, view.StatisticsBar.Visibility);
        Assert.Empty(view.StatisticsText.Text);
    });

    [Fact]
    public Task RoomOwnerAndWealthFollowTheCurrentRoomAndSurviveFilters() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        LiveMessage message = new(MessageKind.Chat, "小夏", "晚上好", DateTimeOffset.UnixEpoch, UserId: 18)
        { WealthLevel = 32, Medal = new FanMedal("晚间", 6) };
        timeline.Accept(message);
        timeline.Accept(message with { UserId = 101 });
        ChatView view = CreateView();
        view.Attach(101, timeline, 18);
        view.UpdateLayout();
        Assert.Equal([true, false], Lines(view).Select(line => line.IsAnchor));
        Assert.Equal(2, Elements<WealthBadge>(view.Feed).Count(item => item.ToolTip is "消费等级 32 级"));
        Assert.Single(Texts(view.Feed), item => item.Text == "主播");
        view.Tabs[FeedGroup.Room].IsChecked = true;
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        Assert.Equal([true, false], Lines(view).Select(line => line.IsAnchor));
        AppSettings settings = new()
        { ShowWealthLevel = false };
        view.Configure(settings, compact: false);
        view.Attach(202, timeline, 101);
        view.UpdateLayout();
        Assert.Equal([false, true], Lines(view).Select(line => line.IsAnchor));
        Assert.Empty(Elements<WealthBadge>(view.Feed));
    });

    [Fact]
    public Task NicknameSettingImmediatelyAffectsExistingInteractionsAndRank() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "小夏", "关注了主播", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.Follow });
        timeline.Accept(new LiveMessage(MessageKind.Statistic, "", "小秋", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.Rank });
        ChatView view = CreateView(timeline);
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Rank, true);
        settings.SetEventVisible(LiveEventKind.Follow, true);
        view.Configure(settings, compact: false);
        view.Measure(new Size(336, 388));
        view.Arrange(new Rect(0, 0, 336, 388));
        view.UpdateLayout();
        MessageText text = Assert.Single(Texts(view.Feed).OfType<MessageText>());
        IEnumerable<string> Runs() => text.Inlines.OfType<Run>().Select(run => run.Text);
        Assert.Contains("小夏", Runs());
        Assert.Contains("小秋", view.StatisticsText.Text);

        settings.ShowNickname = false;
        view.Configure(settings, compact: false);
        view.UpdateLayout();
        Assert.Equal("关注了主播", Assert.Single(Runs()));
        Assert.Empty(view.StatisticsText.Text);
        Assert.Equal(Visibility.Collapsed, view.StatisticsBar.Visibility);
        settings.ShowNickname = true;
        view.Configure(settings, compact: false);
        view.UpdateLayout();
        Assert.Contains("小夏", Runs());
        Assert.Contains("小秋", view.StatisticsText.Text);
        Assert.Equal(Visibility.Visible, view.StatisticsBar.Visibility);
    });

    [Theory]
    [InlineData(12, true)]
    [InlineData(12, false)]
    [InlineData(14, false)]
    [InlineData(19, false)]
    public Task GiftValuesAreCenteredWithTheSender(int size, bool compact) => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline);
        view.Configure(new AppSettings { FontSize = size, ShowTime = false }, compact);
        timeline.Accept(new LiveMessage(MessageKind.Gift, "星光", "盛典门票", DateTimeOffset.UnixEpoch,
            Count: 1, Price: 0.1m)
        { Medal = new FanMedal("听歌", 11), GiftIconUrl = "offline:gift" });
        view.Refresh();
        view.Measure(new Size(440, 320));
        view.Arrange(new Rect(0, 0, 440, 320));
        view.UpdateLayout();
        TextBlock[] fields = Texts(view.Feed).ToArray();
        MessageText message = Assert.Single(fields.OfType<MessageText>());
        foreach (string value in new[] { "× 1", "¥ 0.1" })
        {
            TextBlock amount = Assert.Single(fields, field => field.Text == value);
            Point center = amount.TranslatePoint(new Point(0, amount.ActualHeight / 2), message);
            Assert.InRange(center.Y - message.ActualHeight / 2, -1, 1);
        }
    });

    [Fact]
    public Task NarrowGiftCardWrapsTheSenderAboveTheCountAndPrice() => host.RunAsync(() =>
    {
        const string name = "今晚也在港口听歌CloudsOverTheQuietHarbor";
        AppSettings settings = new() { FontSize = 17, ShowMessagePins = true, ShowTime = true };
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        MessageTimeline timeline = new();
        ChatView view = CreateView(timeline);
        view.Configure(settings, compact: true);
        timeline.Accept(new LiveMessage(MessageKind.Gift, name, "花束", DateTimeOffset.UnixEpoch,
            Count: 12, Price: 19.8m));
        view.Refresh();
        view.Measure(new Size(240, 480));
        view.Arrange(new Rect(0, 0, 240, 480));
        view.UpdateLayout();

        TextBlock[] fields = Texts(view.Feed).ToArray();
        MessageText message = Assert.Single(fields.OfType<MessageText>());
        Run sender = Assert.Single(message.Inlines.OfType<Run>(), run => run.Text == name);
        Assert.Equal(message.FontSize, sender.FontSize);
        Rect last = sender.ContentEnd.GetCharacterRect(LogicalDirection.Backward);
        Assert.InRange(last.X, 0, message.ActualWidth + 1);
        Assert.InRange(last.Bottom, 2 * sender.FontSize, message.ActualHeight + 1);
        TextBlock price = Assert.Single(fields, field => field.Text == "¥ 19.8");
        Assert.True(message.TranslatePoint(last.BottomRight, price).Y <= 1);
    });

    [Fact]
    public Task GiftPricesAndBoxSourceCanBeHiddenIndependentlyOnExistingRows() => host.RunAsync(() =>
    {
        MessageTimeline timeline = MixedFeed();
        timeline.Accept(new LiveMessage(MessageKind.Gift, "小夏", "花束", DateTimeOffset.UnixEpoch, Count: 2, Price: 19.8m)
        {
            BoxName = "惊喜盲盒",
            BoxUnitPrice = 5m
        });
        ChatView view = CreateView(timeline);
        TextBlock[] texts = Texts(view.Feed).ToArray();
        TextBlock total = texts.Single(item => item.Text == "¥ 19.8");
        TextBlock unit = texts.Single(item => item.Text == "¥ 5/盒");
        DockPanel source = Assert.IsType<DockPanel>(texts.Single(item => item.Text == "来自 惊喜盲盒").Parent);
        Assert.Same(source, unit.Parent);
        Assert.All(new FrameworkElement[] { total, unit, source }, item =>
            Assert.Equal(Visibility.Visible, item.Visibility));
        Assert.DoesNotContain(texts, item => item.Text == "¥ 0");

        AppSettings settings = new()
        { ShowGiftPrice = false };
        view.Configure(settings, false);
        view.UpdateLayout();
        Assert.Equal(Visibility.Collapsed, total.Visibility);
        Assert.Equal(Visibility.Collapsed, unit.Visibility);
        Assert.Equal(Visibility.Visible, source.Visibility);
        Assert.Equal(Visibility.Visible, texts.Single(item => item.Text == "¥ 30").Visibility);

        settings.ShowGiftPrice = true;
        settings.ShowBlindBox = false;
        view.Configure(settings, false);
        view.UpdateLayout();
        Assert.Equal(Visibility.Visible, total.Visibility);
        Assert.Equal(Visibility.Collapsed, source.Visibility);
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        view.UpdateLayout();
        TextBlock[] filtered = Texts(view.Feed).ToArray();
        Assert.Equal(Visibility.Visible, filtered.Single(item => item.Text == "¥ 19.8").Visibility);
        Assert.Equal(Visibility.Collapsed, Assert.IsType<DockPanel>(filtered.Single(item =>
            item.Text == "¥ 5/盒").Parent).Visibility);
    });

    [Fact]
    public Task DisplayOptionsUpdateExistingRowsWithoutChangingMessagesOrDraft() => host.RunAsync(() =>
    {
        ChatView view = CreateView(MixedFeed());
        view.Composer.Input.Text = "草稿";
        TextBlock[] texts = Texts(view.Feed).ToArray();
        TextBlock[] time = texts.Where(item => item.Text == Lines(view)[0].Time).ToArray();
        Assert.Equal(3, time.Length);
        TextBlock count = texts.Single(item => item.Text == "× 3");
        TextBlock price = texts.Single(item => item.Text == "¥ 30");
        Border label = Assert.IsType<Border>(texts.Single(item => item.Text == "SC").Parent);
        SuperChatHeader header = Assert.IsType<SuperChatHeader>(label.Parent);
        MessageText[] messages = texts.OfType<MessageText>().ToArray();
        Assert.Equal(2, messages.Length);
        ChatBody chat = Assert.IsType<ChatBody>(VisualTreeProbe.Find<ChatBody>(view.Feed));
        Assert.StartsWith("小夏", chat.DrawnText);
        Assert.All(time, item => Assert.Equal(Visibility.Collapsed, item.Visibility));
        Assert.All(new FrameworkElement[] { count, price, label }, item =>
            Assert.Equal(Visibility.Visible, item.Visibility));

        AppSettings settings = new()
        {
            ShowNickname = false,
            ShowMedals = false,
            ShowMedalLevel = false,
            ShowGuardIcon = false,
            ShowEmoticons = false,
            ShowGiftIcon = false,
            ShowGiftCount = false,
            ShowSuperChatLabel = false,
            ShowSuperChatPrice = false
        };
        view.Configure(settings, false);
        view.UpdateLayout();
        Assert.Equal("晚上好", chat.DrawnText);
        Assert.False(chat.Options?.ShowMedals);
        Assert.All(messages, item =>
        {
            Assert.False(item.ShowNickname || item.ShowMedals || item.ShowMedalLevel || item.ShowGuardIcon);
            Assert.False(item.ShowEmoticons || item.ShowGiftIcon);
        });
        Assert.Equal(Visibility.Collapsed, count.Visibility);
        Assert.Equal(Visibility.Collapsed, price.Visibility);
        Assert.Equal(Visibility.Collapsed, label.Visibility);
        Assert.Equal(0, header.ActualHeight);
        Assert.Equal(["晚上好", "鲜花", "加油"], Lines(view).Select(line => line.Text));
        Assert.Equal("草稿", view.Composer.Input.Text);

        settings.ShowTime = settings.ShowSuperChatPrice = settings.ShowGiftCount = true;
        view.Configure(settings, false);
        view.UpdateLayout();
        Assert.All(time, item => Assert.Equal(Visibility.Visible, item.Visibility));
        Assert.Equal(Visibility.Visible, count.Visibility);
        Assert.Equal(Visibility.Visible, price.Visibility);
        Assert.Equal(Visibility.Collapsed, label.Visibility);
        Assert.True(header.ActualHeight > 0);
    });

    [Fact]
    public Task SamplingUsesTransparentGapsBetweenChatGiftAndSuperChat() => host.RunAsync(() =>
    {
        ChatView view = CreateView(MixedFeed());
        Point[] points = BackdropPoints.BetweenRows(view.Feed, 0);
        Assert.InRange(points.Length, 8, 12);
        AssertTransparent(view, view.Feed, points);
    });

    [Theory]
    [InlineData(240)]
    [InlineData(324)]
    public Task StripSamplesAboveAndBelowTheComposerWithoutHittingTheDraft(int width) => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        view.Configure(new AppSettings(), compact: false, inputOnly: true);
        view.Composer.Input.Text = "输入框不应影响亮度";
        view.Measure(new Size(width, 52));
        view.Arrange(new Rect(0, 0, width, 52));
        view.UpdateLayout();
        Point[] points = BackdropPoints.AroundComposer(view.Composer);
        Assert.Equal(8, points.Length);
        AssertTransparent(view, view.Composer, points);
    });

    private static void AssertTransparent(ChatView view, FrameworkElement relativeTo, Point[] points)
    {
        RenderTargetBitmap image = new((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(view);
        byte[] pixel = new byte[4];
        foreach (Point point in points)
        {
            Point location = relativeTo.TranslatePoint(point, view);
            Int32Rect rect = new((int)Math.Round(location.X), (int)Math.Round(location.Y), 1, 1);
            image.CopyPixels(rect, pixel, 4, 0);
            Assert.Equal(0, pixel[3]);
        }
    }

    [Fact]
    public Task TextBoxDraftFollowsRoomAndSendingClearsOnlyThatRoom() => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        view.Composer.Input.Text = "一号房间";
        Assert.Equal("一号房间", view.Draft);

        view.Attach(202, new MessageTimeline());
        Assert.Empty(view.Composer.Input.Text);
        view.Composer.Input.Text = "二号房间";
        view.Attach(101, new MessageTimeline());
        Assert.Equal("一号房间", view.Composer.Input.Text);
        view.BeginSend();
        view.EndSend(success: true);
        Assert.Empty(view.Composer.Input.Text);

        view.Attach(202, new MessageTimeline());
        Assert.Equal("二号房间", view.Draft);
        view.Attach(101, new MessageTimeline());
        Assert.Empty(view.Draft);
    });

    [Fact]
    public Task DetachingTheAccountDropsAllDraftsAndMessages() => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        view.Composer.Input.Text = "甲";
        view.Attach(202, MixedFeed());
        view.Composer.Input.Text = "乙";

        view.Attach(0, new MessageTimeline());

        Assert.Empty(view.Composer.Input.Text);
        Assert.Empty(view.Feed.Items);
        view.Attach(101, new MessageTimeline());
        Assert.Empty(view.Draft);
        view.Attach(202, new MessageTimeline());
        Assert.Empty(view.Draft);
    });

    [Fact]
    public Task CompactModeRestoresMixedFeedAndKeepsComposerVisible() => host.RunAsync(() =>
    {
        ChatView view = CreateView(MixedFeed());
        AppSettings settings = new()
        { FontSize = 16, ShowTime = true };
        view.Composer.Input.Text = "未发送";
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        ChatLine gift = Assert.Single(Lines(view));
        Assert.Equal("鲜花", gift.Text);
        Assert.Equal("× 3", gift.Count);
        view.Tabs[FeedGroup.SuperChat].IsChecked = true;
        Assert.Equal("¥ 30", Assert.Single(Lines(view)).Price);

        view.Configure(settings, compact: true);

        Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.Equal(15d, view.Feed.FontSize);
        Assert.Equal(["晚上好", "鲜花", "加油"], Lines(view).Select(line => line.Text));
        view.Compose();
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.Equal("未发送", view.Composer.Input.Text);

        view.Configure(settings, compact: false);
        Assert.Equal(Visibility.Visible, view.Tabs.Visibility);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.Equal(16d, view.Feed.FontSize);
        Assert.True(Assert.IsType<ChatViewModel>(view.DataContext).ShowTime);
    });

    [Fact]
    public Task CompactComposerSurvivesAlertsEscapeSendingAndRoomSwitching() => host.RunAsync(() =>
    {
        ChatView view = CreateView(MixedFeed());
        view.Configure(new AppSettings(), compact: true);
        view.Status(true, true, "连接断开");
        view.Measure(new Size(238, 120));
        view.Arrange(new Rect(0, 0, 238, 120));
        view.UpdateLayout();
        Assert.True(view.Composer.Input.ActualWidth > 100);
        Assert.Equal(35, view.Composer.Send.ActualHeight);
        Assert.True(view.Composer.TranslatePoint(new Point(0, 36), view).Y <= 120);
        Assert.True(view.Messages.ActualHeight > 0);
        Click(view.Composer.EmojiButton);
        Assert.True(view.CloseComposer());
        Assert.False(view.CloseComposer());
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);

        view.Composer.Input.Text = "发送";
        view.BeginSend();
        view.EndSend(success: true);
        Assert.Empty(view.Draft);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        view.Attach(202, MixedFeed());
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
    });

    [Fact]
    public Task InputOnlyFitsTheMinimumWindowAndEnterSubmitsOneDraft() => host.RunAsync(() =>
    {
        ChatView view = CreateView(MixedFeed());
        Click(view.Composer.EmojiButton);
        view.Configure(new AppSettings(), compact: true, inputOnly: true);
        view.Status(true, true, "连接断开");
        view.Measure(new Size(238, 52));
        view.Arrange(new Rect(0, 0, 238, 52));
        view.UpdateLayout();
        Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
        Assert.Equal(Visibility.Collapsed, view.Messages.Visibility);
        Assert.Equal(Visibility.Collapsed, view.Alert.Visibility);
        Assert.Equal(Visibility.Collapsed, view.Composer.EmojiPanel.Visibility);
        Assert.Equal(Visibility.Visible, view.Composer.EmojiButton.Visibility);
        Assert.Equal(new Thickness(21, 8, 8, 8), view.Composer.Margin);
        Assert.Equal(36, view.Composer.ActualHeight);
        Assert.True(view.Composer.Input.ActualWidth >= 100);
        Assert.Equal(42, view.Composer.Send.ActualWidth);
        Assert.False(view.CloseComposer());
        Click(view.Composer.EmojiButton);
        Assert.Equal(Visibility.Visible, view.Composer.EmojiPanel.Visibility);
        Assert.Same(view.Composer.EmojiButton, view.Composer.EmojiPopup.PlacementTarget);
        var arrange = view.Composer.EmojiPopup.CustomPopupPlacementCallback;
        var positions = arrange(new Size(268, 270), new Size(30, 30), default);
        Assert.Equal(-238, positions[0].Point.X);
        Assert.Equal(-238, positions[1].Point.X);
        Assert.True(positions[0].Point.Y < -270);
        Assert.True(positions[1].Point.Y > 30);
        Assert.True(view.CloseComposer());

        List<string> drafts = new();
        view.SendRequested += _ => drafts.Add(view.Draft);
        view.Composer.Input.Text = "回车发送";
        using HwndSource source = new(new HwndSourceParameters("Composer") { WindowStyle = 0 });
        KeyEventArgs composing = new(Keyboard.PrimaryDevice, source, 0, Key.ImeProcessed)
        {
            RoutedEvent = Keyboard.KeyDownEvent
        };
        view.Composer.Input.RaiseEvent(composing);
        Assert.False(composing.Handled);
        Assert.Empty(drafts);
        KeyEventArgs enter = new(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
        view.Composer.Input.RaiseEvent(enter);
        Assert.True(enter.Handled);
        Assert.Equal(["回车发送"], drafts);
        view.BeginSend();
        view.EndSend(success: true);
        view.Composer.ShowSendConfirmation(true);
        Assert.Empty(view.Composer.Input.Text);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
        Assert.Equal(Visibility.Visible, view.Composer.SentIcon.Visibility);
        Assert.Equal(Visibility.Collapsed, view.Composer.SendIcon.Visibility);
        view.Composer.ShowSendConfirmation(false);
        Assert.Equal(Visibility.Collapsed, view.Composer.SentIcon.Visibility);
        Assert.Equal(Visibility.Visible, view.Composer.SendIcon.Visibility);
    });

    [Fact]
    public Task InputOnlyCatchesUpWithOriginalFilterDraftAndStatusOnReturn() => host.RunAsync(() =>
    {
        MessageTimeline timeline = MixedFeed();
        ChatView view = CreateView(timeline);
        AppSettings settings = new();
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        view.Composer.Input.Text = "草稿";
        view.Configure(settings, compact: true, inputOnly: true);
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小夏", "略过", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.Gift, "小冬", "星星", DateTimeOffset.UnixEpoch));
        view.Status(true, true, "重连中");
        view.Configure(settings, compact: false, inputOnly: true);
        Assert.Equal("鲜花", Assert.Single(Lines(view)).Text);
        view.Configure(settings, compact: false);
        Assert.Equal(["鲜花", "星星"], Lines(view).Select(line => line.Text));
        Assert.Equal("草稿", view.Draft);
        Assert.Equal(Visibility.Visible, view.Tabs.Visibility);
        Assert.Equal(Visibility.Visible, view.Messages.Visibility);
        Assert.Equal(Visibility.Visible, view.Composer.EmojiButton.Visibility);
        Assert.Equal(Visibility.Visible, view.Alert.Visibility);
        Assert.Equal("重连中", view.AlertText.Text);
    });

    [Fact]
    public Task PausedChatKeepsEvictedRowsButRemovesExplicitRecallsEvenWhenStatisticsAreEnabled() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new(2);
        void Add(string id) => timeline.Accept(new(MessageKind.Chat, "小夏", id, DateTimeOffset.UnixEpoch, id));
        Add("1");
        Add("2");
        ChatView view = CreateView(timeline);
        AppSettings settings = new();
        view.TogglePause();
        view.Configure(settings, compact: false, inputOnly: true);
        Add("3");
        Add("4");
        timeline.Accept(new(MessageKind.ChatRecall, "", "", DateTimeOffset.UnixEpoch, "2"));
        settings.SetEventVisible(LiveEventKind.Watched, true);
        view.Configure(settings, compact: false);
        Assert.Equal("1", Assert.Single(Lines(view)).Text);
        Assert.Equal(Visibility.Visible, view.Jump.Visibility);
        Click(view.Jump);
        Assert.Equal(["3", "4"], Lines(view).Select(line => line.Text));
    });

    [Fact]
    public Task HiddenNicknamesKeepOnlyTheNumberOfWinners() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Interaction, "", "天选开奖 · 小夏中奖", DateTimeOffset.Now)
        { Event = LiveEventKind.LotteryAward, TextWithoutNames = "天选开奖 · 1 人中奖" });
        ChatView view = CreateView(timeline);
        view.Configure(new AppSettings { ShowNickname = false }, compact: false);
        view.UpdateLayout();
        MessageText text = Assert.Single(Texts(view.Feed).OfType<MessageText>());
        Assert.Equal("天选开奖 · 1 人中奖", Assert.Single(text.Inlines.OfType<Run>()).Text);
    });

    [Fact]
    public Task ReturningFromInputOnlyPreservesPauseAndTheOriginalSuperChat() => host.RunAsync(() =>
    {
        MessageTimeline timeline = MixedFeed();
        ChatView view = CreateView(timeline);
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.SuperChatRecall, false);
        view.Configure(settings, compact: false);
        view.TogglePause();
        view.Configure(settings, compact: false, inputOnly: true);
        timeline.Accept(new LiveMessage(MessageKind.SuperChatDelete, "", "", DateTimeOffset.UnixEpoch, "sc1"));
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小夏", "补充消息", DateTimeOffset.UnixEpoch));

        view.Configure(settings, compact: false);
        Assert.Equal(["晚上好", "鲜花", "加油"], Lines(view).Select(line => line.Text));
        Assert.Equal(Visibility.Visible, view.Jump.Visibility);
        Assert.Contains("1 条新消息", Assert.IsType<string>(view.Jump.Content));
        Click(view.Jump);
        Assert.Equal(["晚上好", "鲜花", "加油", "补充消息"], Lines(view).Select(line => line.Text));
    });

    [Fact]
    public Task InputOnlyDefersRoomRenderingUntilCompactModeReturns() => host.RunAsync(() =>
    {
        ChatView view = CreateView(MixedFeed());
        AppSettings settings = new();
        view.Composer.Input.Text = "房间一";
        view.Configure(settings, compact: true, inputOnly: true);
        view.Composer.ShowSendConfirmation(true);
        view.Attach(202, MixedFeed());
        Assert.Empty(Lines(view));
        Assert.Empty(view.Draft);
        Assert.Equal(Visibility.Visible, view.Composer.SendIcon.Visibility);
        view.Composer.Input.Text = "房间二";
        view.Attach(101, MixedFeed());
        Assert.Equal("房间一", view.Draft);
        view.Configure(settings, compact: true);
        Assert.Equal(["晚上好", "鲜花", "加油"], Lines(view).Select(line => line.Text));
        Assert.Equal(Visibility.Collapsed, view.Tabs.Visibility);
        Assert.Equal(Visibility.Visible, view.Composer.Visibility);
    });

    [Fact]
    public Task FiltersKeepTranslatedChatAndLateRepliesUntilTheRoomChanges() => host.RunAsync(() =>
    {
        MessageTimeline timeline = MixedFeed();
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小秋", "晚上好", DateTimeOffset.UnixEpoch));
        ChatView view = CreateView(timeline);
        ChatLine first = Lines(view)[0];
        ChatLine last = Lines(view)[^1];
        first.SetTranslation("Good evening", showOriginal: true);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        Assert.Equal(["Good evening", null], Lines(view).Select(line => line.Translation));
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Assert.Equal(MessageKind.Gift, Assert.Single(Lines(view)).Kind);
        last.SetTranslation("Evening!");
        view.Tabs[FeedGroup.SuperChat].IsChecked = true;
        Assert.Equal(MessageKind.SuperChat, Assert.Single(Lines(view)).Kind);
        view.Tabs.All.IsChecked = true;
        Assert.Equal(["Good evening", null, null, "Evening!"], Lines(view).Select(line => line.Translation));
        Assert.True(Lines(view)[0].ShowOriginal);
        Assert.False(Lines(view)[^1].ShowOriginal);
        view.Attach(202, MixedFeed());
        Assert.All(Lines(view), line => Assert.Null(line.Translation));
    });

    [Fact]
    public Task ChangingTheServiceClearsHiddenTranslationsAndFiltersRespectEviction() => host.RunAsync(() =>
    {
        MessageTimeline timeline = new(capacity: 2);
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小夏", "第一句", DateTimeOffset.UnixEpoch));
        ChatView view = CreateView(timeline);
        Assert.Single(Lines(view)).SetTranslation("first");
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        view.ConfigureIncomingTranslation(null, false);
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        Assert.Null(Assert.Single(Lines(view)).Translation);
        Assert.Single(Lines(view)).SetTranslation("first");
        view.Tabs[FeedGroup.SuperChat].IsChecked = true;
        timeline.Accept(new LiveMessage(MessageKind.Gift, "小冬", "鲜花", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小夏", "下一句", DateTimeOffset.UnixEpoch));
        view.Tabs[FeedGroup.Chat].IsChecked = true;
        ChatLine current = Assert.Single(Lines(view));
        Assert.Equal("下一句", current.Text);
        Assert.Null(current.Translation);
    });

    [Fact]
    public Task ChangingRoomWithAFilterSelectedShowsTheNewRoomsExistingMessagesImmediately() => host.RunAsync(() =>
    {
        ChatView view = CreateView(MixedFeed());
        view.Tabs[FeedGroup.Gift].IsChecked = true;
        Assert.Equal("鲜花", Assert.Single(Lines(view)).Text);
        MessageTimeline next = new();
        next.Accept(new LiveMessage(MessageKind.Chat, "小秋", "房间二", DateTimeOffset.UnixEpoch));

        view.Attach(202, next);

        Assert.True(view.Tabs.All.IsChecked);
        Assert.Equal("房间二", Assert.Single(Lines(view)).Text);
        Assert.Equal(Visibility.Collapsed, view.EmptyHint.Visibility);
    });

    [Fact]
    public Task PauseHoldsNewMessagesAndLeavesRecalledScInItsOriginalPosition() => host.RunAsync(() =>
    {
        MessageTimeline timeline = MixedFeed();
        ChatView view = CreateView(timeline);
        // 模拟下一次界面刷新前到达的消息，避免真实窗口和定时等待。
        timeline.Accept(new LiveMessage(MessageKind.Chat, "小冬", "第一条", DateTimeOffset.UnixEpoch));
        timeline.Accept(new LiveMessage(MessageKind.SuperChatDelete, "", "", DateTimeOffset.UnixEpoch, "sc1"));
        view.TogglePause();

        Assert.Equal(["晚上好", "鲜花", "加油"], Lines(view).Select(line => line.Text));
        Assert.Equal(Visibility.Visible, view.Jump.Visibility);
        Assert.Contains("2 条新消息", Assert.IsType<string>(view.Jump.Content));

        timeline.Accept(new LiveMessage(MessageKind.Chat, "小秋", "第二条", DateTimeOffset.UnixEpoch));
        Click(view.Jump);
        ChatLine[] lines = Lines(view);
        ChatLine notice = Assert.Single(lines, line => line.Event == LiveEventKind.SuperChatRecall);
        Assert.Equal("小秋", notice.Nickname);
        Assert.Contains("加油", notice.Text);
        Assert.Equal(["晚上好", "鲜花", "加油", "第一条", "第二条"],
            lines.Where(line => line != notice).Select(line => line.Text));
        Assert.Equal(Visibility.Collapsed, view.Jump.Visibility);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task PendingSendAllowsTypingButNotResubmitting(bool compact, bool inputOnly) => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        view.Configure(new AppSettings(), compact, inputOnly);
        using HwndSource source = new(new HwndSourceParameters("Composer") { WindowStyle = 0 });
        void PressEnter() =>
            view.Composer.Input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter)
            { RoutedEvent = Keyboard.KeyDownEvent });
        List<string> drafts = new();
        view.SendRequested += _ =>
        {
            drafts.Add(view.Draft);
            view.BeginSend();
        };
        view.Composer.Input.Text = "第一条";
        PressEnter();

        Assert.True(view.Composer.Input.IsEnabled);
        Assert.True(view.Composer.Input.IsInputMethodEnabled);
        Assert.False(view.Composer.Input.IsReadOnly);
        Assert.Empty(view.Composer.Input.Text);
        view.Composer.Input.Text = "第二条";
        view.Status(live: true, loggedIn: true);
        PressEnter();
        Click(view.Composer.Send);
        Assert.Equal(["第一条"], drafts);

        view.EndSend(success: true);
        Assert.Equal("第二条", view.Draft);
        PressEnter();
        Assert.Equal(["第一条", "第二条"], drafts);
        view.EndSend(success: true);
        Assert.Empty(view.Draft);
    });

    [Theory]
    [InlineData("新草稿")]
    [InlineData("")]
    public Task FailedSendDoesNotReplaceSubsequentEdits(string next) => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        view.Composer.Input.Text = "第一条";
        view.BeginSend();
        view.Composer.Input.Text = "修改中";
        view.Composer.Input.Text = next;
        view.EndSend(success: false);
        Assert.Equal(next, view.Draft);
    });

    [Fact]
    public Task FailedSendDoesNotInterruptAnUncommittedComposition() => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        view.Composer.Input.Text = "首条";
        view.BeginSend();
        TextComposition composing = new(InputManager.Current, view.Composer.Input, "", TextCompositionAutoComplete.Off);
        view.Composer.Input.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composing)
        { RoutedEvent = TextCompositionManager.PreviewTextInputStartEvent });
        view.EndSend(success: false);
        Assert.Empty(view.Composer.Input.Text);
    });

    [Fact]
    public Task GuestOrBusySendIsBlockedAndFailureRestoresDraftEvenWhenNotLive() => host.RunAsync(() =>
    {
        ChatView view = CreateView();
        int sends = 0;
        view.SendRequested += _ => sends++;
        view.Composer.Input.Text = "准备发送";

        view.Status(live: false, loggedIn: false);
        Assert.False(view.Composer.Input.IsEnabled);
        Assert.False(view.Composer.Send.IsEnabled);
        Click(view.Composer.Send);
        Assert.Equal(0, sends);

        view.Status(live: false, loggedIn: true);
        Click(view.Composer.Send);
        Assert.Equal(1, sends);
        view.BeginSend();
        Assert.False(view.Composer.Input.IsReadOnly);
        Assert.Empty(view.Composer.Input.Text);
        Assert.False(view.Composer.Send.IsEnabled);
        Click(view.Composer.Send);
        Assert.Equal(1, sends);

        view.Status(live: false, loggedIn: true);
        view.EndSend(success: false);
        Assert.False(view.Composer.Input.IsReadOnly);
        Assert.True(view.Composer.Send.IsEnabled);
        Assert.Equal("准备发送", view.Composer.Input.Text);
        Assert.Equal(view.Composer.Input.Text.Length, view.Composer.Input.CaretIndex);
    });
}
