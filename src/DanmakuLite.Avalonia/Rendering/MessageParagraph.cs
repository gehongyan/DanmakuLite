using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Rendering;

// 同一段内的昵称、徽章、表情和正文共用断行器。宽度改变只重新断行，字形分段仍然复用。
internal sealed class MessageParagraph(TextRunProperties normal) : ITextSource, IDisposable
{
    private readonly List<TextRun> _runs = new(6);
    private TextRunCache _cache = new();
    private int _nameRun;
    private int _nameStart;
    private int _nameEnd;
    private bool _nameBreak;
    private readonly GenericTextParagraphProperties _paragraph = new(normal, textWrapping: TextWrapping.Wrap);
    private TextLayout? _layout;
    private bool _hasImages;

    internal bool Empty => _runs.Count == 0;
    internal bool Multiline => _layout?.TextLines.Count > 1;
    internal double FirstLineCenter
    {
        get
        {
            if (_layout?.TextLines is not { Count: > 0 } lines)
            {
                return 0;
            }
            TextLine first = lines[0];
            return first.TextRuns is [DrawableTextRun run, ..]
                ? first.Baseline - run.Baseline + run.Size.Height / 2
                : first.Height / 2;
        }
    }

    internal double Height => _layout?.Height ?? 0;
    internal double Width => _layout?.Width ?? 0;

    internal void Add(string? text, TextRunProperties? style = null)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _runs.Add(new TextCharacters(text, style ?? normal));
        }
    }

    internal void AddNickname(string name, TextRunProperties style)
    {
        if (_runs is [.., DrawableTextRun] && name.Length > 1)
        {
            _nameRun = _runs.Count;
            foreach (TextRun run in _runs)
            {
                _nameStart += run.Length;
            }
            _nameEnd = _nameStart + name.Length;
        }
        Add(name, style);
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
        if (_nameBreak)
        {
            _runs.RemoveAt(_nameRun);
            _nameBreak = false;
            ResetCache();
        }
        _layout = new TextLayout(this, _paragraph, maxWidth: width, textRunCache: _cache);
        if (_nameRun > 0 && SplitsNickname(_layout))
        {
            // 只在标签后仅能放下部分昵称时重排。超长名字从下一行开始，继续正常折行。
            _layout.Dispose();
            _runs.Insert(_nameRun, new TextEndOfLine(1));
            _nameBreak = true;
            ResetCache();
            _layout = new TextLayout(this, _paragraph, maxWidth: width, textRunCache: _cache);
        }
    }

    private bool SplitsNickname(TextLayout layout)
    {
        foreach (TextLine line in layout.TextLines)
        {
            if (line.FirstTextSourceIndex >= _nameStart)
            {
                break;
            }
            int end = line.FirstTextSourceIndex + line.Length;
            if (end > _nameStart && end < _nameEnd)
            {
                return true;
            }
        }
        return false;
    }

    private void ResetCache()
    {
        _cache.Dispose();
        _cache = new TextRunCache();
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
