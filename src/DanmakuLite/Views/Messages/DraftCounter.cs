using System.Windows.Automation;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Views.Messages;

// 只观察编辑器的文本，不回写 Text、选区或焦点，输入法组词期间也可以安全更新。
internal sealed class DraftCounter(ChatComposer view)
{
    private const string Explanation = "英文、数字、半角符号和空格占 1，普通汉字占 2，😀 占 4。首尾空白不计。";
    private int _units;
    private int? _limit;
    private bool _compact;
    private (bool Warning, bool Exceeded) _state;

    internal bool Exceeded => _limit is { } limit && _units > limit;
    internal bool ShowCount { get; set; } = true;
    internal bool HasText => _units > 0;

    internal void UpdateText(string text)
    {
        int units = DanmakuLength.CountUnits(text);
        if (_units != units)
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
        // 窄窗将计数移到发送按钮内，给编辑器、翻译和表情按钮留足空间。
        bool compact = width < 268;
        if (_compact != compact)
        {
            _compact = compact;
            Render();
        }
    }

    internal void Render()
    {
        bool show = HasText && view.TextEntry.Visibility == Visibility.Visible;
        bool compact = show && ShowCount && _compact;
        view.LengthLabel.Visibility = show && ShowCount && !compact ? Visibility.Visible : Visibility.Collapsed;
        view.CompactLength.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
        view.SendGlyph.Width = view.SendGlyph.Height = compact ? 14 : 20;

        string count = _limit is { } max ? $"{_units}/{max}" : $"{_units}/—";
        string tip = _limit is { } limit
            ? $"已用 {_units} / {limit} 单位"
            : $"已用 {_units} 单位，上限暂未获取";
        if (Exceeded)
        {
            tip += $"，超出 {_units - _limit} 单位，请缩短后再发";
        }

        view.LengthLabel.Text = count;
        view.CompactLength.Text = count.Length <= 7 ? count : $"{_units}";
        view.LengthLabel.ToolTip = $"{tip}\n{Explanation}";
        view.Send.ToolTip = !show && _limit == null ? "发送弹幕 (Enter)"
            : Exceeded ? view.LengthLabel.ToolTip : $"发送弹幕 (Enter)\n{view.LengthLabel.ToolTip}";
        AutomationProperties.SetHelpText(view.Input, show ? tip : "");

        UpdateWarning(show && _limit is { } cap && _units >= cap, show && Exceeded);
    }

    private void UpdateWarning(bool warning, bool exceeded)
    {
        if (_state == (warning, exceeded))
        {
            return;
        }

        _state = (warning, exceeded);
        view.SendGlyph.Visibility = exceeded ? Visibility.Collapsed : Visibility.Visible;
        view.OverLimit.Visibility = exceeded ? Visibility.Visible : Visibility.Collapsed;
        view.LengthLabel.SetResourceReference(TextBlock.ForegroundProperty, warning ? "Gold" : "Muted");
        (string background, string foreground) = _state switch
        {
            (_, true) => ("PendingPanel", "Gold"),
            (true, _) => ("Gold", "OnGold"),
            _ => ("Mint", "OnMint")
        };
        view.Send.SetResourceReference(Control.BackgroundProperty, background);
        view.Send.SetResourceReference(Control.ForegroundProperty, foreground);
        if (warning)
        {
            view.DraftField.SetResourceReference(Border.BorderBrushProperty, "Gold");
        }
        else
        {
            view.DraftField.ClearValue(Border.BorderBrushProperty);
        }
    }
}
