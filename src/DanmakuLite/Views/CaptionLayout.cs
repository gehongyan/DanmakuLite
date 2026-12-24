using System.Globalization;

namespace DanmakuLite.Views;

internal readonly record struct CaptionLayout(bool Strip, bool Compact, bool Listening, bool StreamError)
{
    public bool Visible => Listening || (!Strip && StreamError);
    public bool SingleLine => Strip || Compact;
    public double StripHeight => Listening ? 80 : 54;

    public string Fit(string text, double windowWidth)
    {
        // 留出关闭按钮和内边距，最小模式省去「字幕」标签。保留新词，避免截断组合字符。
        if (SingleLine) text = text.ReplaceLineEndings(" ");
        int columns = Math.Max(8, (int)((windowWidth - (Strip ? 44 : 86)) / 14));
        int limit = SingleLine ? columns : columns * 2;
        if (text.Length <= limit) return text;
        var starts = StringInfo.ParseCombiningCharacters(text);
        return starts.Length <= limit ? text : "…" + text[starts[^(limit - 1)]..];
    }
}
