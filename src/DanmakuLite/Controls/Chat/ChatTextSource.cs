using System.Windows.Media.TextFormatting;

namespace DanmakuLite.Controls;

// 昵称和正文共用一次排版，使用独立的字重和前景色。
internal sealed class ChatTextSource : TextSource
{
    private readonly ChatRunProperties _sender;
    private readonly ChatRunProperties _body;
    internal int SenderLength { get; }

    internal string Text { get; }

    internal ChatTextSource(string nickname, string text, ChatRunProperties sender, ChatRunProperties body)
    {
        _sender = sender;
        _body = body;
        PixelsPerDip = body.PixelsPerDip;
        SenderLength = nickname.Length;
        Text = nickname.Length == 0 ? text : string.Concat(nickname, "\u00a0\u00a0", text);
    }

    public override TextRun GetTextRun(int index)
    {
        if (index >= Text.Length)
        {
            return new TextEndOfParagraph(1);
        }
        return index < SenderLength
            ? new TextCharacters(Text, index, SenderLength - index, _sender)
            : new TextCharacters(Text, index, Text.Length - index, _body);
    }

    public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int limit)
    {
        int length = Math.Clamp(limit, 0, Text.Length);
        CharacterBufferRange range = new(Text, 0, length);
        return new(length, new CultureSpecificCharacterBufferRange(_body.CultureInfo, range));
    }

    public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int index) => index;
}
