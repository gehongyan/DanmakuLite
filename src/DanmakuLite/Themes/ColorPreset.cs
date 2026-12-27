using DanmakuLite.Models.Settings;
using DanmakuLite.Models;

namespace DanmakuLite.Themes;

internal sealed record ColorPreset(string Name, ThemeColors Dark, ThemeColors Light)
{
    internal ThemeColors For(bool light) => light ? Light : Dark;

    internal static IReadOnlyList<ColorPreset> All { get; } =
    [
        new("薄荷", ThemeColors.Default, ThemeColors.Default),
        new("海蓝",
            new("#0D1C35", "#F2F8FF", "#BACFEA", "#7BCBFF", "#FFD699"),
            new("#EFF7FF", "#102744", "#435F7D", "#0063A1", "#96500D")),
        new("紫藤",
            new("#221C34", "#FCF8FF", "#D5C7EA", "#CFB2FF", "#FFBCCD"),
            new("#F8F4FF", "#302143", "#685579", "#6842A9", "#A43163")),
        new("蜜桃",
            new("#321F29", "#FFF6F4", "#EBC8CB", "#FFABAD", "#FFDA91"),
            new("#FFF5F0", "#40212A", "#77505A", "#AC3652", "#934900")),
        new("松竹",
            new("#122923", "#EDFAF1", "#BEDCC9", "#9DEBBA", "#F6D993"),
            new("#F1FAF1", "#163429", "#466955", "#146641", "#895100")),
        new("石墨",
            new("#1B1D21", "#FAFAFC", "#C0C5CE", "#E2E6EF", "#EAC98D"),
            new("#F7F8FA", "#171A1F", "#535964", "#313844", "#7F4B10"))
    ];
}
