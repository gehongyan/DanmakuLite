using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Effects;
using DanmakuLite.Models.Settings;
using DanmakuLite.Tests.Views.Feedback;
using DanmakuLite.Themes;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ControlFeedbackTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PressingAndReleasingControlsKeepsTheirGeometryAndRestoresFeedback(bool light) =>
        host.RunAsync(() =>
    {
        StackPanel root = new() { Width = 256, Height = 256 };
        ThemePalette.Apply(root, light);
        Motion.SetMode(root, AnimationMode.Off);
        FeedbackButton action = new() { Content = "发送", Style = root.RequireResource<Style>("Primary") };
        FeedbackRadioButton option = new() { Content = "主播", Style = root.RequireResource<Style>("SegmentChoice") };
        FeedbackToggleButton section = new()
        {
            Content = "消息显示",
            Style = root.RequireResource<Style>("SettingsSection")
        };
        FeedbackCheckBox toggle = new()
        {
            Content = "窗口置顶",
            Height = 30,
            Style = Assert.IsType<Style>(root.FindResource(typeof(CheckBox)))
        };
        ButtonBase[] controls = [action, option, section, toggle];
        foreach (ButtonBase control in controls)
        {
            root.Children.Add(control);
        }
        root.Measure(new Size(root.Width, root.Height));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();

        Border body = Assert.IsType<Border>(action.Template.FindName("Body", action));
        Border choice = Assert.IsType<Border>(option.Template.FindName("Choice", option));
        Border header = Assert.IsType<Border>(section.Template.FindName("Section", section));
        FrameworkElement dot = Assert.IsAssignableFrom<FrameworkElement>(toggle.Template.FindName("Dot", toggle));
        Size[] initial = controls.Select(control => control.RenderSize).ToArray();
        // WPF 处理空格键松开时会检查桌面的鼠标左键。直接驱动控件的受保护状态和
        // 点击逻辑，既能测试真实模板，又不会在测试中捕获用户的鼠标。
        void Press<T>(T control, Action check) where T : ButtonBase, IFeedbackControl
        {
            Size before = control.RenderSize;
            int clicks = 0;
            control.Click += (_, _) => clicks++;
            try
            {
                control.SetPressed(true);
                root.UpdateLayout();
                Assert.True(control.IsPressed);
                Assert.Equal(before, control.RenderSize);
                Assert.Equal(0, clicks);
                check();
            }
            finally
            {
                control.SetPressed(false);
            }
            control.ClickControl();
            Assert.Equal(1, clicks);
            Assert.False(control.IsPressed);
            Assert.False(control.IsMouseCaptured);
        }

        Press(action, () => Assert.InRange(body.Opacity, 0.75, 0.85));
        Assert.Equal(1, body.Opacity);
        Press(option, () => Assert.Same(root.FindResource("PressedPanel"), choice.Background));
        Assert.Same(root.FindResource("Mint"), choice.Background);
        Press(section, () => Assert.Same(root.FindResource("PressedPanel"), header.Background));
        Assert.Equal(Brushes.Transparent, header.Background);
        Press(toggle, () => Assert.True(dot.RenderTransform.Value.M11 < 1));
        Assert.True(dot.RenderTransform.Value.IsIdentity);
        Assert.False(dot.RenderTransform.HasAnimatedProperties);
        Assert.Equal(HorizontalAlignment.Right, dot.HorizontalAlignment);
        root.UpdateLayout();
        Assert.Equal(initial, controls.Select(control => control.RenderSize));
    });
}
