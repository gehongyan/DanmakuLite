namespace DanmakuLite.Interop;

internal static class BackdropSampler
{
    // 高不透明度下反推会大幅放大舍入和合成误差。
    internal const byte MaxFillAlpha = 204;

    internal static byte[] Sample(WindowRect bounds, Color fill, Point[] points)
    {
        // 在同一线程获取和释放桌面 DC，只保留亮度，不保存画面。
        using ScreenDc dc = NativeMethods.GetDc(0);
        if (dc.IsInvalid)
        {
            return [];
        }

        return Sample(bounds, fill, points, dc.GetPixel);
    }

    internal static byte[] Sample(
        WindowRect bounds,
        Color fill,
        ReadOnlySpan<Point> points,
        Func<int, int, uint> readPixel)
    {
        byte[] samples = new byte[12];
        int count = 0;
        if (fill.A < MaxFillAlpha)
        {
            foreach (Point point in points)
            {
                int x = (int)Math.Round(point.X), y = (int)Math.Round(point.Y);
                if (x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom)
                {
                    continue;
                }

                Read(x, y, fill);
                if (count == samples.Length)
                {
                    break;
                }
            }
            if (count >= 3)
            {
                return samples[..count];
            }
        }

        // 内部点不足时单独取外沿，避免把两组不同位置的亮度混在一起。
        count = 0;
        for (int i = 1; i <= 3; i++)
        {
            int x = bounds.Left + (bounds.Right - bounds.Left) * i / 4;
            int y = bounds.Top + (bounds.Bottom - bounds.Top) * i / 4;
            Read(x, bounds.Top - 3);
            Read(x, bounds.Bottom + 2);
            Read(bounds.Left - 3, y);
            Read(bounds.Right + 2, y);
        }
        return count == samples.Length ? samples : samples[..count];

        void Read(int x, int y, Color overlay = default)
        {
            uint color = readPixel(x, y);
            if (color == uint.MaxValue)
            {
                return; // CLR_INVALID，例如屏幕外的坐标。
            }

            uint red = color & 255, green = color >> 8 & 255, blue = color >> 16 & 255;
            double measured = (red * 299 + green * 587 + blue * 114) / 1000d;
            if (overlay.A != 0)
            {
                // 可见亮度 = 底色亮度 × α + 桌面亮度 × (1 - α)。
                double tint = (overlay.R * 299 + overlay.G * 587 + overlay.B * 114) / 1000d;
                measured = (measured * 255 - tint * overlay.A) / (255 - overlay.A);
            }
            samples[count++] = (byte)Math.Clamp((int)(measured + 0.5), 0, 255);
        }
    }
}
