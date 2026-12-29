using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using DanmakuLite.Desktop.Controls;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class ThemeGalleryTests(UiHost ui)
{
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
