using System.Globalization;
using DanmakuLite.Models.Layout;

namespace DanmakuLite.Views.Captions;

internal readonly record struct CaptionLayout(bool Strip, bool Compact, bool Listening, bool StreamError,
    double ExtraRowsHeight = 0)
{
    internal const double MinimumListHeight = MiniCaptionLayout.MinimumHeight;
    internal const string ResizeHint = "上下拖动调整字幕高度 · 双击或 Home 恢复自动高度 · 方向键微调";

    public bool Visible => Listening || (!Strip && StreamError);
    public bool SingleLine => Strip || Compact;
    public double StripHeight => MiniCaptionLayout.ComposerHeight + (Listening ? 26 : 0);
    internal double ExpandedBase(bool credit) => StripHeight + (credit ? 12 : 0);

    // 普通小窗还要留出一行弹幕。收起时按紧凑标题、输入框和可能出现的翻译标记计算。
    public double MinimumHeight(bool expanded) => expanded
        ? 308 + ExtraRowsHeight
        : Math.Max(160, 2 + 38 + 52 + 12 + 24 + (Visible ? 26 : 0) + ExtraRowsHeight);

    internal static double ResizeHistory(double currentHeight, double delta) =>
        Math.Max(MinimumListHeight, Math.Round(currentHeight + delta));

    public double ListHeight(double windowHeight, bool badge, bool alert, double preferred = 0)
    {
        if (!Listening)
        {
            return 0;
        }

        if (Strip)
        {
            return MiniCaptionLayout.PreferredHeight(preferred);
        }

        windowHeight = Math.Max(windowHeight, MinimumHeight(true));
        // 除标题、字幕工具条、分类和输入行外，给弹幕本身保留至少一行。
        double reserved = 2 + (Compact ? 38 : 55) + 26 + (Compact ? 52 : 35 + 56) + ExtraRowsHeight + 36;
        if (badge)
        {
            reserved += 12;
        }

        if (alert)
        {
            reserved += 42;
        }

        double target = preferred > 0
            ? Math.Max(MinimumListHeight, preferred)
            : Math.Min(240, Math.Floor(windowHeight * .38));
        return Math.Clamp(windowHeight - reserved, 0, target);
    }

    // 展开前最多两行。双语字幕各占一行，紧凑与迷你模式只留译文。
    internal (string Text, bool Wrap) FormatLine(string text, string? translation, string original,
        bool showOriginal, bool reviewing, double windowWidth)
    {
        if (translation == null)
        {
            string caption = reviewing ? text.ReplaceLineEndings(" ") : Fit(text, windowWidth - 24);
            return (caption, !SingleLine);
        }

        bool both = showOriginal && !SingleLine;
        CaptionLayout line = this with { Compact = both || SingleLine };
        string result = line.Fit(translation, windowWidth - 44);
        if (both)
        {
            result += Environment.NewLine + line.Fit(original, windowWidth - 44);
        }
        return (result, !line.SingleLine);
    }

    public string Fit(string text, double windowWidth)
    {
        // 留出关闭按钮和内边距，最小模式省去「字幕」标签。保留新词，避免截断组合字符。
        if (SingleLine)
        {
            text = text.ReplaceLineEndings(" ");
        }

        int columns = Math.Max(8, (int)((windowWidth - (Strip ? 44 : 86)) / 14));
        int limit = SingleLine ? columns : columns * 2;
        if (text.Length <= limit)
        {
            return text;
        }

        int[] starts = StringInfo.ParseCombiningCharacters(text);
        return starts.Length <= limit ? text : "…" + text[starts[^(limit - 1)]..];
    }
}
