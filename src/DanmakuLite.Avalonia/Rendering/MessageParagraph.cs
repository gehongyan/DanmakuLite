using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Rendering;

// 同一段内的昵称、徽章、表情和正文共用断行器。宽度改变只重新断行，字形分段仍然复用。
internal sealed class MessageParagraph(TextRunProperties normal) : ITextSource, IDisposable
{
    private readonly List<TextRun> _runs = new(6);
    private readonly TextRunCache _cache = new();
    private readonly GenericTextParagraphProperties _paragraph = new(normal, textWrapping: TextWrapping.Wrap);
    private TextLayout? _layout;
    private bool _hasImages;

    internal bool Empty => _runs.Count == 0;
    internal bool Multiline => _layout?.TextLines.Count > 1;
    internal double Height => _layout?.Height ?? 0;
    internal double Width => _layout?.Width ?? 0;

    internal void Add(string? text, TextRunProperties? style = null)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _runs.Add(new TextCharacters(text, style ?? normal));
        }
    }

    internal void Add(DrawableTextRun run)
    {
        _hasImages |= run is EmoteRun;
        _runs.Add(run);
    }

    internal EmoteRun? ImageAt(Point position)
    {
        if (_hasImages)
        {
            foreach (TextRun run in _runs)
            {
                if (run is EmoteRun image && image.Bounds.Contains(position))
                {
                    return image;
                }
            }
        }
        return null;
    }

    public TextRun? GetTextRun(int textSourceIndex)
    {
        foreach (TextRun run in _runs)
        {
            if (textSourceIndex < run.Length)
            {
                if (textSourceIndex != 0 && run is TextCharacters characters)
                {
                    return new TextCharacters(characters.Text[textSourceIndex..], characters.Properties);
                }
                return run;
            }
            textSourceIndex -= run.Length;
        }
        return null;
    }

    internal void Measure(double width)
    {
        width = Math.Max(1, width);
        // 左对齐的段落缩窄后，原有各行仍能放下时，断行不会变化。单行还可直接放宽。
        if (Empty || _layout?.MaxWidth == width
            || _layout != null && _layout.WidthIncludingTrailingWhitespace <= width
                && (_layout.TextLines.Count == 1 || width < _layout.MaxWidth))
        {
            return;
        }

        _layout?.Dispose();
        _layout = new TextLayout(this, _paragraph, maxWidth: width, textRunCache: _cache);
    }

    internal void Draw(DrawingContext context, Point origin, TextOutline? outline)
    {
        if (_layout != null)
        {
            outline?.Draw(context, _layout, origin);
            _layout.Draw(context, origin);
        }
    }

    public void Dispose()
    {
        _layout?.Dispose();
        _cache.Dispose();
        foreach (TextRun run in _runs)
        {
            (run as IDisposable)?.Dispose();
        }
        _runs.Clear();
    }
}
