using Avalonia.Input;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Views.Settings;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class SettingsScrollTests(UiHost ui)
{
    [Theory]
    [InlineData(790, 0)]
    [InlineData(790, 1)]
    [InlineData(360, 0)]
    public Task WheelKeepsMovingOverControlsAndGapsUntilTheColumnEnds(int width, int column) =>
        ui.RunAsync(async () =>
        {
            MainWindow window = new(true, false);
            try
            {
                window.Show();
                await window.Ready;
                window.Shell.Navigate(Screen.Settings);
                window.Width = width;
                window.Height = 380;
                await Flush();
                SettingsPage page = Assert.Single(window.GetVisualDescendants().OfType<SettingsPage>());
                foreach (Disclosure section in page.GetVisualDescendants().OfType<Disclosure>().ToArray())
                {
                    section.Toggle();
                }
                await Flush();
                Grid grid = Assert.IsType<Grid>(page.Content);
                ScrollViewer[] columns = grid.Children.OfType<ScrollViewer>().OrderBy(c => c.Bounds.Left).ToArray();
                Assert.Equal(width > 680 ? 2 : 1, columns.Length);
                ScrollViewer panel = columns[column];
                double end = panel.Extent.Height - panel.Viewport.Height;
                Assert.True(end > 200);
                Point gutter = panel.TranslatePoint(new Point(8, 125), window)!.Value;
                Point content = panel.TranslatePoint(new Point(panel.Viewport.Width / 2, 130), window)!.Value;
                for (int i = 0; i < 240 && panel.Offset.Y < end - 0.1; i++)
                {
                    Point point = i % 3 == 2 ? gutter : content;
                    double before = panel.Offset.Y;
                    window.MouseMove(point);
                    window.MouseWheel(point, new Vector(0, -1));
                    window.UpdateLayout();
                    Assert.True(panel.Offset.Y > before,
                        $"wheel {i}, offset {before}/{end}, hit {window.InputHitTest(point)}");
                }
                Assert.Equal(end, panel.Offset.Y, 1);
                Assert.All(columns.Where(c => c != panel), other => Assert.Equal(0, other.Offset.Y));
                window.MouseMove(gutter);
                window.MouseWheel(gutter, new Vector(0, 1));
                window.UpdateLayout();
                Assert.True(panel.Offset.Y < end);

                bool moved = false;
                panel.AddHandler(InputElement.PointerPressedEvent, (_, e) => moved = e.Handled,
                    RoutingStrategies.Tunnel, handledEventsToo: true);
                window.MouseDown(gutter, MouseButton.Left);
                window.MouseUp(gutter, MouseButton.Left);
                Assert.True(moved);
            }
            finally
            {
                window.Close();
            }

            async Task Flush()
            {
                window.UpdateLayout();
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                window.UpdateLayout();
            }
        });
}
