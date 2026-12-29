using System.Runtime.InteropServices;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Interop;
using DanmakuLite.Desktop.Views.Settings;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class SettingsThemeTests(UiHost ui)
{
    [Fact]
    public void SystemPickerUsesWin64LayoutAndBgrColors()
    {
        Assert.Equal(IntPtr.Size == 8 ? 72 : 36, Marshal.SizeOf<ColorDialogOptions>());
        Color original = Color.Parse("#7CEACB");
        Assert.Equal(0xCBEA7Cu, ColorDialog.ToColorRef(original));
        Assert.Equal(original, ColorDialog.FromColorRef(0xCBEA7C));
    }

    [Fact]
    public Task DisclosureFollowsSectionColorsAndBuildsOnlyOnce() => ui.Run(() =>
    {
        int builds = 0;
        Disclosure section = new("直播事件", () =>
        {
            builds++;
            return Ui.Text("事件");
        });
        using ThemeHost host = new(section);
        Button button = Assert.Single(section.GetVisualDescendants().OfType<Button>());
        TextBlock arrow = Assert.Single(button.GetVisualDescendants().OfType<TextBlock>(),
            label => label.Classes.Contains("chevron"));
        Palette colors = Palette.Current;
        Assert.Equal(0, builds);
        Assert.Equal(colors.Ink.Color, ColorOf(button.Foreground));
        Assert.Equal(colors.Mint.Color, ColorOf(arrow.Foreground));
        Assert.Equal(32, button.Bounds.Height);
        Assert.Equal(new CornerRadius(6), button.CornerRadius);
        Point point = host.Hover(button);
        Assert.Equal(colors.Input.Color, ColorOf(button.Background));
        Assert.Equal(colors.Mint.Color, ColorOf(button.Foreground));
        host.Window.MouseDown(point, MouseButton.Left);
        Assert.Equal(colors.PressedPanel.Color, ColorOf(button.Background));
        Assert.Equal(colors.Ink.Color, ColorOf(arrow.Foreground));
        Assert.Equal(1, Part<Border>(button, "Body").Opacity);
        host.Window.MouseUp(point, MouseButton.Left);
        Assert.Contains("expanded", button.Classes);
        section.Toggle();
        section.Toggle();
        Assert.Equal(1, builds);
    });

    [Fact]
    public Task SegmentKeyboardSkipsDisabledChoicesAndChangesOnce() => ui.Run(() =>
    {
        List<int> changed = [];
        SegmentPicker picker = new(["关闭", "自动", "强制开启"], 0, changed.Add);
        picker[1].IsEnabled = false;
        using ThemeHost host = new(picker);
        Assert.True(picker[0].Focus());
        host.Window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        host.Window.KeyReleaseQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.Equal([2], changed);
        Assert.True(picker[2].IsFocused);
        Assert.Equal(Palette.Current.Mint.Color, ColorOf(picker[2].Background));
        Assert.Equal(Palette.Current.OnMint.Color, ColorOf(picker[2].Foreground));
        Assert.DoesNotContain("active", picker[0].Classes);
    });

    [Fact]
    public Task SettingsMatchWideAndNarrowLayoutsAndRestoreModeDefaults() => ui.RunAsync(async () =>
    {
        MainWindow owner = new(true, false);
        try
        {
            owner.Show();
            await owner.Ready;
            AppSettings settings = owner.Context.Settings;
            settings.Opacity = 80;
            settings.OnTop = true;
            SettingsPage page = new(owner.Shell);
            page.Open();
            using ThemeHost host = new(page, 824, 659);
            Window window = host.Window;
            Assert.Equal(2, page.GetVisualDescendants().OfType<ScrollViewer>().Count());
            UiHost.Render(window, "settings-page");
            await Dispatcher.UIThread.InvokeAsync(() => window.Height = 800);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Button events = Find(window, "直播事件");
            events.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            UiHost.Render(window, "events");
            EventSettingRow chat = page.GetVisualDescendants().OfType<EventSettingRow>().Single(row =>
                row.GetVisualDescendants().OfType<CheckBox>().Any(box => Equals(box.Content, "普通文字弹幕")));
            Button manual = Find(chat, "普通文字弹幕 · 手动");
            manual.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Chat));
            Button restore = chat.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "还原"));
            Assert.True(restore.IsVisible);
            restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(settings.DefaultReadMode(LiveEventKind.Chat), settings.GetReadMode(LiveEventKind.Chat));
            Assert.False(restore.IsVisible);
            page.Width = 284;
            window.UpdateLayout();
            Assert.Single(page.GetVisualDescendants().OfType<ScrollViewer>());
            Assert.Contains("expanded", events.Classes);
            Assert.True(manual.IsEffectivelyVisible);
            page.Width = 824;
            window.UpdateLayout();
            Assert.Contains("expanded", events.Classes);
            Assert.True(manual.IsEffectivelyVisible);
        }
        finally
        {
            owner.Close();
        }
    });

    [Fact]
    public Task ToolbarHandleHighlightsAndMovesOnlyWhenReleased() => ui.RunAsync(async () =>
    {
        MainWindow owner = new(true, false);
        try
        {
            owner.Show();
            await owner.Ready;
            SettingsPage page = new(owner.Shell);
            owner.Context.Settings.OnTop = true;
            owner.Context.Settings.Opacity = 80;
            page.Open();
            using ThemeHost host = new(page, 824, 890);
            Find(page, "快捷按钮").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            host.Window.UpdateLayout();
            UiHost.Render(host.Window, "shortcuts");
            AppSettings settings = owner.Context.Settings;
            ToolbarItem first = settings.Toolbar[0];
            Border grip = page.GetVisualDescendants().OfType<Border>()
                .First(border => border.Classes.Contains("grip"));
            Point origin = host.Hover(grip);
            Assert.Equal(Palette.Current.AccentPanel.Color, ColorOf(grip.Background));
            host.Window.MouseDown(origin, MouseButton.Left);
            Assert.Equal(Palette.Current.PressedPanel.Color, ColorOf(grip.Background));
            Point third = origin + new Point(0, 68);
            host.Window.MouseMove(third, RawInputModifiers.LeftMouseButton);
            Assert.Single(page.GetVisualDescendants().OfType<Grid>(), item => item.Classes.Contains("drop-target"));
            Assert.Equal(first, settings.Toolbar[0]);
            host.Window.MouseUp(third, MouseButton.Left);
            Assert.Equal(first, settings.Toolbar[2]);
            Assert.DoesNotContain(page.GetVisualDescendants().OfType<Grid>(),
                item => item.Classes.Contains("drop-target"));
        }
        finally
        {
            owner.Close();
        }
    });

    private static Button Find(Control root, string label) => root.GetVisualDescendants()
        .OfType<Button>().Single(button => AutomationProperties.GetName(button) == label);
}
