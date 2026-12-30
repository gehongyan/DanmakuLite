using Avalonia.Media.Imaging;
using Avalonia.Platform;
using DanmakuLite.Services.Images;
using SkiaSharp;

namespace DanmakuLite.Desktop.Controls.Images;

internal static class GiftDecoder
{
    internal static GiftFrames<Bitmap>? Decode(Stream stream, CancellationToken token)
    {
        if (stream.Length is < 12 or > CdnImages.MaxBytes)
        {
            return null;
        }

        using SKData data = SKData.Create(stream);
        using SKCodec? codec = SKCodec.Create(data);
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Webp or SKEncodedImageFormat.Gif))
        {
            return null;
        }

        int width = codec.Info.Width;
        int height = codec.Info.Height;
        int count = GiftFrames<Bitmap>.FrameLimit(width, height, Math.Max(1, codec.FrameCount));
        if (count == 0)
        {
            return null;
        }

        SKImageInfo info = new(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKBitmap canvas = new(info);
        int edge = GiftFrames<Bitmap>.Edge;
        double scale = (double)edge / Math.Max(width, height);
        int targetWidth = Math.Max(1, (int)Math.Round(width * scale));
        int targetHeight = Math.Max(1, (int)Math.Round(height * scale));
        using SKBitmap small = new(targetWidth, targetHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        SKSamplingOptions sampling = new(SKFilterMode.Linear);
        GiftFrames<Bitmap>? result = new();
        try
        {
            int previous = -1;
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                bool timed = codec.GetFrameInfo(i, out SKCodecFrameInfo frame);
                // RestorePrevious 的画面不能直接作为下一帧的背景，交由 Skia 还原所需的参考帧。
                int prior = timed && frame.RequiredFrame >= 0 && frame.RequiredFrame == previous ? previous : -1;
                SKCodecOptions options = new(i, prior);
                if (codec.GetPixels(info, canvas.GetPixels(), options) != SKCodecResult.Success
                    || !canvas.ScalePixels(small, sampling))
                {
                    return null;
                }

                Bitmap bitmap = new(PixelFormats.Bgra8888, AlphaFormat.Premul, small.GetPixels(),
                    new PixelSize(targetWidth, targetHeight), new Vector(96, 96), small.RowBytes);
                result.Add(bitmap, timed && frame.Duration > 0 ? frame.Duration : 100);
                previous = i;
            }

            GiftFrames<Bitmap> complete = result;
            result = null;
            return complete;
        }
        finally
        {
            result?.Dispose();
        }
    }
}
