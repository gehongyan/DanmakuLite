namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class GroupEditor
{
    private readonly TextBox _name = new() { PlaceholderText = "分组名称", MaxLength = EventGroup.MaxNameLength };
    private readonly CheckBox _keep = new() { Content = "同时保留在原分类", IsChecked = true };
    private readonly CheckBox _enable = new() { Content = "同时开启所选事件的订阅", IsChecked = true };
    private readonly Dictionary<LiveEventKind, CheckBox> _events = [];
    private readonly AppSettings _settings;
    private readonly FeedGroup _id;
    private readonly Sheet _dialog;

    internal GroupEditor(AppSettings settings, FeedGroup id, EventGroup? existing)
    {
        _settings = settings;
        _id = id;
        _name.Text = existing?.Name;
        _keep.IsChecked = existing?.KeepOriginal ?? true;
        _enable.IsChecked = existing == null;
        StackPanel body = Ui.Stack(6, _name, _keep, _enable, Ui.Rule());
        foreach (IGrouping<string, LiveEventKind> kinds in Enum.GetValues<LiveEventKind>()
            .Where(LiveEventOptions.HasReadMode).GroupBy(LiveEventOptions.Group))
        {
            body.Children.Add(Ui.Text(kinds.Key, "section"));
            WrapPanel list = new();
            foreach (LiveEventKind kind in kinds)
            {
                CheckBox check = new()
                {
                    Content = LiveEventOptions.Label(kind),
                    IsChecked = existing?.Events.Contains(kind) == true,
                    Width = 182
                };
                _events[kind] = check;
                list.Children.Add(check);
            }
            body.Children.Add(list);
        }

        _dialog = new Sheet(existing == null ? "新建事件分组" : "编辑事件分组", body, "保存")
        {
            Width = 444,
            Validate = Validate
        };
    }

    private string? Validate()
    {
        string name = _name.Text?.Trim() ?? "";
        if (!EventGroup.IsValidName(name))
        {
            return $"请填写 1–{EventGroup.MaxNameLength} 字的分组名";
        }

        if (name == "全部" || EventGroup.BuiltIn.Any(item => item.Name == name)
            || _settings.ChatLayout.Groups.Any(group => group.Id != _id && group.Name == name))
        {
            return "分组名已被使用";
        }
        return _events.Values.Any(check => check.IsChecked == true) ? null : "请至少选择一个事件";
    }

    internal async Task<bool> ShowAsync(Window owner)
    {
        if (!await _dialog.ShowDialog<bool>(owner))
        {
            return false;
        }
        LiveEventKind[] selected = _events.Where(item => item.Value.IsChecked == true)
            .Select(item => item.Key).ToArray();
        EventGroup group = new(_id, _name.Text!.Trim(), selected, _keep.IsChecked == true);
        _settings.ChatLayout = _settings.ChatLayout.SaveGroup(group);
        if (_enable.IsChecked == true)
        {
            foreach (LiveEventKind kind in selected)
            {
                _settings.SetEventVisible(kind, true);
            }
        }
        return true;
    }
}
