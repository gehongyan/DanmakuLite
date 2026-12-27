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

    private static readonly Dictionary<string, TaskCompletionSource<BitmapSource?>> Fetching = [];

    /// <summary>创建按比例填充圆形区域的头像。</summary>
    public Avatar() : base(Stretch.UniformToFill) { }

    /// <summary>头像的备用显示名称。</summary>
    public string? NameText
    {
        get => (string?)GetValue(NameTextProperty);
        set => SetValue(NameTextProperty, value);
    }

    private protected override Task<BitmapSource?> GetImageAsync(Uri uri, CancellationToken token) =>
        LoadAvatarAsync(uri, base.GetImageAsync, token);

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
        Uri original,
        Func<Uri, CancellationToken, Task<BitmapSource?>> load,
        CancellationToken token)
    {
        if (CroppedSource(original) is not { } cropped)
        {
            return await load(original, token).ConfigureAwait(false);
        }
        // 同一头像可同时出现在房间列表和标题栏。复用已成功的任一路径，避免重复试探失败的缩略地址。
        TaskCompletionSource<BitmapSource?> owner;
        while (true)
        {
            if (token.IsCancellationRequested)
            {
                return null;
            }

            Task<BitmapSource?> pending;
            lock (Fetching)
            {
                if ((CachedThumbnail(cropped) ?? CachedThumbnail(original)) is { } cached)
                {
                    return cached;
                }

                if (!Fetching.TryGetValue(original.AbsoluteUri, out TaskCompletionSource<BitmapSource?>? current))
                {
                    owner = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    Fetching.Add(original.AbsoluteUri, owner);
                    break;
                }
                pending = current.Task;
            }
            try
            {
                return await pending.WaitAsync(token).ConfigureAwait(false);
            }
            // 最先请求的控件被回收，仍在显示头像的控件可接手。
            catch (OperationCanceledException) { }
        }
        BitmapSource? image = null;
        try
        {
            image = await load(cropped, token).ConfigureAwait(false);
            if (image == null && !token.IsCancellationRequested)
            {
                image = await load(original, token).ConfigureAwait(false);
            }

            return image;
        }
        finally
        {
            lock (Fetching)
            {
                Fetching.Remove(original.AbsoluteUri);
            }

            if (token.IsCancellationRequested)
            {
                owner.SetCanceled(token);
            }
            else
            {
                owner.SetResult(image);
            }
        }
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
