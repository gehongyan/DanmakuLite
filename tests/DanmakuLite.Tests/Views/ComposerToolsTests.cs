using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Controls;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Tests.Shared;
using DanmakuLite.ViewModels;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ComposerToolsTests(WpfTestHost host)
{
    [Fact]
    public Task DisabledToolsLeaveRoomForTheDraftWithoutBypassingTheLimit() => host.RunAsync(() =>
    {
        using ComposerSession session = new ComposerStub().Open();
        ChatComposer editor = Create(session);
        editor.SetInputOnly(true);
        editor.ConfigureDraftTranslation((text, _) => Task.FromResult(text), false);
        editor.Input.Text = "保留草稿";
        Border page = Frame(editor);
        Layout(page, 236);
        double before = editor.Input.ActualWidth;
        editor.ApplyOptions(new()
        {
            Medal = false,
            Like = false,
            Counter = false,
            Style = false,
            Emoji = false,
            Translation = false
        });
        Layout(page, 236);
        Assert.True(editor.Input.ActualWidth > before);
        Assert.Equal("保留草稿", editor.Input.Text);
        Assert.Equal(Visibility.Collapsed, editor.MoreButton.Visibility);
        Assert.Equal(Visibility.Collapsed, editor.CompactLength.Visibility);
        Assert.Equal(Visibility.Collapsed, editor.EmojiButton.Visibility);
        Assert.Equal(Visibility.Collapsed, editor.TranslateDraft.Visibility);
        editor.SetLengthLimit(4);
        Assert.False(editor.Send.IsEnabled);
        Assert.Equal(Visibility.Visible, editor.OverLimit.Visibility);
        editor.ApplyOptions(new());
        Layout(page, 236);
        Assert.Equal(Visibility.Visible, editor.MoreButton.Visibility);
        Assert.Equal(Visibility.Visible, editor.CompactLength.Visibility);
    });

    [Theory]
    [InlineData(212, true, true)]
    [InlineData(212, true, false)]
    [InlineData(308, false, false)]
    [InlineData(430, false, true)]
    public Task ToolbarSharesTheFieldWithoutCoveringTheDraft(int width, bool mini, bool translate) =>
        host.RunAsync(() =>
        {
            ComposerStub api = new();
            using ComposerSession session = api.Open();
            ChatComposer editor = Create(session);
            editor.SetInputOnly(mini);
            if (translate)
            {
                editor.ConfigureDraftTranslation((text, _) => Task.FromResult(text), false);
            }
            editor.Input.Text = "今晚好";
            Border page = Frame(editor);
            Layout(page, width + 24);
            Save(page, $"wpf-composer-{width}-{translate}");
            Assert.True(editor.Input.ActualWidth >= 65, $"输入区实际宽度 {editor.Input.ActualWidth}");
            Assert.Equal(36, editor.ActualHeight);
            Assert.Equal(!mini || !translate, editor.MedalButton.Visibility == Visibility.Visible);
            Assert.Equal(mini, editor.MoreButton.Visibility == Visibility.Visible);
            Assert.Equal(0, api.WallRequests);
            Assert.Equal(0, api.OptionRequests);
            Assert.Equal(0, api.PolicyRequests);
            if (!mini)
            {
                Assert.Equal("星光", Assert.IsType<MedalBadge>(editor.MedalButton.Content).NameText);
                Assert.Equal(Visibility.Visible, editor.LikeButton.Visibility);
                Assert.Equal(Visibility.Visible, editor.StyleButton.Visibility);
            }

            if (!mini)
            {
                Assert.Equal("\uE8E1", editor.LikeButton.Content);
                Assert.True(editor.StyleButton.TranslatePoint(default, page).X
                    < editor.EmojiButton.TranslatePoint(default, page).X);
                Assert.True(editor.EmojiButton.TranslatePoint(default, page).X
                    < editor.LikeButton.TranslatePoint(default, page).X);
                Click(editor.MedalButton);
                ComposerMenu menu = Assert.IsType<ComposerMenu>(editor.ToolsPopup.Child);
                Assert.IsType<MedalPicker>(menu.Body.Content);
                Assert.Equal(1, api.WallRequests);
                Assert.Equal(0, api.OptionRequests);
                Click(editor.StyleButton);
                ComposerMenu style = Assert.IsType<ComposerMenu>(editor.ToolsPopup.Child);
                Assert.NotSame(menu, style);
                Assert.IsType<StylePicker>(style.Body.Content);
                Assert.Equal(1, api.OptionRequests);
            }
            Assert.Equal("今晚好", editor.Input.Text);
            editor.SetLoggedIn(false);
            Assert.Null(editor.ToolsPopup.Child);
            Assert.Equal(Visibility.Collapsed, editor.MedalButton.Visibility);
            Assert.Equal(Visibility.Collapsed, editor.LikeButton.Visibility);
            Assert.Equal(Visibility.Collapsed, editor.StyleButton.Visibility);
        });

    [Fact]
    public Task MenuShowsTheRoomMedalAndSavesOnlyUnlockedChoices() => host.RunAsync(() =>
    {
        ComposerStub api = new();
        using ComposerSession session = api.Open();
        ComposerMenu menu = new(session.Medals);
        menu.Open();
        MedalPicker picker = Assert.IsType<MedalPicker>(menu.Body.Content);
        try
        {
            Border frame = Frame(menu);
            Layout(frame, 350);
            Save(frame, "wpf-medals");
            Assert.Equal("星光", Assert.IsType<MedalBadge>(picker.Current.Content).NameText);
            double height = frame.ActualHeight;
            picker.Search.Text = "柚子";
            Layout(frame, 350);
            Assert.Equal(height, frame.ActualHeight);
            Assert.Single(picker.Items.Items);
            Click(Assert.Single(Children<Button>(picker.Items), button => Equals(button.Content, "佩戴")));
            Assert.Equal([(1L, true)], api.Changes);
            Assert.Equal(1, api.Reads);
            Assert.Equal("夜航", Assert.IsType<MedalBadge>(picker.Current.Content).NameText);

            menu.Detach();
            menu = new ComposerMenu(session.Styles);
            menu.Open();
            StylePicker styles = Assert.IsType<StylePicker>(menu.Body.Content);
            frame = Frame(menu);
            Layout(frame, 350);
            Save(frame, "wpf-styles");
            WrapPanel modes = Assert.Single(styles.Options.Children.OfType<WrapPanel>());
            Assert.False(modes.Children[1].IsEnabled);
            Click(Assert.IsType<Button>(modes.Children[2]));
            DockPanel rowOfColors = styles.Options.Children.OfType<DockPanel>().First();
            WrapPanel colors = Assert.Single(rowOfColors.Children.OfType<WrapPanel>());
            Click(Assert.IsType<Button>(colors.Children[2]));
            Assert.Equal(new DanmakuStyle(0xff7199, 4), session.Styles.Current);
            Assert.Equal([0xff7199], api.Colors);
            Assert.Equal([4], api.Modes);
        }
        finally
        {
            menu.Detach();
        }
    });

    [Fact]
    public Task ReturningToANewRoomClosesThePickerAndReplacesTheMedal() => host.RunAsync(() =>
    {
        ComposerStub api = new();
        using ComposerSession first = api.Open();
        ChatComposer editor = Create(first);
        Border page = Frame(editor);
        Layout(page, 500);
        Click(editor.StyleButton);
        Assert.IsType<ComposerMenu>(editor.ToolsPopup.Child);
        api.Current = new RoomMedals(ComposerStub.Sky, 1, 1);
        using ComposerSession next = api.Open(live: false);
        editor.BindSession(next);
        Assert.Null(editor.ToolsPopup.Child);
        Assert.False(editor.LikeButton.IsEnabled);
        Assert.Equal("夜航", Assert.IsType<MedalBadge>(editor.MedalButton.Content).NameText);
        first.Medals.Apply(new RoomMedals(null, 0, 0));
        Assert.Equal("夜航", Assert.IsType<MedalBadge>(editor.MedalButton.Content).NameText);
    });

    [Fact]
    public Task LargeCatalogVirtualizesAndLoadsTheNextBatchOnScroll() => host.RunAsync(() =>
    {
        ComposerStub api = new();
        api.AddMedals(212);
        using ComposerSession session = api.Open();
        ComposerMenu menu = new(session.Medals);
        menu.Open();
        try
        {
            Border frame = Frame(menu);
            Layout(frame, 350);
            MedalPicker picker = Assert.IsType<MedalPicker>(menu.Body.Content);
            Assert.Equal(50, picker.Items.Items.Count);
            Assert.InRange(Children<ListBoxItem>(picker.Items).Count(), 1, 22);
            Save(frame, "wpf-medals-scroll");
            ScrollViewer viewer = Children<ScrollViewer>(picker.Items).First();
            viewer.ScrollToBottom();
            Layout(frame, 350);
            Assert.Equal(100, picker.Items.Items.Count);
            Assert.InRange(Children<ListBoxItem>(picker.Items).Count(), 1, 22);
            Assert.Equal(2, api.WallRequests);
            Assert.True(viewer.VerticalOffset > 0);
            Assert.Empty(api.Changes);
        }
        finally
        {
            menu.Detach();
        }
    });

    [Fact]
    public Task RoomMedalOverrideDoesNotOpenAPickerOrBlockStyle() => host.RunAsync(() =>
    {
        ComposerStub api = new() { Current = new RoomMedals(ComposerStub.Sky, 1, 0, 10, 20, true) };
        using ComposerSession session = api.Open();
        ChatComposer editor = Create(session);
        Border frame = Frame(editor);
        Layout(frame, 500);
        Save(frame, "wpf-composer-locked");
        Assert.False(editor.MedalButton.IsEnabled);
        var body = Assert.IsType<Border>(editor.MedalButton.Template.FindName("Body", editor.MedalButton));
        Assert.Equal(1, body.Opacity);
        Assert.True(ToolTipService.GetShowOnDisabled(editor.MedalButton));
        Assert.Contains("本房间", Assert.IsType<string>(editor.MedalButton.ToolTip));
        Click(editor.MedalButton);
        Assert.Null(editor.ToolsPopup.Child);
        Assert.Equal(0, api.WallRequests);
        Click(editor.StyleButton);
        Assert.Equal(1, api.OptionRequests);
        editor.ClosePicker();
    });

    private static IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject element = VisualTreeHelper.GetChild(parent, i);
            if (element is T match)
            {
                yield return match;
            }
            foreach (T child in Children<T>(element))
            {
                yield return child;
            }
        }
    }

    private static ChatComposer Create(ComposerSession session)
    {
        ChatComposer editor = new() { DataContext = new ChatViewModel() };
        editor.Attach(101, 10);
        editor.SetLoggedIn(true);
        editor.BindSession(session);
        editor.SetLengthLimit(80);
        return editor;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static Border Frame(UIElement child) => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(18, 31, 48)),
        Padding = new Thickness(12),
        Child = child
    };

    private static void Layout(Border frame, int width)
    {
        frame.Measure(new Size(width, double.PositiveInfinity));
        frame.Arrange(new Rect(0, 0, width, frame.DesiredSize.Height));
        frame.UpdateLayout();
    }

    private static void Save(Border frame, string name)
    {
        if (Environment.GetEnvironmentVariable("DANMAKU_TEST_IMAGES") is not { Length: > 0 } folder)
        {
            return;
        }
        Directory.CreateDirectory(folder);
        RenderTargetBitmap image = new((int)frame.ActualWidth * 2, (int)frame.ActualHeight * 2,
            192, 192, PixelFormats.Pbgra32);
        image.Render(frame);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using FileStream file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
