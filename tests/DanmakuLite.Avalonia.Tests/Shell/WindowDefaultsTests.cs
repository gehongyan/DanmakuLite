using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Tests.Themes;
using DanmakuLite.Desktop.Views.Settings;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Models.Layout;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class WindowDefaultsTests(UiHost ui)
{
    [Fact]
    public Task ControlDefaultsYieldToStylesAndLocalValuesWithoutChangingTheirBaseType() => ui.Run(() =>
    {
        SegmentPicker picker = new(["深色", "浅色"], 0, _ => { });
        Assert.Equal(new Thickness(2), picker.Padding);
        Assert.Equal(new CornerRadius(8), picker.CornerRadius);
        Assert.Equal(default, new Border().Padding);

        Style style = new(selector => selector.Is<SegmentPicker>())
        {
            Setters = { new Setter(Border.PaddingProperty, new Thickness(4)) }
        };
        picker.Styles.Add(style);
        using ThemeHost host = new(picker);
        Assert.Equal(Palette.Current.Input.Color, ThemeHost.ColorOf(picker.Background));
        picker.Background = Brushes.Transparent;
        Palette.Apply(Application.Current!, new AppSettings(), true);
        Assert.Equal(Colors.Transparent, ThemeHost.ColorOf(picker.Background));
        picker.ClearValue(Border.BackgroundProperty);
        Assert.Equal(Palette.Current.Input.Color, ThemeHost.ColorOf(picker.Background));
        Assert.Equal(new Thickness(4), picker.Padding);
        picker.Padding = new Thickness(6);
        Assert.Equal(new Thickness(6), picker.Padding);
        picker.ClearValue(Border.PaddingProperty);
        Assert.Equal(new Thickness(4), picker.Padding);
        picker.Styles.Remove(style);
        host.Window.UpdateLayout();
        Assert.Equal(new Thickness(2), picker.Padding);
    });

    [Fact]
    public Task SheetFollowsTheWindowThemeWhileOpen() => ui.RunAsync(async () =>
    {
        using ThemeHost owner = new(new Border(), 800, 640);
        Sheet sheet = new("确认", new TextBlock { Text = "内容" }, "完成") { Validate = () => "请检查输入" };
        Assert.Equal(WindowStartupLocation.CenterOwner, sheet.WindowStartupLocation);
        Assert.False(sheet.ShowInTaskbar);
        Assert.True(sheet.CanResize);
        Assert.Equal(SizeToContent.Height, sheet.SizeToContent);
        Assert.Equal(285, sheet.MinWidth);
        Assert.Equal(140, sheet.MinHeight);
        Assert.Equal(620, sheet.MaxHeight);
        Task<bool> result = sheet.ShowDialog<bool>(owner.Window);
        try
        {
            sheet.UpdateLayout();
            Assert.Equal(395, sheet.ClientSize.Width);
            Button confirm = Assert.Single(sheet.GetVisualDescendants().OfType<Button>(), button => button.IsDefault);
            confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            TextBlock error = Assert.Single(sheet.GetVisualDescendants().OfType<TextBlock>(),
                block => block.Text == "请检查输入");
            Assert.True(error.IsVisible);
            Assert.Equal(Palette.Current.Surface.Color, ThemeHost.ColorOf(sheet.Background));
            Assert.Equal(Palette.Current.Gold.Color, ThemeHost.ColorOf(error.Foreground));
            Palette.Apply(Application.Current!, new AppSettings(), true);
            sheet.UpdateLayout();
            Assert.Equal(Palette.Current.Surface.Color, ThemeHost.ColorOf(sheet.Background));
            Assert.Equal(Palette.Current.Gold.Color, ThemeHost.ColorOf(error.Foreground));
            sheet.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(await result.WaitAsync(TimeSpan.FromSeconds(2)));
        }
        finally
        {
            if (sheet.IsVisible)
            {
                sheet.Close(false);
            }
        }
    });

    [Theory]
    [InlineData(false, 430, 555)]
    [InlineData(true, 476, 584)]
    public Task SheetSizesRespectStylesAndLocalValues(bool customSize, double expectedWidth,
        double expectedMaximumHeight) => ui.Run(() =>
    {
        using ThemeHost owner = new(new Border(), 800, 640);
        Sheet sheet = new("尺寸", new Border(), "完成");
        if (customSize)
        {
            sheet.Width = 476;
            sheet.MaxHeight = 584;
        }
        sheet.Styles.Add(new Style(selector => selector.OfType<Window>())
        {
            Setters =
            {
                new Setter(Window.MinWidthProperty, 300d),
                new Setter(Window.WidthProperty, 430d),
                new Setter(Window.MaxHeightProperty, 555d)
            }
        });
        try
        {
            sheet.Show(owner.Window);
            sheet.UpdateLayout();
            Assert.Equal(300, sheet.MinWidth);
            Assert.Equal(expectedWidth, sheet.ClientSize.Width);
            Assert.Equal(expectedMaximumHeight, sheet.MaxHeight);
        }
        finally
        {
            sheet.Close();
        }
    });

    [Fact]
    public Task TranslationSheetKeepsItsPanelBackgroundWhenThePaletteChanges() => ui.RunAsync(async () =>
    {
        MainWindow owner = new(demo: true, play: false);
        try
        {
            owner.Show();
            await owner.Ready;
            TranslationEditor editor = new(owner.Shell, TranslationArea.Draft);
            Task<TranslationProfile?> editing = editor.EditAsync();
            Window sheet = Assert.Single(owner.OwnedWindows);
            sheet.UpdateLayout();
            Assert.False(sheet.CanResize);
            Assert.Equal(470, sheet.ClientSize.Width);
            Assert.Equal(730, sheet.MaxHeight);
            Assert.Equal(Palette.Current.Panel.Color, ThemeHost.ColorOf(sheet.Background));
            Palette.Apply(Application.Current!, owner.Context.Settings, !Palette.Current.Light);
            sheet.UpdateLayout();
            Assert.Equal(Palette.Current.Panel.Color, ThemeHost.ColorOf(sheet.Background));
            sheet.Close(false);
            Assert.Null(await editing);
        }
        finally
        {
            owner.Close();
            Palette.Apply(Application.Current!, new AppSettings(), false);
        }
    });

    [Fact]
    public Task FloatingPanelKeepsSavedDimensionsWithoutChangingItsOwner() => ui.Run(() =>
    {
        using ThemeHost owner = new(new Border(), 800, 640);
        FloatingPane pane = new(FeedGroup.Rank, 40, 50, 370, 260);
        PanelWindow panel = new(owner.Window, pane, new Border(), "排行");
        try
        {
            panel.Show(owner.Window);
            Assert.False(panel.ShowActivated);
            Assert.False(panel.ShowInTaskbar);
            Assert.False(panel.CanMaximize);
            Assert.False(panel.CanMinimize);
            Assert.True(owner.Window.ShowActivated);
            Assert.True(owner.Window.ShowInTaskbar);
            Assert.Equal(260, panel.MinWidth);
            Assert.Equal(120, panel.MinHeight);
            Assert.Equal(WindowDecorations.None, panel.WindowDecorations);
            Assert.Single(panel.GetVisualDescendants().OfType<Button>(), button => button.Content as string == "收回");
            Assert.Equal(new Size(pane.Width, pane.Height), panel.ClientSize);
            Assert.Equal(WindowTransparencyLevel.Transparent, Assert.Single(panel.TransparencyLevelHint));
            Assert.Equal(Colors.Transparent, ThemeHost.ColorOf(panel.Background));
        }
        finally
        {
            panel.Retire();
        }
    });

    [Fact]
    public Task LeavingSettingsAndMiniModeRestoresStyledMinimums() => ui.RunAsync(async () =>
    {
        MainWindow window = new(demo: true, play: false);
        Assert.Equal(240, window.MinWidth);
        Assert.Equal(160, window.MinHeight);
        Assert.False(window.CanMaximize);
        Assert.True(window.CanMinimize);
        window.Styles.Add(new Style(selector => selector.OfType<Window>())
        {
            Setters = { new Setter(Window.MinWidthProperty, 251d), new Setter(Window.MinHeightProperty, 170d) }
        });
        try
        {
            window.Show();
            await window.Ready;
            Assert.Equal(WindowDecorations.None, window.WindowDecorations);
            Assert.Equal(Colors.Transparent, ThemeHost.ColorOf(window.Background));
            window.Shell.Navigate(Screen.Settings);
            Assert.Equal(338, window.MinWidth);
            Assert.Equal(298, window.MinHeight);
            window.Shell.Back();
            Assert.Equal(251, window.MinWidth);
            Assert.Equal(170, window.MinHeight);
            window.Shell.Show(Screen.Chat, true);
            Assert.Equal(54, window.MinHeight);
            window.Shell.Back();
            Assert.Equal(251, window.MinWidth);
            Assert.Equal(170, window.MinHeight);
        }
        finally
        {
            window.Close();
        }
    });
}
