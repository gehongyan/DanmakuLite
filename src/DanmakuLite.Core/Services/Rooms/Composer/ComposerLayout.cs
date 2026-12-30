using DanmakuLite.Models.Settings;

namespace DanmakuLite.Services.Rooms;

internal readonly record struct ComposerLayout(bool FullMedal, bool ShowMedal, bool ShowMore, double Width)
{
    internal const int IconWidth = 26;
    private const int SendAndGap = 50;
    private const int Emoji = 30;
    private const int FieldInsets = 11;
    private const int MinimumDraft = 68;

    internal static ComposerLayout Fit(double editorWidth, double medalWidth, bool translation, ComposerOptions options)
    {
        double available = editorWidth - SendAndGap - FieldInsets - MinimumDraft
            - (options.Emoji ? Emoji : 0) - (translation ? IconWidth : 0);
        int actions = (options.Style ? 1 : 0) + (options.Like ? 1 : 0);
        int slots = actions + (options.Medal ? 1 : 0);
        // 仅剩一个按钮时保留直接入口。多个按钮放不下时，优先保留左侧灯牌。
        bool more = slots > 1 && available < slots * IconWidth;
        int right = (more ? 1 : actions) * IconWidth;
        double left = available - right;
        bool medal = options.Medal && (!more || left >= IconWidth);
        bool full = medal && medalWidth > 0 && left >= medalWidth;
        return new ComposerLayout(full, medal, more, right + (full ? medalWidth : medal ? IconWidth : 0));
    }
}
