using System.Buffers.Binary;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using DanmakuLite.Services.Images;
using Imazen.WebP;
using Drawing = System.Drawing;

namespace DanmakuLite.Controls;

internal static class GiftDecoder
{
    internal static BitmapSource? Poster(Stream stream, CancellationToken token)
    {
        using GiftFrames<BitmapSource>? preview = Decode(stream, token, firstOnly: true);
        return preview?.At(0);
    }

    internal static GiftFrames<BitmapSource>? Decode(Stream stream, CancellationToken token, bool firstOnly = false)
    {
        if (stream.Length is < 12 or > CdnImages.MaxBytes)
        {
            return null;
        }

        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        try
        {
            if (bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
            {
                return DecodeWebP(bytes, token, firstOnly);
            }
            if (bytes.AsSpan(0, 3).SequenceEqual("GIF"u8))
            {
                return DecodeGif(bytes, token, firstOnly);
            }
        }
        catch (Exception error) when (error is ExternalException or InvalidDataException or ArgumentException
            or InvalidOperationException or NotSupportedException or DllNotFoundException or EntryPointNotFoundException
            or BadImageFormatException)
        {
            // 损坏、缺少解码组件或不支持的格式都交还给静态缩略图。
        }
        return null;
    }

    private static GiftFrames<BitmapSource>? DecodeWebP(byte[] data, CancellationToken token, bool firstOnly)
    {
        if (!WebPInfo.TryGetSize(data, out int width, out int height)
            || !GiftFrames<BitmapSource>.Accepts(width, height, 1))
        {
            return null;
        }

        using AnimDecoder decoder = new(data, useThreads: false);
        int count = GiftFrames<BitmapSource>.FrameLimit(width, height, firstOnly ? 1 : decoder.Info.FrameCount);
        if (count == 0)
        {
            return null;
        }

        GiftFrames<BitmapSource> result = new();
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            AnimFrame? frame = decoder.GetNextFrame();
            if (frame == null || frame.Width != width || frame.Height != height)
            {
                return null;
            }
            BitmapSource full = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null,
                frame.Pixels, width * 4);
            double scale = Math.Min(1, (double)GiftFrames<BitmapSource>.Edge / Math.Max(width, height));
            BitmapSource scaled = scale < 1 ? new TransformedBitmap(full, new ScaleTransform(scale, scale)) : full;
            // 拷贝缩略图像素后放开整张原始画布及其解码缓冲。
            WriteableBitmap thumbnail = new(scaled);
            thumbnail.Freeze();
            result.Add(thumbnail, frame.DurationMs);
        }
        return result;
    }

    private static GiftFrames<BitmapSource>? DecodeGif(byte[] data, CancellationToken token, bool firstOnly)
    {
        int width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6));
        int height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8));
        if (!GiftFrames<BitmapSource>.Accepts(width, height, 1))
        {
            return null;
        }

        using MemoryStream input = new(data, writable: false);
        using Drawing.Image image = Drawing.Image.FromStream(input);
        int count = GiftFrames<BitmapSource>.FrameLimit(width, height,
            firstOnly ? 1 : image.GetFrameCount(FrameDimension.Time));
        if (count == 0)
        {
            return null;
        }
        const int delayTag = 0x5100;
        byte[]? delays = image.PropertyIdList.Contains(delayTag) ? image.GetPropertyItem(delayTag)?.Value : null;
        int edge = GiftFrames<BitmapSource>.Edge;
        double scale = (double)edge / Math.Max(width, height);
        float w = (float)(width * scale);
        float h = (float)(height * scale);
        using Drawing.Bitmap canvas = new(edge, edge, Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using Drawing.Graphics graphics = Drawing.Graphics.FromImage(canvas);
        GiftFrames<BitmapSource> result = new();
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            image.SelectActiveFrame(FrameDimension.Time, i);
            graphics.Clear(Drawing.Color.Transparent);
            graphics.DrawImage(image, (edge - w) / 2, (edge - h) / 2, w, h);
            int delay = delays != null && delays.Length >= (i + 1) * 4
                ? BinaryPrimitives.ReadInt32LittleEndian(delays.AsSpan(i * 4)) : 10;
            BitmapData pixels = canvas.LockBits(new Drawing.Rectangle(0, 0, edge, edge),
                ImageLockMode.ReadOnly, Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try
            {
                BitmapSource bitmap = BitmapSource.Create(edge, edge, 96, 96, PixelFormats.Pbgra32, null,
                    pixels.Scan0, pixels.Stride * edge, pixels.Stride);
                bitmap.Freeze();
                result.Add(bitmap, delay is > 0 and <= 1000 ? delay * 10 : 100);
            }
            finally
            {
                canvas.UnlockBits(pixels);
            }
        }
        return result;
    }
}
