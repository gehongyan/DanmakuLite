using System.Windows.Controls.Primitives;
using DanmakuLite.Models.Layout;
using AutomationProperties = System.Windows.Automation.AutomationProperties;

namespace DanmakuLite.Views.Workspace;

internal partial class PaneSurface
{
    internal FeedGroup Groups { get; }
    private readonly MessagePane? _pane;
    private int _unread = -1;
    internal bool Floating { get; }
    internal string Title { get; }
    internal event Action<FeedGroup, bool>? Drag;
    internal event Action? CancelDrag;
    internal event Action<FeedGroup, ContextMenu>? MenuRequested;

    internal PaneSurface(
        MessagePane pane,
        bool floating,
        IReadOnlyList<EventGroup>? custom = null) : this(pane.Groups, pane.Content, floating, custom)
    {
        _pane = pane;
    }

    internal PaneSurface(
        FeedGroup groups,
        FrameworkElement content,
        bool floating,
        IReadOnlyList<EventGroup>? custom = null)
    {
        InitializeComponent();
        Groups = groups;
        (FeedGroup Group, string Name)[] labels = EventGroup.BuiltIn.Concat((custom ?? []).Select(item =>
            (Group: item.Id, item.Name)))
            .Where(item => groups.HasFlag(item.Group)).ToArray();
        Title = string.Join(" · ", labels.Select(item => item.Name));
        Floating = floating;
        MarkPaneRead.ToolTip = $"一键已读 · {Title}";
        AutomationProperties.SetName(MarkPaneRead, $"{Title}面板一键已读");
        Body.Children.Add(content);
        MarkPaneRead.Visibility = Visibility.Collapsed;
        if (!System.Numerics.BitOperations.IsPow2((uint)Groups))
        {
            AddHandle(Groups, "⠿", "整栏");
        }

        foreach ((FeedGroup group, string? label) in labels)
        {
            AddHandle(group, label, label);
        }
    }

    internal void UpdateUnread(bool manual)
    {
        if (_pane == null)
        {
            return;
        }

        int count = _pane.UnreadCount;
        MarkPaneRead.Visibility = manual || count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_unread == count)
        {
            return;
        }

        _unread = count;
        MarkPaneRead.IsEnabled = count > 0;
        PendingBadge.Visibility = Pending.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Pending.Text = count == 0 ? "" : $"待处理 {count}";
        AutomationProperties.SetItemStatus(MarkPaneRead, Pending.Text);
    }

    private void AddHandle(FeedGroup group, string label, string name)
    {
        Thumb handle = new()
        {
            DataContext = label,
            Focusable = false,
            ToolTip = (group & FeedGroup.Tools) != 0 ? $"拖动{name}到边缘拆分，窗外浮动 · 点击管理面板" :
                $"拖动{name}到中央合并，边缘拆分，窗外浮动" + (label == "⠿" ? "" : " · 点击管理订阅")
        };
        if (System.Numerics.BitOperations.IsPow2((uint)group))
        {
            ContextMenu menu = new();
            handle.ContextMenu = menu;
            handle.ContextMenuOpening += (_, _) => MenuRequested?.Invoke(group, menu);
        }
        AutomationProperties.SetName(handle, $"拖动{name}");
        handle.DragDelta += (_, _) => Drag?.Invoke(group, false);
        handle.DragCompleted += (_, e) =>
        {
            if (e.Canceled)
            {
                CancelDrag?.Invoke();
            }
            else if (Math.Abs(e.HorizontalChange) + Math.Abs(e.VerticalChange) < 5)
            {
                CancelDrag?.Invoke();
                if (handle.ContextMenu is not { } menu || !handle.IsVisible)
                {
                    return;
                }

                MenuRequested?.Invoke(group, menu);
                menu.PlacementTarget = handle;
                menu.Placement = PlacementMode.Bottom;
                menu.IsOpen = true;
            }
            else
            {
                Drag?.Invoke(group, true);
            }
        };
        handle.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                handle.CancelDrag();
            }
        };
        Handles.Children.Insert(Handles.Children.Count - 1, handle);
    }

    internal DockPosition Position(Point point)
    {
        if (Floating)
        {
            return DockPosition.Center;
        }

        double x = point.X / ActualWidth, y = point.Y / ActualHeight;
        if (x < .23)
        {
            return DockPosition.Left;
        }

        if (x > .77)
        {
            return DockPosition.Right;
        }

        if (y < .25)
        {
            return DockPosition.Top;
        }

        if (y > .75)
        {
            return DockPosition.Bottom;
        }

        return DockPosition.Center;
    }

    internal void Preview(DockPosition? position, string? label)
    {
        DropHint.Visibility = label == null ? Visibility.Collapsed : Visibility.Visible;
        if (label == null)
        {
            return;
        }

        Hint.Text = label;
        double w = ActualWidth / 2;
        double h = ActualHeight / 2;
        DropHint.Margin = position switch
        {
            DockPosition.Left => new Thickness(3, 3, w, 3),
            DockPosition.Right => new Thickness(w, 3, 3, 3),
            DockPosition.Top => new Thickness(3, 3, 3, h),
            DockPosition.Bottom => new Thickness(3, h, 3, 3),
            _ => new Thickness(3)
        };
    }
}
