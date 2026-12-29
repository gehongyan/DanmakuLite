using System.Xml.Linq;
using Avalonia.Media;
using DanmakuLite.Desktop.Controls;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class PaletteTests(UiHost ui)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task EveryDefaultBrushMatchesTheWpfResource(bool light) => ui.Run(() =>
    {
        using ThemeHost host = new(new Border(), light: light);
        string name = light ? "Reference.Light" : "Reference.Dark";
        using Stream reference = typeof(PaletteTests).Assembly.GetManifestResourceStream(name)!;
        XElement dictionary = XElement.Load(reference);
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XElement[] brushes = dictionary.Elements().Where(e => e.Name.LocalName == "SolidColorBrush").ToArray();
        Assert.NotEmpty(brushes);
        foreach (XElement brush in brushes)
        {
            string key = brush.Attribute(xaml + "Key")!.Value;
            Color expected = Color.Parse(brush.Attribute("Color")!.Value);
            Color actual = ColorOf(Application.Current!.Resources[key] as IBrush);
            Assert.True(expected == actual, $"{key} 应为 {expected}，实际为 {actual}。");
        }
    });

    [Fact]
    public Task ExistingControlsFollowCustomPaletteChangesAndReturnToTheirDefaults() => ui.Run(() =>
    {
        Button button = Ui.Button("进入", () => { }, "primary");
        using ThemeHost host = new(button);
        AppSettings settings = new()
        {
            DarkColors = new ThemeColors("#123456", "#DDDDDD", "#BBAA99", "#F8F8F8", "#123412")
        };
        Application app = Application.Current!;
        Assert.True(Palette.Apply(app, settings, false));
        Palette p = Palette.Current;
        Assert.Equal(Color.Parse("#FC123456"), p.Panel.Color);
        Assert.Equal(Color.Parse("#14DDDDDD"), p.Input.Color);
        Assert.Equal(Color.Parse("#BEBBAA99"), p.InactiveRead.Color);
        Assert.Equal(Color.Parse("#37F8F8F8"), p.PressedPanel.Color);
        Assert.Equal(Color.Parse("#40123412"), p.PendingPanel.Color);
        Assert.Equal(Colors.White, p.OnGold.Color);
        Assert.Equal(Colors.Black, ColorOf(button.Foreground));
        Assert.Equal(p.Mint.Color, ColorOf(Part<Border>(button, "Body").Background));
        Assert.False(Palette.Apply(app, settings, false));
        Assert.True(Palette.Apply(app, settings, true));
        Assert.Equal(Color.Parse("#006B59"), ColorOf(button.Background));
        Assert.Equal(Colors.White, ColorOf(button.Foreground));
    });
}
