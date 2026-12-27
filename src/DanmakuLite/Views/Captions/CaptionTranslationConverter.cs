using System.Globalization;
using System.Windows.Data;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Views.Captions;

// 只允许实时展示的译文随当前句消失，不写入回看历史。
internal sealed class CaptionTranslationConverter : IMultiValueConverter
{
    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values[0] is not CaptionLine line)
        {
            return null;
        }

        return values[1] is CaptionLine live && live.Id != null && live.Id == line.Id
            ? live.Translation : line.Translation;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
