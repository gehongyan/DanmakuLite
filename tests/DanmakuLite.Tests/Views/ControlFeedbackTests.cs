using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Effects;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ControlFeedbackTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PressingAndReleasingControlsKeepsTheirGeometryAndRestoresFeedback(bool light) =>
        host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Control feedback") { WindowStyle = 0 });
        StackPanel root = new() { Width = 256, Height = 256 };
        ThemePalette.Apply(root, light);
        Motion.SetMode(root, AnimationMode.Off);
        Button action = new() { Content = "发送", Style = root.RequireResource<Style>("Primary") };
        RadioButton option = new() { Content = "主播", Style = root.RequireResource<Style>("SegmentChoice") };
        ToggleButton section = new() { Content = "消息显示", Style = root.RequireResource<Style>("SettingsSection") };
        CheckBox toggle = new() { Content = "窗口置顶", Height = 30 };
        ButtonBase[] controls = [action, option, section, toggle];
        foreach (ButtonBase control in controls)
        {
            root.Children.Add(control);
        }
        source.RootVisual = root;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

        Border body = Assert.IsType<Border>(action.Template.FindName("Body", action));
        Border choice = Assert.IsType<Border>(option.Template.FindName("Choice", option));
        Border header = Assert.IsType<Border>(section.Template.FindName("Section", section));
        FrameworkElement dot = Assert.IsAssignableFrom<FrameworkElement>(toggle.Template.FindName("Dot", toggle));
        Size[] initial = controls.Select(control => control.RenderSize).ToArray();
        void Press(ButtonBase control, Action check)
        {
            try
            {
                control.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space)
                {
                    RoutedEvent = Keyboard.KeyDownEvent
                });
                Assert.True(control.IsPressed);
                check();
            }
            finally
            {
                control.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space)
                {
                    RoutedEvent = Keyboard.KeyUpEvent
                });
            }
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
