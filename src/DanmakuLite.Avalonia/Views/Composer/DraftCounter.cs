using Avalonia.Automation;
using DanmakuLite.Services.Rooms;
using Path = Avalonia.Controls.Shapes.Path;

namespace DanmakuLite.Desktop.Views.Composer;

/// <summary>根据实际发送的文本和编辑器宽度显示计数，不修改文本、选区或输入焦点。</summary>
internal sealed class DraftCounter
{
    private const string Explanation = "英文、数字、半角符号和空格占 1，普通汉字占 2，😀 占 4。首尾空白不计。";
    private readonly TextBox _input;
    private readonly Border _field;
    private readonly Button _send;
    private readonly Path _plane = new() { Data = Geometry.Parse("M1 7 L19 1 13 19 9 11 15 5 8 10 Z") };
    private readonly Path _check = new()
    {
        IsVisible = false,
        Data = Geometry.Parse("M3 10 L8 15 17 5"),
        StrokeThickness = 2.4,
        StrokeLineCap = PenLineCap.Round,
        StrokeJoin = PenLineJoin.Round
    };
    private readonly Viewbox _glyph = new();
    private readonly TextBlock _over = new OverlayText
    {
        Text = "超限",
        TextAlignment = TextAlignment.Center,
        FontSize = 12
    };
    private readonly TextBlock _compact = new OverlayText { FontSize = 11, TextAlignment = TextAlignment.Center };
    private readonly Viewbox _compactBox = new()
    {
        MaxWidth = 38,
        MaxHeight = 15,
        StretchDirection = StretchDirection.DownOnly
    };
    private int _units;
    private int? _limit;
    private bool _narrow;

    internal TextBlock Label { get; } = new OverlayText
    {
        FontSize = 11,
        MinWidth = 34,
        Margin = new Thickness(4, 0),
        Classes = { "subtle" },
        VerticalAlignment = VerticalAlignment.Center,
        TextAlignment = TextAlignment.Right
    };

    internal bool ShowCount { get; set; } = true;
    internal bool HasText => _units > 0;
    internal bool Exceeded => _limit is { } limit && _units > limit;

    internal DraftCounter(TextBox input, Border field, Button send)
    {
        _input = input;
        _field = field;
        _send = send;
        _plane.Bind(Path.FillProperty, send.GetObservable(Button.ForegroundProperty));
        _check.Bind(Path.StrokeProperty, send.GetObservable(Button.ForegroundProperty));
        _glyph.Child = new Grid { Width = 20, Height = 20, Children = { _plane, _check } };
        _compactBox.Child = _compact;
        _send.Content = Ui.Stack(0, _glyph, _over, _compactBox);
        AutomationProperties.SetName(send, "发送弹幕");
        ToolTip.SetShowOnDisabled(send, true);
        Render();
    }

    internal void UpdateText(string text)
    {
        int units = DanmakuLength.CountUnits(text);
        if (units != _units)
        {
            _units = units;
            Render();
        }
    }

    internal void SetLimit(int? limit)
    {
        if (_limit != limit)
        {
            _limit = limit;
            Render();
        }
    }

    internal void Arrange(double width)
    {
        bool narrow = width < 268;
        if (_narrow != narrow)
        {
            _narrow = narrow;
            Render();
        }
    }

    internal void ShowConfirmation(bool confirmed)
    {
        _plane.IsVisible = !confirmed;
        _check.IsVisible = confirmed;
    }

    internal void Render()
    {
        bool show = _input.IsVisible && HasText;
        bool compact = show && ShowCount && _narrow;
        bool exceeded = show && Exceeded;
        bool warning = show && _limit is { } cap && _units >= cap;
        string count = _limit is { } max ? $"{_units}/{max}" : $"{_units}/—";
        string tip = _limit is { } limit ? $"已用 {_units} / {limit} 单位" : $"已用 {_units} 单位，上限暂未获取";
        if (exceeded)
        {
            tip += $"，超出 {_units - _limit} 单位，请缩短后再发";
        }

        Label.IsVisible = show && ShowCount && !compact;
        Label.Text = count;
        _compactBox.IsVisible = compact;
        _compact.Text = count.Length <= 7 ? count : $"{_units}";
        _glyph.Width = _glyph.Height = compact ? 14 : 20;
        _glyph.IsVisible = !exceeded;
        _over.IsVisible = exceeded;
        _field.Classes.Set("warning", warning);
        Label.Classes.Set("warning", warning);
        _send.Classes.Set("warning", warning);
        _send.Classes.Set("exceeded", exceeded);

        string help = $"{tip}\n{Explanation}";
        ToolTip.SetTip(Label, help);
        ToolTip.SetTip(_send, !show && _limit == null ? "发送弹幕 (Enter)"
            : exceeded ? help : $"发送弹幕 (Enter)\n{help}");
        AutomationProperties.SetHelpText(_input, show ? tip : "");
    }
}
