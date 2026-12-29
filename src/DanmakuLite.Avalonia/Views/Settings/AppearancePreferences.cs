using System.Globalization;
using Avalonia.Automation;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class AppearancePreferences(DesktopShell shell)
{
    private AppSettings Settings => shell.Settings;
    private readonly ContrastSample _sample = new();

    internal Control Build(CheckBox pin)
    {
        Button edit = Ui.Button("自定义配色", () => _ = EditAsync(), "link");
        edit.FontSize = 12;
        edit.HorizontalAlignment = HorizontalAlignment.Left;
        edit.Margin = new Thickness(9, 0, 0, 0);
        pin.Width = 100;
        pin.Height = 28;
        pin.FontSize = 12;
        Grid header = Ui.Row("Auto,*,Auto", Fields.Title("外观", 0, 0), edit, pin);
        header.Margin = new Thickness(0, 8, 0, 4);

        SegmentPicker choices = new(["深色", "浅色", "跟随系统", "跟随背景"],
            (int)Settings.Theme switch { 2 => 3, 3 => 2, var i => i },
            index =>
            {
                Settings.Theme = index switch
                {
                    2 => WindowTheme.FollowSystem,
                    3 => WindowTheme.FollowBackground,
                    _ => (WindowTheme)index
                };
                Changed();
            }, 28);
        choices.WrapBelow(290, 2);
        choices.Margin = new Thickness(0, 0, 0, 6);
        SegmentPicker motion = new(["关闭", "自动", "强制开启"], (int)Settings.AnimationMode, index =>
        {
            Settings.AnimationMode = (AnimationMode)index;
            Changed(false);
        }, 26, 12);
        Grid animations = Ui.Row("*,3*", Ui.Text("动画效果"), motion);
        animations.ColumnDefinitions[0].MaxWidth = 90;
        ToolTip.SetTip(animations, "统一控制控件反馈、标题栏展开、面板淡入和标签切换。");

        return Ui.Stack(0, header, choices,
            Range("背景不透明度", 0, 100, Settings.Opacity, "%", v => Settings.Opacity = v),
            Range("前景不透明度", 5, 100, Settings.ForegroundOpacity, "%", v => Settings.ForegroundOpacity = v),
            Range("弹幕字号", 12, 19, Settings.FontSize, " px", v => Settings.FontSize = v),
            Contrast(), animations, Fields.Rule(6));
    }

    private async Task EditAsync()
    {
        ColorEditor editor = new(Palette.Current.Light, Settings.DarkColors, Settings.LightColors);
        if (await editor.EditAsync(shell.Window) && !shell.ClosingDown)
        {
            Settings.DarkColors = editor.Dark;
            Settings.LightColors = editor.Light;
            Changed();
        }
    }

    private Control Contrast()
    {
        CheckBox contrast = Fields.Toggle("", Settings.HighContrast, enabled =>
        {
            Settings.HighContrast = enabled;
            Changed();
        });
        contrast.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetName(contrast, "高对比文字");
        Border sample = new()
        {
            CornerRadius = new CornerRadius(5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(9, 3),
            Background = new LinearGradientBrush
            {
                StartPoint = RelativePoint.TopLeft,
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#192739"), 0.5),
                    new GradientStop(Color.Parse("#EFF3F8"), 0.5)
                }
            },
            Child = _sample
        };
        UpdateSample();
        Grid row = new()
        {
            Margin = new Thickness(0, 0, 0, 2),
            Children = { Ui.Text("高对比文字"), sample, contrast }
        };
        ToolTip.SetTip(row, "深色模式加黑边，浅色模式加白边。文字、图标和描边都跟随前景不透明度。");
        return row;
    }

    private void UpdateSample()
    {
        _sample.Opacity = Settings.ForegroundOpacity / 100d;
        _sample.ShowOutline = Settings.HighContrast;
        _sample.InvalidateVisual();
    }

    private Grid Range(string title, int min, int max, int value, string suffix, Action<int> set)
    {
        Slider slider = new()
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            IsSnapToTickEnabled = true,
            TickFrequency = 1,
            SmallChange = 1,
            LargeChange = max > 20 ? 5 : 1,
            VerticalAlignment = VerticalAlignment.Center
        };
        TextBlock current = Ui.Text(value.ToString(CultureInfo.InvariantCulture) + suffix, "mint");
        current.TextAlignment = TextAlignment.Right;
        slider.ValueChanged += (_, e) =>
        {
            int next = (int)Math.Round(e.NewValue);
            current.Text = next.ToString(CultureInfo.InvariantCulture) + suffix;
            set(next);
            Changed(reconfigure: max == 19);
        };
        AutomationProperties.SetName(slider, title);
        Grid row = Ui.Row("78,*,50", Ui.Text(title), slider, current);
        row.Height = 31;
        return row;
    }

    private void Changed(bool reconfigure = true)
    {
        shell.Window.ApplyAppearance();
        UpdateSample();
        if (reconfigure)
        {
            shell.ConfigureChat();
        }
        shell.Header.Refresh();
        shell.ScheduleSave();
    }
}
