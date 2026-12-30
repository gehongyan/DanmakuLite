using DanmakuLite.Presentation;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Views.Messages;

internal partial class ComposerMenu
{
    private readonly ComposerPanelModel _model;

    internal event Action? Dismiss;

    internal ComposerMenu(MedalSelection medals) : this(new ComposerPanelModel(medals))
    {
        MedalPicker picker = new(medals, _model);
        Body.Content = picker;
        _model.Changed += picker.Refresh;
    }

    internal ComposerMenu(StyleSelection styles) : this(new ComposerPanelModel(styles))
    {
        StylePicker picker = new(styles);
        Body.Content = picker;
        _model.Changed += picker.Refresh;
    }

    private ComposerMenu(ComposerPanelModel model)
    {
        _model = model;
        InitializeComponent();
        Heading.Text = model.Title;
        Loaded += (_, _) => Focus();
    }

    internal void Open()
    {
        _model.Changed += Render;
        _model.Open();
    }

    internal void Detach()
    {
        _model.Close();
        _model.Changed -= Render;
    }

    private void Render()
    {
        Activity.Text = _model.Activity;
        Reload.IsEnabled = !_model.Busy;
        Status.Text = _model.Status;
        Status.Visibility = Status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.SetResourceReference(ForegroundProperty, _model.Failed ? "Gold" : "Muted");
    }

    private void ReloadClick(object sender, RoutedEventArgs e) => _model.Reload();
    private void CloseClick(object sender, RoutedEventArgs e) => Dismiss?.Invoke();

    private void OnMenuKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss?.Invoke();
        }
    }
}
