namespace DanmakuLite.Services;

internal sealed class CaptionHistory
{
    private const int Capacity = 200;
    private readonly List<(long? Id, string Text, string? Translation)> _lines = [];
    private long _sequence;

    public string Current => _lines.Count == 0 ? "" : _lines[^(Behind + 1)].Text;
    public string? Translation => _lines.Count == 0 ? null : _lines[^(Behind + 1)].Translation;
    public bool Reviewing => Behind > 0;
    public int Behind { get; private set; }

    public long? Report(string text, bool final)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        long? id = final ? ++_sequence : null;
        if (_lines.Count > 0 && _lines[^1].Id == null) _lines[^1] = (id, text, null);
        else
        {
            _lines.Add((id, text, null));
            // 回看时只在新句开始时增加距离，同一句的修订和定稿不移动阅读位置。
            if (Reviewing) Behind++;
        }
        if (final && _lines.Count > Capacity)
        {
            _lines.RemoveAt(0);
            Behind = Math.Min(Behind, _lines.Count - 1);
        }
        return id;
    }

    public bool SetTranslation(long id, string translated)
    {
        if (id <= 0 || string.IsNullOrWhiteSpace(translated)) return false;
        int index = _lines.FindIndex(line => line.Id == id);
        if (index < 0) return false;
        _lines[index] = (id, _lines[index].Text, translated);
        return true;
    }

    public void ClearTranslations()
    {
        for (int i = 0; i < _lines.Count; i++)
            _lines[i] = (_lines[i].Id, _lines[i].Text, null);
    }

    public bool Previous()
    {
        if (Behind >= _lines.Count - 1) return false;
        Behind++;
        return true;
    }

    public bool Next()
    {
        if (!Reviewing) return false;
        Behind--;
        return true;
    }

    public bool Resume()
    {
        if (!Reviewing) return false;
        Behind = 0;
        return true;
    }

    public void Clear()
    {
        // 保留递增序号，防止上个房间迟到的译文关联到新字幕。
        _lines.Clear();
        Behind = 0;
    }
}
