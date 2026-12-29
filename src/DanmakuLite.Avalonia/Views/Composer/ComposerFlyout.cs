namespace DanmakuLite.Desktop.Views.Composer;

// 表情面板与草稿译文都从整个编辑区左上角展开，空间不够时由平台翻转或平移。
internal sealed class ComposerFlyout : Flyout
{
    static ComposerFlyout()
    {
        PlacementProperty.OverrideDefaultValue<ComposerFlyout>(PlacementMode.TopEdgeAlignedLeft);
        VerticalOffsetProperty.OverrideDefaultValue<ComposerFlyout>(-4);
    }

    internal ComposerFlyout(Control content) => Content = content;
}
