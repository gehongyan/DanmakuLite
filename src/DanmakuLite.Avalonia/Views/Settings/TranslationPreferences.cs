using DanmakuLite.Desktop.Shell;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class TranslationPreferences(DesktopShell shell)
{
    private readonly Dictionary<TranslationArea, Button> _buttons = [];

    internal Control Build()
    {
        StackPanel areas = Ui.Stack(0, Fields.Title("翻译"));
        foreach (TranslationArea area in Enum.GetValues<TranslationArea>())
        {
            string title = TranslationManager.Label(area);
            Button button = Ui.Button("", () => _ = EditAsync(area), "link");
            button.MinHeight = button.Height = 28;
            Avalonia.Automation.AutomationProperties.SetName(button, $"设置{title}翻译");
            _buttons.Add(area, button);
            areas.Children.Add(Fields.Line(title, button));
        }
        Update();
        areas.Children.Add(Fields.Rule(4, 5));
        return areas;
    }

    private void Update()
    {
        foreach ((TranslationArea area, Button button) in _buttons)
        {
            TranslationOptions options = shell.Translations.Profile.For(area);
            string mode = TranslationEditor.Name(options.Mode);
            button.Content = options.Mode == TranslationMode.Off ? "关闭 · 设置" : $"{mode} · {options.Target}";
        }
    }

    private async Task EditAsync(TranslationArea area)
    {
        TranslationEditor editor = new(shell, area);
        if (await editor.EditAsync() is { } next && !shell.ClosingDown
            && await shell.Translations.SaveAsync(shell.Window, area, next, shell.Toast))
        {
            Update();
            shell.Toast("已保存翻译设置");
        }
    }
}
