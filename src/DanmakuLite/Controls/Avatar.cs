using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;

namespace DanmakuLite.Controls;

/// <summary>显示圆形头像。图片不可用时使用名称的首个文本元素。</summary>
public sealed class Avatar : CdnThumbnail
{
    /// <summary>标识 <see cref="NameText"/> 依赖属性。</summary>
    public static readonly DependencyProperty NameTextProperty = DependencyProperty.Register(
        nameof(NameText), typeof(string), typeof(Avatar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Typeface Font = new(new FontFamily("Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    /// <summary>创建按比例填充圆形区域的头像。</summary>
    public Avatar() : base(Stretch.UniformToFill) { }

    /// <summary>头像的备用显示名称。</summary>
    public string? NameText
    {
        get => (string?)GetValue(NameTextProperty);
        set => SetValue(NameTextProperty, value);
    }

    private protected override Task<BitmapSource?> GetImageAsync(Uri uri, CancellationToken token) =>
        LoadAvatarAsync(Images, uri, static (source, ct) => LoadAsync(source, ThumbnailSize, ct, avatar: true), token);

    internal static Uri? CroppedSource(Uri original)
    {
        const string prefix = "/bfs/face/";
        string path = original.AbsolutePath;
        if (!path.StartsWith(prefix, StringComparison.Ordinal) || path.AsSpan(prefix.Length).ContainsAny('/', '@', '%')
            || original.Query.Length != 0 || original.Fragment.Length != 0)
        {
            return null;
        }

        string? format = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "jpg",
            ".png" or ".webp" or ".gif" => "png",
            _ => null
        };
        return format == null
            ? null
            : ParseUrl($"{original.AbsoluteUri}@{ThumbnailSize}w_{ThumbnailSize}h_1c.{format}");
    }

    internal static async Task<BitmapSource?> LoadAvatarAsync(
        ThumbnailCache cache,
        Uri original,
        Func<Uri, CancellationToken, Task<BitmapSource?>> load,
        CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return null;
        }

        int generation = cache.Generation;
        if (CroppedSource(original) is { } cropped)
        {
            // 同一头像可出现在多个控件中，任一地址已成功时都无需再尝试裁剪。
            if ((cache.Find(cropped, ThumbnailSize) ?? cache.Find(original, ThumbnailSize)) is { } cached)
            {
                return cached;
            }

            BitmapSource? image = await cache.GetAsync(cropped, ThumbnailSize, load, token).ConfigureAwait(false);
            // 清理操作只会取消共享加载，控件本身可能仍可见，不能据此再下载原图。
            if (image != null || token.IsCancellationRequested || generation != cache.Generation)
            {
                return image;
            }
        }

        return await cache.GetAsync(original, ThumbnailSize, load, token).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext context)
    {
        double radius = Math.Min(ActualWidth, ActualHeight) / 2;
        if (radius <= 0)
        {
            return;
        }

        Point center = new(ActualWidth / 2, ActualHeight / 2);
        if (Thumbnail != null)
        {
            context.DrawEllipse(Thumbnail, null, center, radius, radius);
            return;
        }

        string name = NameText?.Trim() ?? "";
        string initial = name.Length == 0 ? "?" : StringInfo.GetNextTextElement(name);
        context.DrawEllipse(Brushes.PaleTurquoise, null, center, radius, radius);
        FormattedText label = new(initial, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            Font, radius, Brushes.DarkSlateGray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        context.PushClip(new EllipseGeometry(center, radius, radius));
        context.DrawText(label, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));
        context.Pop();
    }
}
