using DanmakuLite.Services.Captions;
using DanmakuLite.Themes;
using DanmakuLite.Translation;

namespace DanmakuLite.Views.Captions;

internal partial class CaptionStrip
{
    private SpeechController? _speech;
    private int _wheelDelta;

    internal bool Expanded { get; private set; }
    internal event Action? LayoutRequested;

    public CaptionStrip()
    {
        InitializeComponent();
        CaptionRows.ReviewChanged += CaptionReviewChanged;
    }

    // 缩小时先断开列表，再让宿主调整窗口高度。展开时按相反的顺序挂载。
    internal void Prepare(SpeechController speech, bool visible)
    {
        _speech = speech;
        Visibility = VisibleWhen(visible);
        if (!visible || !speech.Listening)
        {
            Collapse();
        }

        ExpandCaptions.Visibility = VisibleWhen(speech.Listening);
        string label = Expanded ? "收起字幕列表" : "展开字幕列表";
        if (Equals(ExpandCaptions.ToolTip, label))
        {
            return;
        }

        ExpandCaptions.Content = Expanded ? "\uE70E" : "\uE70D";
        ExpandCaptions.SetResourceReference(Control.ForegroundProperty, Expanded ? "Mint" : "Muted");
        if (Expanded)
        {
            ExpandCaptions.SetResourceReference(Control.BackgroundProperty, "AccentPanel");
        }
        else
        {
            ExpandCaptions.ClearValue(Control.BackgroundProperty);
        }

        ExpandCaptions.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(ExpandCaptions, label);
    }

    internal void Collapse()
    {
        Expanded = false;
        _wheelDelta = 0;
        if (CaptionRows.Visibility != Visibility.Visible)
        {
            return;
        }

        CaptionRows.Visibility = Visibility.Collapsed;
        CaptionRows.Reset();
    }

    internal void ToggleList()
    {
        if (_speech is not { Listening: true })
        {
            return;
        }

        _wheelDelta = 0;
        if (Expanded)
        {
            Collapse();
            _speech.ResumeCaptions();
        }
        else
        {
            Expanded = true;
        }

        LayoutRequested?.Invoke();
    }

    internal bool ShowGoogleCredit(TranslationMode mode) =>
        Visibility == Visibility.Visible && mode == TranslationMode.Google && _speech != null
        && (Expanded ? CaptionList.HasTranslations(_speech) : _speech.Translation != null);

    internal void Display(CaptionLayout layout, TranslationRoute route, double windowWidth, double listHeight)
    {
        if (Visibility != Visibility.Visible || _speech == null)
        {
            return;
        }

        CaptionText.Visibility = VisibleWhen(!Expanded);
        if (Expanded)
        {
            DisplayHistory(_speech, route.Mode, listHeight);
        }
        else
        {
            DisplayLine(_speech, route, layout, windowWidth);
        }
    }

    private void DisplayHistory(SpeechController speech, TranslationMode mode, double height)
    {
        CaptionRows.Height = height;
        CaptionRows.Visibility = Visibility.Visible;
        CaptionRows.Display(speech);
        ResumeCaptions.Visibility = VisibleWhen(CaptionRows.Reviewing);
        CaptionTranslationMark.Visibility = Visibility.Collapsed;
        CaptionLabel.Visibility = Visibility.Visible;
        CaptionLabel.Text = CaptionRows.Title(mode);
        CaptionLabel.ToolTip = CaptionList.Hint(speech, mode);
    }

    private void DisplayLine(SpeechController speech, TranslationRoute route, CaptionLayout layout, double width)
    {
        int behind = speech.CaptionsBehind;
        bool reviewing = behind > 0;
        ResumeCaptions.Visibility = VisibleWhen(reviewing);
        CaptionLabel.Visibility = VisibleWhen(!layout.Strip && (!reviewing || !layout.Compact));
        CaptionLabel.Text = reviewing ? $"{behind} 句前" : "字幕";
        CaptionLabel.ToolTip = "上滚回看字幕，下滚返回最新一句";
        string text = speech.Error ?? speech.Caption;
        string? translated = speech.Translation;
        GoogleDetails.Visibility = VisibleWhen(ShowGoogleCredit(route.Mode));
        CaptionTranslationMark.Visibility = VisibleWhen(translated != null);
        if (translated != null && !reviewing)
        {
            CaptionLabel.Visibility = Visibility.Collapsed;
        }

        string original = speech.TranslationOriginal;
        string pair = translated == null ? text : translated + Environment.NewLine + original;
        if (speech.TranslationError is { } message)
        {
            pair += Environment.NewLine + message;
        }

        CaptionDetails.Text = !speech.Listening ? text : pair + Environment.NewLine
            + (reviewing ? $"{behind} 句前 · 上滚回看，下滚前进" : "上滚回看字幕，下滚回到实时");
        CaptionText.Foreground = this.RequireResource<Brush>(speech.Error == null ? "Ink" : "Gold");
        CaptionText.MaxHeight = layout.SingleLine ? 18 : 36;
        if (translated != null)
        {
            bool both = route.ShowOriginal && !layout.SingleLine;
            CaptionLayout line = layout with { Compact = both || layout.SingleLine };
            CaptionText.TextWrapping = line.SingleLine ? TextWrapping.NoWrap : TextWrapping.Wrap;
            CaptionText.Text = line.Fit(translated, width - 44)
                + (both ? Environment.NewLine + line.Fit(original, width - 44) : "");
        }
        else
        {
            CaptionText.TextWrapping = layout.SingleLine ? TextWrapping.NoWrap : TextWrapping.Wrap;
            CaptionText.Text = reviewing ? text.ReplaceLineEndings(" ") : layout.Fit(text, width - 24);
        }
    }

    private void StopCaptions(object sender, RoutedEventArgs e) => _speech?.Stop();

    private void ExpandCaptionsClick(object sender, RoutedEventArgs e) => ToggleList();

    private void CaptionReviewChanged()
    {
        if (!Expanded)
        {
            return;
        }

        if (!CaptionRows.Reviewing)
        {
            _speech?.ResumeCaptions();
        }

        LayoutRequested?.Invoke();
    }

    private void CaptionWheel(object sender, MouseWheelEventArgs e)
    {
        if (_speech is not { Listening: true } || Expanded)
        {
            return;
        }

        e.Handled = true;
        // 高精度触控板会把一次滚动拆成多个小增量。
        if (Math.Sign(e.Delta) != Math.Sign(_wheelDelta))
        {
            _wheelDelta = 0;
        }

        _wheelDelta += e.Delta;
        int steps = _wheelDelta / Mouse.MouseWheelDeltaForOneLine;
        _wheelDelta %= Mouse.MouseWheelDeltaForOneLine;
        _speech.ScrollCaptions(steps);
    }

    private void ResumeCaptionsClick(object sender, RoutedEventArgs e)
    {
        _wheelDelta = 0;
        if (Expanded)
        {
            CaptionRows.Resume();
        }

        _speech?.ResumeCaptions();
    }

    private static Visibility VisibleWhen(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;
}
