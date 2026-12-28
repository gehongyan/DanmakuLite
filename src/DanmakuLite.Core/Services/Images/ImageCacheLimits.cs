namespace DanmakuLite.Services.Images;

// 两端各自持有解码后的位图。像素预算控制大图，条目上限限制小图的索引和对象开销。
internal static class ImageCacheLimits
{
    internal const int ThumbnailSize = 96;
    internal const int PreviewSize = 320;
    internal const int MaximumBytes = 16 * 1024 * 1024;
    internal const int MaximumEntries = 512;

    internal static long BitmapBytes(int width, int height, int bitsPerPixel)
    {
        // 渲染时通常展开为 32 位像素。更高位深的图片按实际位深计算并对齐到整行。
        long stride = ((long)width * Math.Max(32, bitsPerPixel) + 31) / 32 * 4;
        return stride * height;
    }
}
