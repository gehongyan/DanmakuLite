using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class CaptionStrip : UserControl
{
    private readonly SpeechController _speech;
    private readonly TextBlock _label = Ui.Text("字幕", "mint");
    private readonly TextBlock _line = Ui.Text("", wrap: true);
    private readonly CaptionViewport _viewport;
    private readonly TextBlock _details = Ui.Text("", wrap: true);
    private readonly Grid _mark = Ui.TranslationMark();
    private readonly Button _resume;
    private readonly Button _expand;
    private readonly CaptionHistory _history;
    private readonly Thumb _grip = new() { IsVisible = false };
    private readonly TranslationCredit _credit = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        Padding = new Thickness(2),
        Margin = new Thickness(0, 4, 0, 0)
    };
    private readonly DesktopActions _desktop;
    private readonly ChatWorkspace _workspace;
    private bool _mini;
    private double _wheel;

    internal TranslationRoute Route { get; set; } = new();
    internal bool Expanded => _history.IsVisible;
    internal double HistoryHeight => _history.Height;
    internal bool GoogleCredit => IsVisible && Route.Mode == TranslationMode.Google
        && (Expanded ? _history.HasTranslations : _speech.Translation != null);
    internal event Action? LayoutRequested;
    internal event Action<double>? HeightRequested;

    static CaptionStrip()
    {
        PaddingProperty.OverrideDefaultValue<CaptionStrip>(new Thickness(11, 2, 5, 2));
    }

    internal CaptionStrip(SpeechController speech, ChatWorkspace workspace, DesktopActions desktop)
    {
        _speech = speech;
        _workspace = workspace;
        _desktop = desktop;
        _history = new CaptionHistory(speech, desktop) { IsVisible = false };
        _history.ReviewChanged += () =>
        {
            if (!_history.Reviewing)
            {
                _speech.ResumeCaptions();
            }
            DisplayHistory();
        };

        _mark.Margin = new Thickness(0, 0, 5, 0);
        _label.FontSize = 11;
        _label.FontWeight = FontWeight.SemiBold;
        _label.Margin = new Thickness(0, 0, 8, 0);
        _line.TextTrimming = TextTrimming.CharacterEllipsis;
        _line.LineHeight = 18;
        _viewport = new CaptionViewport(_line);
        _details.MaxWidth = 360;
        ToolTip.SetTip(_viewport, new ToolTip
        {
            IsHitTestVisible = false,
            Content = Ui.Stack(0, _details, _credit)
        });
        ToolTip.SetPlacement(_viewport, PlacementMode.Top);
        _resume = Ui.Button("回到实时", Resume, "link");
        AutomationProperties.SetName(_resume, "回到实时字幕");
        _resume.Focusable = false;
        _resume.FontWeight = FontWeight.SemiBold;
        _resume.Padding = new Thickness(3, 0);
        _resume.Margin = new Thickness(3, 0, 0, 0);
        _resume.FontSize = 11;
        _resume.Height = _resume.MinHeight = 22;
        _expand = ActionButton("\uE70D", "展开字幕列表", ToggleHistory);
        Button stop = ActionButton("\uE711", "关闭实时字幕", speech.Stop);
        Grid bar = Ui.Row("Auto,Auto,*,Auto,Auto,Auto", _mark, _label, _viewport, _resume, _expand, stop);
        ConfigureGrip();
        Content = Ui.Rows("Auto,Auto", bar, new Panel { Children = { _history, _grip } });
        Bind(BackgroundProperty, this.GetResourceObservable("AccentPanel"));
        Ui.AttachMenu(this, Menu);
        AddHandler(PointerWheelChangedEvent, Review, RoutingStrategies.Tunnel);
    }

    private void ConfigureGrip()
    {
        _grip.Bind(ThemeProperty, _grip.GetResourceObservable("CaptionGrip"));
        AutomationProperties.SetName(_grip, "调整字幕高度");
        ToolTip.SetTip(_grip, CaptionLayout.ResizeHint);
        _grip.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(_grip).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            {
                e.Handled = true;
            }
            else if (e.ClickCount == 2)
            {
                e.Handled = true;
                HeightRequested?.Invoke(0);
            }
        }, RoutingStrategies.Tunnel);
        _grip.DragDelta += (_, e) => AdjustHeight(e.Vector.Y);
        _grip.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Home)
            {
                e.Handled = true;
                HeightRequested?.Invoke(0);
            }
            else if (e.Key is Key.Up or Key.Down)
            {
                e.Handled = true;
                AdjustHeight(e.Key == Key.Up ? -4 : 4);
            }
        };
    }

    private void AdjustHeight(double delta) =>
        HeightRequested?.Invoke(CaptionLayout.ResizeHistory(_history.Bounds.Height, delta));

    private static Button ActionButton(string symbol, string label, Action click)
    {
        Button button = Ui.Icon(symbol, label, click);
        button.Content = Ui.Glyph(symbol, 11);
        button.Width = 24;
        button.Height = button.MinHeight = 22;
        button.Focusable = false;
        return button;
    }

    private IEnumerable<Control> Menu()
    {
        string text = _speech.Caption;
        if (!string.IsNullOrWhiteSpace(text))
        {
            yield return Ui.Menu("复制字幕", () => _desktop.Copy(text), "\uE8C8");
        }
        foreach (Control item in _workspace.Menu(FeedGroup.Captions))
        {
            yield return item;
        }
    }

    internal void Update(CaptionLayout layout, Size window, bool badge, bool alert, double preferredHeight = 0)
    {
        IsVisible = layout.Visible;
        if (!IsVisible || !_speech.Listening || layout.Strip != _mini)
        {
            SetExpanded(false);
            _wheel = 0;
            _mini = layout.Strip;
        }
        if (!IsVisible)
        {
            _viewport.Reset();
            return;
        }

        _expand.IsVisible = _speech.Listening;
        _viewport.IsVisible = !Expanded;
        if (Expanded)
        {
            _viewport.Reset();
            _grip.IsVisible = !layout.Strip;
            _history.Padding = layout.Strip ? default : new Thickness(0, 0, 0, 8);
            _history.Height = layout.ListHeight(window.Height, badge || GoogleCredit, alert, preferredHeight);
            _history.Display();
            DisplayHistory();
        }
        else
        {
            DisplayLine(layout, window.Width);
        }
    }

    private void DisplayHistory()
    {
        _resume.IsVisible = _history.Reviewing;
        _mark.IsVisible = false;
        _label.IsVisible = true;
        _label.Text = _history.Title(Route.Mode);
        ToolTip.SetTip(_label, _history.Hint(Route.Mode));
    }

    private void DisplayLine(CaptionLayout layout, double width)
    {
        int behind = _speech.CaptionsBehind;
        bool reviewing = behind > 0;
        string text = _speech.Error ?? _speech.Caption;
        string? translated = _speech.Translation;
        string original = _speech.TranslationOriginal;
        _resume.IsVisible = reviewing;
        _mark.IsVisible = translated != null;
        _label.IsVisible = !layout.Strip && (reviewing ? !layout.Compact : translated == null);
        _label.Text = reviewing ? $"{behind} 句前" : "字幕";
        ToolTip.SetTip(_label, "上滚回看字幕，下滚返回最新一句");
        string pair = translated == null ? text : $"{translated}\n{original}";
        if (_speech.TranslationError is { } message)
        {
            pair += $"\n{message}";
        }
        _details.Text = !_speech.Listening ? text : pair + "\n"
            + (reviewing ? $"{behind} 句前 · 上滚回看，下滚前进" : "上滚回看字幕，下滚回到实时");
        _credit.Show(GoogleCredit, full: true);
        _viewport.Advance(_speech.CaptionNumber);
        _line.Classes.Set("caption-error", _speech.Error != null);
        _line.MaxHeight = layout.SingleLine ? 18 : 36;
        var line = layout.FormatLine(text, translated, original, Route.ShowOriginal, reviewing, width);
        _line.TextWrapping = line.Wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        _line.Text = line.Text;
    }

    private void Review(object? sender, PointerWheelEventArgs e)
    {
        if (!_speech.Listening || Expanded || e.Delta.Y == 0)
        {
            return;
        }
        e.Handled = true;
        if (Math.Sign(e.Delta.Y) != Math.Sign(_wheel))
        {
            _wheel = 0;
        }
        _wheel += e.Delta.Y;
        int steps = (int)_wheel;
        _wheel -= steps;
        _speech.ScrollCaptions(steps);
    }

    private void Resume()
    {
        _wheel = 0;
        if (Expanded)
        {
            _history.Resume();
        }
        _speech.ResumeCaptions();
    }

    internal void ToggleHistory()
    {
        if (!_speech.Listening)
        {
            return;
        }
        _wheel = 0;
        SetExpanded(!Expanded);
        if (!Expanded)
        {
            _speech.ResumeCaptions();
        }
        LayoutRequested?.Invoke();
    }

    private void SetExpanded(bool value)
    {
        if (Expanded == value)
        {
            return;
        }
        _history.IsVisible = value;
        if (!value)
        {
            _grip.IsVisible = false;
            _history.Reset();
        }
        _expand.Content = Ui.Glyph(value ? "\uE70E" : "\uE70D", 11);
        _expand.Classes.Set("active", value);
        Ui.Hint(_expand, value ? "收起字幕列表" : "展开字幕列表");
    }
}
