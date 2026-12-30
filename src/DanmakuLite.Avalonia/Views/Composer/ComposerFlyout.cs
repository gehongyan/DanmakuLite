using Avalonia.Controls.Primitives.PopupPositioning;

namespace DanmakuLite.Desktop.Views.Composer;

// 贴着入口按钮展开，靠屏幕边缘时优先上下翻转。
internal sealed class ComposerFlyout : Flyout
{
    static ComposerFlyout()
    {
        PlacementProperty.OverrideDefaultValue<ComposerFlyout>(PlacementMode.Custom);
        OverlayDismissEventPassThroughProperty.OverrideDefaultValue<ComposerFlyout>(true);
        PlacementConstraintAdjustmentProperty.OverrideDefaultValue<ComposerFlyout>(
            PopupPositionerConstraintAdjustment.FlipY | PopupPositionerConstraintAdjustment.SlideX
            | PopupPositionerConstraintAdjustment.SlideY);
    }

    private readonly bool _alignRight;

    internal ComposerFlyout(Control content, bool alignRight = false)
    {
        _alignRight = alignRight || content is EmojiCatalog;
        Content = content;
        CustomPopupPlacementCallback = Position;
        if (content is EmojiCatalog)
        {
            FlyoutPresenterClasses.Add("emoji");
        }
    }

    private void Position(CustomPopupPlacement placement)
    {
        placement.AnchorRectangle = placement.AnchorRectangle.Inflate(new Thickness(0, 4));
        placement.Anchor = _alignRight ? PopupAnchor.TopRight : PopupAnchor.TopLeft;
        placement.Gravity = _alignRight ? PopupGravity.TopLeft : PopupGravity.TopRight;
    }
}
