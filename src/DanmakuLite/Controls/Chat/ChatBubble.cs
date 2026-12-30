using System.Runtime.CompilerServices;
using DanmakuLite.Presentation;

namespace DanmakuLite.Controls;

// 同一张气泡图只构建一次冻结画刷。随缓存淘汰时不持有对应的位图。
internal sealed class ChatBubble : CdnThumbnail
{
    private static readonly ConditionalWeakTable<ImageSource, ImageBrush[]> Patches = new();
    private readonly SolidColorBrush? _tint;
    internal BubbleStyle Art { get; }

    internal ChatBubble(BubbleStyle art) : base(Stretch.Fill, highResolution: true)
    {
        Art = art;
        IsHitTestVisible = false;
        Panel.SetZIndex(this, -1);
        if (art.Tint is uint argb)
        {
            _tint = new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16),
                (byte)(argb >> 8), (byte)argb));
            _tint.Freeze();
        }
        Url = art.ImageUrl;
    }

    protected override void OnRender(DrawingContext context)
    {
        if (_tint != null)
        {
            context.DrawRoundedRectangle(_tint, null, new Rect(RenderSize), 4, 4);
        }
        if (ThumbnailSource is not { } source)
        {
            return;
        }

        ImageBrush[] patches = Patches.GetValue(source, CreatePatches);
        for (int row = 0; row < 3; row++)
        {
            BubbleSlice y = BubbleSlice.Row(row, RenderSize.Height);
            for (int column = 0; column < 3; column++)
            {
                BubbleSlice x = BubbleSlice.Column(column, RenderSize.Width);
                if (x.Length > 0 && y.Length > 0)
                {
                    Rect target = new(x.Offset, y.Offset, x.Length, y.Length);
                    context.DrawRectangle(patches[row * 3 + column], null, target);
                }
            }
        }
    }

    private static ImageBrush[] CreatePatches(ImageSource image)
    {
        ImageBrush[] patches = new ImageBrush[9];
        for (int i = 0; i < patches.Length; i++)
        {
            BubbleSlice x = BubbleSlice.Column(i % 3, 0);
            BubbleSlice y = BubbleSlice.Row(i / 3, 0);
            ImageBrush brush = new(image)
            {
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = new Rect(x.Source, y.Source, x.Span, y.Span),
                Stretch = Stretch.Fill
            };
            brush.Freeze();
            patches[i] = brush;
        }
        return patches;
    }
}
