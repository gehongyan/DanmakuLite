using System.Globalization;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class RankItem : UserControl
{
    private readonly TextBlock _number = Ui.Text("");
    private readonly TextBlock _name = Ui.Text("");
    private readonly TextBlock _role = Ui.Text("", "subtle");
    private readonly TextBlock _score = Ui.Text("", "mint");

    internal RankItem(DesktopActions desktop)
    {
        _number.TextAlignment = TextAlignment.Center;
        _score.FontWeight = FontWeight.SemiBold;
        Grid line = Ui.Row("24,*,Auto,Auto", _number, _name, _role, _score);
        line.MinHeight = 32;
        line.Margin = new Thickness(0, 0, 12, 0);
        line.ColumnSpacing = 6;
        Content = line;
        DataContextChanged += (_, _) => Refresh();
        Ui.AttachMenu(this, () => DataContext is RankEntry entry
            ? desktop.MessageMenu(new LiveMessage(MessageKind.Interaction, entry.Name, "", default,
                UserId: entry.UserId), true) : []);
    }

    private void Refresh()
    {
        if (DataContext is not RankEntry entry)
        {
            return;
        }
        _number.Text = entry.Rank.ToString(CultureInfo.InvariantCulture);
        _number.Foreground = entry.Rank <= 3 ? Palette.Current.Gold : Palette.Current.Muted;
        _name.Text = entry.Name;
        _name.FontWeight = entry.Rank <= 3 ? FontWeight.SemiBold : FontWeight.Normal;
        _role.Text = entry.GuardLevel switch { 1 => "总督", 2 => "提督", 3 => "舰长", _ => "" };
        _score.Text = entry.AccompanyDays is { } days ? $"{days} 天" : entry.Score?.ToString("N0") ?? "";
        ToolTip.SetTip(this, $"{entry.Name}  {_role.Text}  {_score.Text}");
    }
}
