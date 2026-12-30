using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Rendering;

namespace DanmakuLite.Desktop.Views.Composer;

// 与消息行共用灯牌绘制。只有进入可视树才保留图像订阅，收起或滚出列表时立即释放。
internal sealed class ComposerBadge : Control
{
    private readonly ChatViewModel _model;
    private readonly ImageCache _images;
    private readonly FanMedal _medal;
    private Palette? _palette;
    private BadgeRun? _run;

    internal ComposerBadge(FanMedal medal, ChatViewModel model, ImageCache images)
    {
        _medal = medal;
        _model = model;
        _images = images;
        Ui.Hint(this, $"{medal.Name} · {medal.Level} 级");
        AttachedToVisualTree += (_, _) => InvalidateMeasure();
        DetachedFromVisualTree += (_, _) =>
        {
            _run?.Dispose();
            _run = null;
        };
    }

    internal double NaturalWidth()
    {
        using BadgeRun run = Create();
        return run.ContentWidth;
    }

    protected override Size MeasureOverride(Size availableSize) => new(Run.ContentWidth, 18);

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        Run.Draw(context, new Point(0, (Bounds.Height - 18) / 2));
    }

    private BadgeRun Run
    {
        get
        {
            if (_run == null || _palette != Palette.Current)
            {
                _run?.Dispose();
                _run = Create();
                _palette = Palette.Current;
            }
            return _run;
        }
    }

    private BadgeRun Create() => new(_medal, new FeedTypography(_model, Palette.Current), _images,
        InvalidateVisual, fullMedal: true);
}
