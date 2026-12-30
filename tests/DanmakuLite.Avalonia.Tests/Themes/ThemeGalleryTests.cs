using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class ThemeGalleryTests(UiHost ui)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MessageAndToolbarActionsKeepTheRightFillThroughPress(bool light) => ui.Run(() =>
    {
        UniformGrid matrix = new() { Rows = 7, Columns = 3 };
        for (int row = 0; row < matrix.Rows; row++)
        {
            for (int state = 0; state < matrix.Columns; state++)
            {
                Button button = ActionButton(row);
                button.VerticalAlignment = VerticalAlignment.Center;
                button.HorizontalAlignment = HorizontalAlignment.Center;
                matrix.Children.Add(button);
            }
        }
        using ThemeHost host = new(matrix, 630, 294, light);
        for (int i = 0; i < matrix.Children.Count; i++)
        {
            int row = i / 3;
            int state = i % 3;
            Control button = matrix.Children[i];
            Border body = ThemeHost.Part<Border>(button, "Body");
            var original = ThemeHost.ColorOf(body.Background);
            IPseudoClasses states = button.Classes;
            states.Set(":pointerover", state > 0);
            states.Set(":pressed", state == 2 && button.IsEnabled);
            if (row is >= 2 and <= 5)
            {
                var expected = state switch
                {
                    2 => Palette.Current.PressedPanel.Color,
                    1 when row == 3 => Palette.Current.GoldPanel.Color,
                    1 => Palette.Current.AccentPanel.Color,
                    _ => Avalonia.Media.Colors.Transparent
                };
                Assert.Equal(expected, ThemeHost.ColorOf(body.Background));
                Assert.Equal(state == 2 ? 0.8 : 1, button.Opacity);
                Assert.Equal(1, body.Opacity);
                continue;
            }

            bool filled = row == 1;
            double opacity = state switch
            {
                1 when filled => .88,
                2 when button.IsEnabled => .8,
                _ => 1
            };
            Assert.Equal(opacity, body.Opacity);
            var fill = state > 0 && !filled && button.IsEnabled ? Palette.Current.AccentPanel.Color : original;
            Assert.Equal(fill, ThemeHost.ColorOf(body.Background));
        }
        UiHost.Render(host.Window, light ? "actions-light" : "actions");
    });

    private static Button ActionButton(int row)
    {
        if (row < 2)
        {
            Button icon = Ui.Icon(row == 0 ? "\uE713" : "\uE718", "操作", () => { });
            icon.Classes.Set("active", row == 1);
            return icon;
        }
        if (row < 4)
        {
            Button pin = RowActions.PinButton(static () => { });
            pin.Classes.Set("pinned", row == 3);
            pin.Width = 30;
            pin.Height = 32;
            return pin;
        }
        if (row < 6)
        {
            Button read = Ui.Button("已读", () => { }, "ack");
            read.Classes.Add("receipt");
            read.Classes.Set("marked", row == 5);
            read.Width = 52;
            read.Height = 32;
            return read;
        }
        Button clear = Ui.Button("一键已读", () => { }, "read-action");
        clear.IsEnabled = false;
        return clear;
    }

    // 同一帧并排检查常态、指针悬停和按下。真实输入与释放行为见 ButtonThemeTests。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task FeedbackDoesNotMoveTheContentOrChangeTheHitArea(bool light) => ui.Run(() =>
    {
        UniformGrid matrix = new() { Rows = 7, Columns = 3 };
        for (int row = 0; row < matrix.Rows; row++)
        {
            for (int state = 0; state < matrix.Columns; state++)
            {
                Button item = row switch
                {
                    0 => Ui.Button("设置", () => { }),
                    1 => Ui.Button("进入", () => { }, "primary"),
                    2 => Ui.Button("刷新", () => { }, "link"),
                    3 => new CheckBox { Content = "窗口置顶", IsChecked = false },
                    4 => new CheckBox { Content = "高对比度文字", IsChecked = true },
                    5 => Ui.Button("深色", () => { }, "segment"),
                    _ => Ui.Button("跟随系统", () => { }, "segment")
                };
                item.Classes.Set("active", row == 5);
                item.Width = 164;
                item.VerticalAlignment = VerticalAlignment.Center;
                matrix.Children.Add(item);
            }
        }
        using ThemeHost host = new(matrix, 630, 294, light);
        Rect[] before = matrix.Children.Select(item => item.Bounds).ToArray();
        for (int i = 0; i < matrix.Children.Count; i++)
        {
            IPseudoClasses states = matrix.Children[i].Classes;
            states.Set(":pointerover", i % 3 > 0);
            states.Set(":pressed", i % 3 == 2);
        }
        UiHost.Render(host.Window, light ? "gallery-light" : "gallery");
        Assert.Equal(before, matrix.Children.Select(item => item.Bounds));
        Assert.Equal(6, matrix.GetVisualDescendants().OfType<Ellipse>().Count(dot => dot.Name == "Dot"));
    });
}
