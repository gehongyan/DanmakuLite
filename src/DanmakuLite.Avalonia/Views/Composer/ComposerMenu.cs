using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Presentation;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class ComposerMenu : UserControl
{
    private readonly ComposerPanelModel _model;
    private readonly TextBlock _activity = Ui.Text("", "subtle");
    private readonly TextBlock _status = Ui.Text("", "subtle", true);
    private readonly Button _reload;
    private readonly Action _refresh;

    internal event Action? Dismiss;

    static ComposerMenu()
    {
        WidthProperty.OverrideDefaultValue<ComposerMenu>(300);
        FontSizeProperty.OverrideDefaultValue<ComposerMenu>(13);
    }

    internal ComposerMenu(MedalSelection medals, ChatViewModel chat, ImageCache images)
    {
        _model = new ComposerPanelModel(medals);
        MedalPicker picker = new(medals, _model, chat, images);
        _refresh = picker.Refresh;
        _reload = Build(picker);
    }

    internal ComposerMenu(StyleSelection styles)
    {
        _model = new ComposerPanelModel(styles);
        StylePicker picker = new(styles);
        _refresh = picker.Refresh;
        _reload = Build(picker);
    }

    private Button Build(Control body)
    {
        TextBlock heading = Ui.Text(_model.Title);
        heading.FontWeight = FontWeight.SemiBold;
        _activity.FontSize = _status.FontSize = 12;
        Button reload = Ui.Icon("\uE72C", "刷新", _model.Reload);
        Button close = Ui.Icon("\uE711", "关闭", () => Dismiss?.Invoke());
        Grid header = Ui.Row("*,Auto,Auto", Ui.Inline(12, heading, _activity), reload, close);
        _status.TextAlignment = TextAlignment.Center;
        Content = Ui.Stack(8, header, Ui.Rule(), body, _status);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Dismiss?.Invoke();
            }
        };
        return reload;
    }

    internal void Open()
    {
        _model.Changed += RenderPanel;
        _model.Open();
    }

    internal void Detach()
    {
        _model.Close();
        _model.Changed -= RenderPanel;
    }

    private void RenderPanel()
    {
        _activity.Text = _model.Activity;
        _reload.IsEnabled = !_model.Busy;
        _status.Text = _model.Status;
        _status.IsVisible = !string.IsNullOrEmpty(_status.Text);
        _status.Classes.Set("warning", _model.Failed);
        _refresh();
    }
}
