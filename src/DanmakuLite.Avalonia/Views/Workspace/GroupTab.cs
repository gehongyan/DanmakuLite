using Avalonia.Automation;

namespace DanmakuLite.Desktop.Views.Workspace;

/// <summary>单栏标签和分栏拖动手柄分别使用 WPF 的两套布局，文字下划线不延伸到数字角标。</summary>
internal sealed class GroupTab : Button
{
    private readonly TextBlock? _label;
    private readonly TextBlock? _badge;
    private readonly Border? _count;
    private readonly Border? _underline;
    private int _unread = -1;
    private bool _selected;

    protected override Type StyleKeyOverride => typeof(Button);
    internal FeedGroup Group { get; }

    internal static Button CreateGrip(FeedGroup groups)
    {
        Button grip = new();
        ConfigureHandle(grip, new PaneHandle(groups));
        return grip;
    }

    private static void ConfigureHandle(Button button, PaneHandle info)
    {
        button.Classes.Add("panel-handle");
        button.Content = info.Label;
        button.Focusable = false;
        AutomationProperties.SetName(button, info.Name);
        ToolTip.SetTip(button, info.Tip);
    }

    internal GroupTab(FeedGroup group, string name, bool single, Action<FeedGroup> select)
    {
        Group = group;
        Click += (_, _) => select(group);
        if (!single)
        {
            ConfigureHandle(this, new PaneHandle(group, name));
            return;
        }

        AutomationProperties.SetName(this, name);
        Classes.Add("message-tab");
        _label = Ui.Text(name);
        _underline = new Border
        {
            Height = 2,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsVisible = false,
            IsHitTestVisible = false,
            RenderTransformOrigin = RelativePoint.Center
        };
        _underline.Bind(Border.BackgroundProperty, _underline.GetResourceObservable("Mint"));
        _badge = new OverlayText
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10,
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brushes.White
        };
        _count = new Border
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(3, 0),
            Height = 14,
            MinWidth = 14,
            Margin = new Thickness(0, 1, 7, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = _badge,
            IsVisible = false,
            Background = Brush.Parse("#C82B50")
        };
        Content = Ui.Row("Auto,Auto", new Panel { Children = { _label, _underline } }, _count);
        ToolTip.SetTip(this, $"{name} · 右键管理");
    }

    internal void Update(bool selected, int unread)
    {
        if (_underline == null || _badge == null || _count == null || _label == null)
        {
            return;
        }

        if (_selected != selected)
        {
            _selected = selected;
            Classes.Set("chosen", selected);
            _underline.IsVisible = selected;
            if (selected)
            {
                Reveal(_underline);
                Dispatcher.UIThread.Post(() =>
                {
                    if (_selected && IsEffectivelyVisible)
                    {
                        this.BringIntoView();
                    }
                }, DispatcherPriority.Loaded);
            }
        }

        if (_unread != unread)
        {
            _unread = unread;
            _label.Margin = new Thickness(7, 0, unread > 0 ? 2 : 7, 2);
            _count.IsVisible = unread > 0;
            _badge.Text = unread.ToString();
            AutomationProperties.SetItemStatus(this, unread == 0 ? "" : $"{unread} 条未读");
        }
    }

    private static void Reveal(Border line)
    {
        ScaleTransform scale = new(1, 1);
        line.RenderTransform = scale;
        Motion.Run(line, 145, progress => scale.ScaleX = 0.48 + 0.52 * progress,
            () => line.IsVisible && ReferenceEquals(line.RenderTransform, scale));
    }
}
