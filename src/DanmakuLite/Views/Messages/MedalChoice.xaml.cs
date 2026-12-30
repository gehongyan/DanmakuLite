using System.Windows.Automation;
using DanmakuLite.Controls;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Views.Messages;

internal partial class MedalChoice
{
    public static readonly DependencyProperty SelectionProperty = DependencyProperty.Register(
        nameof(Selection), typeof(MedalSelection), typeof(MedalChoice),
        new PropertyMetadata(null, (sender, _) => ((MedalChoice)sender).Refresh()));

    public MedalSelection? Selection
    {
        get => (MedalSelection?)GetValue(SelectionProperty);
        set => SetValue(SelectionProperty, value);
    }

    public MedalChoice()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Refresh();
    }

    private void Refresh()
    {
        if (DataContext is not OwnedMedal item || Selection == null)
        {
            Badge.Content = null;
            return;
        }

        Badge.Content = new MedalBadge(item.Badge);
        Anchor.Text = Selection.Label(item);
        Action.Content = item.Worn ? "摘下" : "佩戴";
        Action.SetResourceReference(ForegroundProperty, item.Worn ? "Muted" : "Mint");
        if (item.Worn)
        {
            Action.ClearValue(BackgroundProperty);
        }
        else
        {
            Action.SetResourceReference(BackgroundProperty, "AccentPanel");
        }
        AutomationProperties.SetName(Action, $"{Action.Content}「{item.Badge.Name}」");
    }

    private void ChangeMedal(object sender, RoutedEventArgs e)
    {
        if (DataContext is OwnedMedal item)
        {
            _ = Selection?.ChangeAsync(item);
        }
    }
}
