using Avalonia.Controls.Primitives.PopupPositioning;

namespace DanmakuLite.Desktop.Views.Composer;

// 表情贴着笑脸按钮右侧展开，译文从输入区左侧展开。靠屏幕边缘时优先上下翻转。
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

    internal ComposerFlyout(Control content)
    {
        Content = content;
        CustomPopupPlacementCallback = Position;
        if (content is EmojiCatalog)
        {
            FlyoutPresenterClasses.Add("emoji");
        }
    }

    private void Position(CustomPopupPlacement placement)
    {
        bool right = Content is EmojiCatalog;
        placement.AnchorRectangle = placement.AnchorRectangle.Inflate(new Thickness(0, 4));
        placement.Anchor = right ? PopupAnchor.TopRight : PopupAnchor.TopLeft;
        placement.Gravity = right ? PopupGravity.TopLeft : PopupGravity.TopRight;
    }
}
