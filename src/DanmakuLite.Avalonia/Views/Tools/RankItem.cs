using System.Globalization;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class RankItem : UserControl
{
    private readonly TextBlock _number = Ui.Text("");
    private readonly TextBlock _name = Ui.Text("", wrap: true);
    private readonly TextBlock _role = Ui.Text("");
    private readonly TextBlock _score = Ui.Text("", "mint");
    private readonly Border _position;
    private readonly DockPanel _line;
    private bool _narrow;

    internal RankItem(DesktopActions desktop)
    {
        _number.HorizontalAlignment = HorizontalAlignment.Center;
        _number.FontSize = _score.FontSize = 12;
        _number.FontWeight = _score.FontWeight = _role.FontWeight = FontWeight.SemiBold;
        _number.Classes.Add("rank-number");
        _position = new Border
        {
            Child = _number,
            Classes = { "rank-position" },
            CornerRadius = new CornerRadius(6),
            MinWidth = 29,
            Padding = new Thickness(3, 2),
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _role.FontSize = 11;
        _role.Margin = new Thickness(0, 0, 5, 0);
        _role.Classes.Add("rank-role");
        _score.Margin = new Thickness(5, 0, 0, 0);
        _score.MaxWidth = 80;
        _score.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(_score, Dock.Right);
        _line = new DockPanel
        {
            Margin = new Thickness(0, 3, 6, 3),
            Background = Brushes.Transparent,
            Children = { _position, _score, _role, _name }
        };
        Content = _line;
        DataContextChanged += (_, _) => Refresh();
        Ui.AttachMenu(this, () => DataContext is RankEntry entry
            ? desktop.MessageMenu(new LiveMessage(MessageKind.Interaction, entry.Name, "", default,
                UserId: entry.UserId), true) : []);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // 不用排版后的实际宽度触发二次重排。窄栏先将数值放在底部，姓名占满剩余空间。
        bool narrow = availableSize.Width - _line.Margin.Right < 200;
        if (_narrow != narrow)
        {
            _narrow = narrow;
            DockPanel.SetDock(_score, narrow ? Dock.Bottom : Dock.Right);
        }
        return base.MeasureOverride(availableSize);
    }

    private void Refresh()
    {
        if (DataContext is not RankEntry entry)
        {
            return;
        }
        _position.Classes.Set("leader", entry.Rank == 1);
        _number.Classes.Set("leader", entry.Rank == 1);
        _number.Text = entry.Rank.ToString(CultureInfo.InvariantCulture);
        _name.Text = entry.Name;
        _role.Text = entry.GuardLevel switch { 1 => "总督", 2 => "提督", 3 => "舰长", _ => "" };
        _role.IsVisible = _role.Text.Length > 0;
        _role.Classes.Set("captain", entry.GuardLevel == 3);
        _score.Text = entry.AccompanyDays is { } days ? $"{days} 天" : entry.Score?.ToString() ?? "—";
        ToolTip.SetTip(_name, _name.Text);
        ToolTip.SetTip(_score, _score.Text);
    }
}
