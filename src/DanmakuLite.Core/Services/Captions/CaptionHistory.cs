using System.Collections.ObjectModel;

namespace DanmakuLite.Services.Captions;

internal sealed class CaptionHistory
{
    private const int Capacity = 200;
    private readonly ObservableCollection<CaptionLine> _lines = [];
    private long _sequence;

    public CaptionHistory() => Lines = new(_lines);

    public ReadOnlyObservableCollection<CaptionLine> Lines { get; }
    private CaptionLine? Selected => _lines.Count == 0 ? null : _lines[^(Behind + 1)];
    // 草稿提前使用定稿的序号。逐字修订、补译和历史淘汰都不应让同一句重新滚入。
    public long? CurrentNumber => Selected is { } line ? line.Id ?? _sequence + 1 : null;
    public string Current => Selected?.Text ?? "";
    public string? Translation => Selected?.Translation;
    public bool Reviewing => Behind > 0;
    public int Behind { get; private set; }

    public long? Report(string text, bool final)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        long? id = final ? ++_sequence : null;
        CaptionLine line = new(id, text, null);
        if (_lines.Count > 0 && _lines[^1].Id == null)
        {
            _lines[^1] = line;
        }
        else
        {
            // 回看时只在新句开始时增加距离，同一句的修订和定稿不移动阅读位置。
            if (Reviewing)
            {
                Behind++;
            }

            _lines.Add(line);
        }
        if (final && _lines.Count > Capacity)
        {
            Behind = Math.Min(Behind, Capacity - 1);
            _lines.RemoveAt(0);
        }
        return id;
    }

    public bool SetTranslation(long id, string translated)
    {
        if (id <= 0 || string.IsNullOrWhiteSpace(translated))
        {
            return false;
        }

        for (int i = _lines.Count - 1; i >= 0; i--)
        {
            if (_lines[i].Id != id)
            {
                continue;
            }

            _lines[i] = _lines[i] with { Translation = translated };
            return true;
        }
        return false;
    }

    public void ClearTranslations()
    {
        for (int i = 0; i < _lines.Count; i++)
        {
            if (_lines[i].Translation != null)
            {
                _lines[i] = _lines[i] with { Translation = null };
            }
        }
    }

    public bool Previous()
    {
        if (Behind >= _lines.Count - 1)
        {
            return false;
        }

        Behind++;
        return true;
    }

    public bool Next()
    {
        if (!Reviewing)
        {
            return false;
        }

        Behind--;
        return true;
    }

    public bool Resume()
    {
        if (!Reviewing)
        {
            return false;
        }

        Behind = 0;
        return true;
    }

    public void Clear()
    {
        // 保留递增序号，防止上个房间迟到的译文关联到新字幕。
        Behind = 0;
        _lines.Clear();
    }
}
