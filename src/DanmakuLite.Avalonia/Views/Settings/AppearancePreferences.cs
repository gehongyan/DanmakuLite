using System.Globalization;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Themes;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class AppearancePreferences(DesktopShell shell)
{
    private AppSettings Settings => shell.Settings;

    internal Control Build()
    {
        Grid choices = Fields.Options(["深色", "浅色", "跟随系统", "跟随背景"],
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
            });
        Grid palettes = Ui.Row("*,*", Colors(false), Colors(true));
        palettes.ColumnSpacing = 8;
        CheckBox pin = Fields.Toggle("窗口置顶", Settings.OnTop, enabled =>
        {
            Settings.OnTop = enabled;
            Changed();
        });
        CheckBox contrast = Fields.Toggle("高对比度文字", Settings.HighContrast, enabled =>
        {
            Settings.HighContrast = enabled;
            Changed();
        });
        return Fields.Section("外观", choices, palettes,
            Range("背景不透明度", 0, 100, Settings.Opacity, "%", v => Settings.Opacity = v),
            Range("前景不透明度", 5, 100, Settings.ForegroundOpacity, "%", v => Settings.ForegroundOpacity = v),
            Range("消息字号", 12, 19, Settings.FontSize, "", v => Settings.FontSize = v),
            Ui.Row("*,*", pin, contrast));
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
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, -7)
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
        return Ui.Row("99,*,41", Ui.Text(title), slider, current);
    }

    private Button Colors(bool light)
    {
        ThemeColors ColorsForMode() => light ? Settings.LightColors : Settings.DarkColors;
        string Name() => ColorPreset.All.FirstOrDefault(p => p.For(light) == ColorsForMode())?.Name ?? "自定义";
        Button button = new() { Classes = { "soft" } };
        button.Click += async (_, _) =>
        {
            ColorEditor editor = new(light, ColorsForMode());
            if (await editor.EditAsync(shell.Window) && !shell.ClosingDown)
            {
                if (light)
                {
                    Settings.LightColors = editor.Colors;
                }
                else
                {
                    Settings.DarkColors = editor.Colors;
                }
                Update();
                Changed();
            }
        };
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        Update();
        return button;

        void Update()
        {
            string mode = light ? "浅色" : "深色";
            Border color = new()
            {
                Background = Palette.Brush(ColorsForMode().Accent, light ? 0x006B59 : 0x7CEACB),
                CornerRadius = new CornerRadius(6),
                Width = 12,
                Height = 12
            };
            button.Content = Ui.Inline(6, color, Ui.Text($"{mode} · {Name()}"), Ui.Glyph("\uE70F", 11));
            Ui.Hint(button, $"编辑{mode}配色");
        }
    }

    private void Changed(bool reconfigure = true)
    {
        shell.Window.ApplyAppearance();
        if (reconfigure)
        {
            shell.ConfigureChat();
        }
        shell.Header.Refresh();
        shell.ScheduleSave();
    }
}
