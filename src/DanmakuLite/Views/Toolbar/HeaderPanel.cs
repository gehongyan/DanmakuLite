using DanmakuLite.Controls;

namespace DanmakuLite.Views.Toolbar;

// Title、Details、Actions 依次叠放。快捷栏始终按展开宽度布局，只有收起宽度占用标题空间。
internal sealed class HeaderPanel : Panel
{
    private const double Gap = 10;
    private const double FadeWidth = 28;
    private const double MinimumVisibleWidth = 42;

    private UIElement Title => InternalChildren[0];
    private RoomDetails Details => (RoomDetails)InternalChildren[1];
    private ShortcutBar Actions => (ShortcutBar)InternalChildren[2];

    protected override void OnVisualChildrenChanged(DependencyObject visualAdded, DependencyObject visualRemoved)
    {
        base.OnVisualChildrenChanged(visualAdded, visualRemoved);
        if (visualRemoved is ShortcutBar previous)
        {
            previous.ExpansionChanged -= UpdateFade;
        }
        if (visualAdded is ShortcutBar current)
        {
            current.ExpansionChanged += UpdateFade;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double gap = Actions.HasActions ? Gap : 0;
        double minimum = Actions.HasActions ? gap + ShortcutLayout.HintWidth : 0;
        double width = availableSize.Width;
        double height = availableSize.Height;
        Title.Measure(new Size(Math.Max(0, width - minimum), height));
        double free = Math.Max(0, width - Title.DesiredSize.Width - gap);
        Actions.MeasureForHeader(availableSize, free);
        Details.Measure(new Size(Math.Max(0, free - Actions.RestingWidth), height));

        double required = Title.DesiredSize.Width + Details.DesiredSize.Width + gap + Actions.RestingWidth;
        double contentHeight = Math.Max(Title.DesiredSize.Height, Details.DesiredSize.Height);
        return new Size(Math.Min(width, required), Math.Max(contentHeight, Actions.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double titleWidth = Title.DesiredSize.Width;
        double gap = Actions.HasActions ? Gap : 0;
        double detailsWidth = Math.Max(0, finalSize.Width - titleWidth - gap - Actions.RestingWidth);
        double actionWidth = Actions.DesiredSize.Width;
        Title.Arrange(new Rect(0, 0, titleWidth, finalSize.Height));
        Details.Arrange(new Rect(titleWidth, 0, detailsWidth, finalSize.Height));
        Actions.Arrange(new Rect(finalSize.Width - actionWidth, 0, actionWidth, finalSize.Height));
        UpdateFade();
        return finalSize;
    }

    private void UpdateFade()
    {
        double edge = Actions.IsExpanded ? VisualTreeHelper.GetOffset(Actions).X : double.PositiveInfinity;
        // 左边连头像都放不下时，避免留下半个头像或零碎笔画。
        if (edge < MinimumVisibleWidth)
        {
            edge = 0;
        }

        Transform movement = Actions.Clip?.Transform ?? Transform.Identity;
        FadeContent(Title, edge, movement);
        FadeContent(Details, edge - VisualTreeHelper.GetOffset(Details).X, movement);
    }

    private static void FadeContent(UIElement content, double edge, Transform movement)
    {
        if (edge >= content.RenderSize.Width || content.Visibility == Visibility.Collapsed)
        {
            if (content.OpacityMask != null)
            {
                content.ClearValue(OpacityMaskProperty);
                content.ClearValue(IsHitTestVisibleProperty);
            }
            return;
        }

        // 仅改变左侧内容的 alpha，背景和前景的全局不透明度保持独立。
        if (content.OpacityMask is not LinearGradientBrush mask)
        {
            mask = new LinearGradientBrush(Colors.Black, Colors.Transparent, 0)
            {
                MappingMode = BrushMappingMode.Absolute
            };
            content.OpacityMask = mask;
        }
        mask.StartPoint = new Point(edge - FadeWidth, 0);
        mask.EndPoint = new Point(edge, 0);
        mask.Transform = movement;
        content.IsHitTestVisible = edge > 0;
    }
}
