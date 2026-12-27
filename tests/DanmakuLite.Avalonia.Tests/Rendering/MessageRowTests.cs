using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessageRowTests(UiHost ui)
{
    [Theory]
    [InlineData(460, 14, false)]
    [InlineData(280, 14, false)]
    [InlineData(218, 18, true)]
    public Task RichRowsMeasureAndWrapOnResize(int width, int fontSize, bool light) => ui.Run(() =>
    {
        AppSettings settings = new() { FontSize = fontSize };
        settings.SwitchPreset(DisplayPreset.Streamer);
        Palette.Apply(Application.Current!, settings, light);
        StackPanel list = new() { Margin = new Thickness(8) };
        Window window = new() { Width = width, Height = 850, Content = list, Background = Palette.Current.Surface };
        Palette.SetTextRendering(window);
        using ImageCache images = new(true);
        ChatViewModel model = new();
        model.ApplyDisplay(settings, false);
        RowHost host = new(images, new DesktopActions(window, _ => { }), model, _ => { }, _ => { });
        for (int i = 0; i < 12; i++)
        {
            LiveMessage message = SampleMessages.At(i);
            ChatLine line = new(new TimelineEntry(i + 1, message), SampleRoom.First)
            {
                ReadMode = settings.GetReadMode(message.Category!.Value)
            };
            list.Children.Add(new MessageRow(host) { DataContext = line });
        }

        try
        {
            window.Show();
            UiHost.Render(window, $"messages-{width}");
            double height = list.Children.Sum(row => row.Bounds.Height);
            Assert.All(list.Children, row => Assert.InRange(row.Bounds.Height, fontSize, 300));
            window.Width = width * 2;
            window.UpdateLayout();
            Assert.True(list.Children.Sum(row => row.Bounds.Height) <= height);
            window.Width = width;
            window.UpdateLayout();
            Assert.Equal(height, list.Children.Sum(row => row.Bounds.Height), 1);
        }
        finally
        {
            window.Close();
            Palette.Apply(Application.Current!, new AppSettings(), false);
        }
    });
}
