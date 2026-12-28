using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Tests.Views;
using DanmakuLite.Themes;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Themes;

[Collection(nameof(WpfCollection))]
public sealed class CustomPaletteTests(WpfTestHost host)
{
    private static Color BrushColor(FrameworkElement element, string key) =>
        Assert.IsType<SolidColorBrush>(element.FindResource(key)).Color;

    [Fact]
    public Task EveryStyleHasAReadableDarkAndLightVariant() => host.RunAsync(() =>
    {
        Grid target = new();
        ReadOnlySpan<bool> backgrounds = [false, true];
        ReadOnlySpan<string> colorKeys = ["Ink", "Muted", "Mint", "Gold"];
        foreach (ColorPreset preset in ColorPreset.All)
        {
            foreach (bool light in backgrounds)
            {
                ThemeColors colors = preset.For(light);
                ThemePalette.Apply(target, light, colors);
                double background = ThemePalette.Luminance(ThemePalette.Background(light, colors));
                Assert.Equal(light, background > 0.5);
                foreach (string key in colorKeys)
                {
                    double text = ThemePalette.Luminance(BrushColor(target, key));
                    Assert.True((Math.Max(text, background) + 0.05) / (Math.Min(text, background) + 0.05) >= 3,
                        $"{preset.Name} {light} {key}");
                }
            }
        }
    });

    [Fact]
    public Task PressedHandlesUseASoftTintInBothVariantsOfEveryPreset() => host.RunAsync(() =>
    {
        Grid target = new();
        foreach (ColorPreset preset in ColorPreset.All)
        {
            foreach (bool light in new[] { false, true })
            {
                ThemePalette.Apply(target, light, preset.For(light));
                Color hover = BrushColor(target, "AccentPanel");
                Color pressed = BrushColor(target, "PressedPanel");
                Assert.True(pressed.A > hover.A);
                Assert.True(pressed.A <= (light ? 51 : 64));
                Assert.True(pressed.A < BrushColor(target, "AccentLine").A);
                Assert.Equal((hover.R, hover.G, hover.B), (pressed.R, pressed.G, pressed.B));
            }
        }
    });

    [Fact]
    public Task ChangingOneColorDoesNotReplaceTheDraftOrTheOtherTheme() => host.RunAsync(() =>
    {
        ChatView view = new();
        view.Composer.Input.Text = "保留草稿";
        ThemeColors colors = new(Foreground: "#AFE0FA", Accent: "#FFFF00");
        ThemePalette.Apply(view, false, colors);
        Brush brush = view.Composer.Input.Foreground;
        Assert.Equal(WpfColor.Parse(colors.Foreground), Assert.IsType<SolidColorBrush>(brush).Color);
        Assert.Equal(Colors.Black, BrushColor(view, "OnMint"));
        ThemePalette.Apply(view, false, colors with { });
        Assert.Same(brush, view.Composer.Input.Foreground);
        ThemePalette.Apply(view, true, new ThemeColors(Accent: "#101010"));
        Assert.Equal(Colors.White, BrushColor(view, "OnMint"));
        Assert.Equal(WpfColor.Parse(ThemePalette.Defaults(true).Foreground), BrushColor(view, "Ink"));
        ThemePalette.Apply(view, false, ThemeColors.Default);
        Assert.Empty(view.Resources.MergedDictionaries);
        Assert.Equal(Colors.White, BrushColor(view, "Ink"));
        Assert.Equal("保留草稿", view.Draft);
    });

    [Fact]
    public Task EditorPreviewsWithoutMutatingSettingsAndResetsOnlySelectedTheme() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { Theme = WindowTheme.FollowSystem };
        PaletteWindow editor = new(settings, light: false);
        try
        {
            editor.TextColor.HexCode.Text = "zzzzzz";
            Assert.False(editor.Save.IsEnabled);
            Assert.False(editor.Light.IsEnabled);
            Assert.True(editor.ResetColors.IsEnabled);
            Assert.Equal(ThemeColors.Default, editor.DarkColors);
            editor.TextColor.HexCode.Text = "ddee00";
            Assert.True(editor.Save.IsEnabled);
            Assert.Equal("#DDEE00", editor.DarkColors.Foreground);
            Assert.Equal(WpfColor.Parse("#DDEE00"), BrushColor(editor.Sample, "Ink"));
            editor.Light.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Button button = (Button)editor.Presets.Children[2];
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(ColorPreset.All[2].Light, editor.LightColors);
            editor.ResetColors.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(ThemeColors.Default, editor.LightColors);
            Assert.Equal("#DDEE00", editor.DarkColors.Foreground);
            Assert.Equal(WindowTheme.FollowSystem, settings.Theme);
            Assert.Equal(ThemeColors.Default, settings.DarkColors);
            Assert.Equal(ThemeColors.Default, settings.LightColors);
        }
        finally
        {
            editor.Close();
        }
    });

    [Fact]
    public Task InvalidChannelFallsBackIndividuallyAndColorsSurvivePresetResetAndRestart() => host.RunAsync(() =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("DanmakuLite-");
        try
        {
            LocalStore store = new(folder.FullName);
            File.WriteAllText(Path.Combine(folder.FullName, "settings.json"), """
                {"DarkColors":{"Foreground":"#FACE00","Background":"#00112233","Accent":12},
                 "LightColors":false,"FontSize":17}
                """);
            AppSettings settings = store.ReadSettings();
            Assert.Equal(17, settings.FontSize);
            Assert.Equal(new ThemeColors(Foreground: "#FACE00"), settings.DarkColors);
            Assert.Equal(ThemeColors.Default, settings.LightColors);
            settings.LightColors = ColorPreset.All[3].Light;
            settings.SwitchPreset("主播");
            settings.ResetPreset();
            store.SaveSettings(settings);
            AppSettings restored = store.ReadSettings();
            Assert.Equal(settings.LightColors, restored.LightColors);
            Assert.Equal("#FACE00", restored.DarkColors.Foreground);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });
}
