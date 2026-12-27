using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class ToolbarEditor(DesktopShell shell)
{
    private readonly StackPanel _body = Ui.Stack(4);
    private AppSettings Settings => shell.Settings;
    private static readonly string[] Labels = ["显示", "悬停", "收纳"];

    internal Control Build()
    {
        Render();
        return _body;
    }

    private void Render()
    {
        _body.Children.Clear();
        for (int i = 0; i < Settings.Toolbar.Length; i++)
        {
            _body.Children.Add(Row(i));
        }
        _body.Children.Add(Ui.Button("恢复默认快捷按钮", () =>
        {
            Settings.Toolbar = Settings.DefaultToolbar;
            Changed();
        }, "link"));
    }

    private Control Row(int index)
    {
        ToolbarItem item = Settings.Toolbar[index];
        Button? run = null;
        run = Ui.Icon(WindowCommands.Icon(item.Action), $"执行{item.Label}",
            () => shell.Commands.Invoke(item.Action, run!));
        run.IsEnabled = shell.Commands.Enabled(item.Action);
        Button? visibility = null;
        visibility = Ui.Button(Labels[(int)item.Visibility], () =>
        {
            Ui.OpenMenu(visibility!, Enum.GetValues<ToolbarVisibility>().Select(value =>
                Ui.Menu(Labels[(int)value], () =>
                {
                    Settings.Toolbar[index] = item with { Visibility = value };
                    Changed();
                }, item.Visibility == value ? "\uE73E" : null)), true);
        }, "soft");
        visibility.MinWidth = 58;
        Button up = Ui.Icon("\uE74A", "上移", () => Move(index, index - 1));
        Button down = Ui.Icon("\uE74B", "下移", () => Move(index, index + 1));
        up.IsEnabled = index > 0;
        down.IsEnabled = index + 1 < Settings.Toolbar.Length;
        Grid row = Ui.Row("Auto,*,Auto,Auto,Auto", run, Ui.Text(item.Label), visibility, up, down);
        row.ColumnSpacing = 3;
        return row;
    }

    private void Move(int from, int to)
    {
        ToolbarItem[] items = Settings.Toolbar;
        (items[from], items[to]) = (items[to], items[from]);
        Changed();
    }

    private void Changed()
    {
        shell.Header.Configure();
        shell.ScheduleSave();
        Render();
    }
}
