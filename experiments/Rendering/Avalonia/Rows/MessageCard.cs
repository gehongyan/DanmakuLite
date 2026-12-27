using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab.AvaloniaApp;

internal sealed class MessageCard : Border
{
    private readonly CardHeader _header;
    private readonly TextBlock? _body;

    internal MessageKind Kind { get; }

    internal MessageCard(MessageKind kind)
    {
        Kind = kind;
        Margin = new Thickness(0, 3, 3, 3);
        _header = new CardHeader(kind);
        if (kind == MessageKind.Gift)
        {
            Background = ControlPalette.AccentPanel;
            CornerRadius = new CornerRadius(8);
            Padding = new Thickness(8, 6);
            Child = _header;
            return;
        }

        Background = ControlPalette.GoldPanel;
        BorderBrush = ControlPalette.GoldLine;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(9);
        Padding = new Thickness(10, 7);
        _body = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = ControlPalette.Ink };
        Child = new StackPanel { Children = { _header, _body } };
    }

    internal void Update(LiveMessage message)
    {
        _header.Update(message);
        if (_body != null)
        {
            _body.Text = message.Text;
        }
    }
}
