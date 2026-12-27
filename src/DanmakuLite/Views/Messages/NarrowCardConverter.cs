using System.Globalization;
using System.Windows.Data;

namespace DanmakuLite.Views.Messages;

internal sealed class NarrowCardConverter : IValueConverter
{
    // 分栏和已读按钮都会占用空间，按卡片内实际宽度为昵称、勋章留出一行。
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double width && width < 200;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
