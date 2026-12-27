using System.Globalization;
using System.Windows.Data;
using DanmakuLite.Controls;

namespace DanmakuLite.Views.Messages;

internal sealed class StatisticsHeightConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // 只看外层分配给弹幕页的高度，避免按统计内容反复修改窗口最小高度。
        // 为选项卡、输入框、进场、提示、一行弹幕和统计内边距预留空间。
        const double reserved = 35 + 56 + 30 + 42 + 36 + 8;
        double height = value is double available ? available : 0;
        double rows = Math.Clamp(Math.Floor((height - reserved) / StatisticsPanel.RowHeight), 1, 3);
        return rows * StatisticsPanel.RowHeight;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
