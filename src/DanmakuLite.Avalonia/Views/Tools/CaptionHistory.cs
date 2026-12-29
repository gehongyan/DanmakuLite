using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Presentation.Virtualization;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Views.Tools;

/// <summary>字幕条和独立面板共用虚拟化列表。只在跟随状态下滚动到末尾。</summary>
internal sealed class CaptionHistory : UserControl
{
    private readonly SpeechController _speech;
    private readonly ListBox _lines;
    private readonly TextBlock _empty = Ui.Text("正在连接语音…", "subtle");
    private readonly CaptionScroll _motion = new();
    private TopLevel? _frame;
    private ScrollViewer? _scroll;
    private bool _scheduled;

    internal bool Reviewing { get; private set; }
    internal event Action? ReviewChanged;

    internal CaptionHistory(SpeechController speech, DesktopActions desktop)
    {
        _speech = speech;
        _lines = new ListBox
        {
            ItemTemplate = new FuncDataTemplate<CaptionLine>(
                (_, _) => new CaptionItem(speech, desktop), supportsRecycling: true),
            AutoScrollToSelectedItem = false,
            Focusable = false
        };
        AutomationProperties.SetName(_lines, "字幕历史");
        _lines.AddHandler(ScrollViewer.ScrollChangedEvent, Scrolled);
        _lines.AddHandler(PointerWheelChangedEvent, Wheel, RoutingStrategies.Tunnel);
        _lines.AddHandler(PointerPressedEvent, (_, _) => _motion.Stop(), RoutingStrategies.Tunnel);
        _lines.AddHandler(KeyDownEvent, (_, _) => _motion.Stop(), RoutingStrategies.Tunnel);
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.IsHitTestVisible = false;
        Content = new Panel { Children = { _lines, _empty } };
        DetachedFromVisualTree += (_, _) => Reset();
    }

    internal bool HasTranslations =>
        _speech.LiveOnlyTranslation != null || _speech.CaptionLines.Any(line => line.Translation != null);

    internal string Title(TranslationMode mode) => mode == TranslationMode.Baidu
        ? "百度 · 回看仅原文" : Reviewing ? "字幕回看" : "实时字幕";

    internal string Hint(TranslationMode mode) => _speech.TranslationError ?? (mode == TranslationMode.Baidu
        ? "仅当前句显示译文，回看只显示原文。" : "上滚回看字幕，下滚至底部恢复跟随");

    internal void Display()
    {
        var lines = _speech.CaptionLines;
        _empty.IsVisible = lines.Count == 0;
        bool evicted = _motion.Observe(lines.Count == 0 ? null : lines[0].Id, lines.Count, !Reviewing);
        if (_lines.ItemsSource != null)
        {
            if (evicted)
            {
                Follow(animate: true);
            }
            else if (_motion.Restoring)
            {
                Dispatcher.UIThread.Post(RestoreReview, DispatcherPriority.Loaded);
            }
            return;
        }
        _lines.ItemsSource = lines;
        Reviewing = _speech.CaptionsBehind > 0;
        if (Reviewing && _lines.ItemCount > _speech.CaptionsBehind)
        {
            _lines.ScrollIntoView(_lines.ItemCount - _speech.CaptionsBehind - 1);
        }
        else
        {
            Follow();
        }
    }

    internal void Reset()
    {
        _motion.Reset();
        _lines.ItemsSource = null;
        _scroll = null;
        Reviewing = false;
    }

    internal void Resume()
    {
        Review(false);
        Follow(animate: true);
    }

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0 || _scroll == null || _scroll.Extent.Height <= _scroll.Viewport.Height)
        {
            return;
        }
        if (Motion.Enabled(this) && TopLevel.GetTopLevel(this) is { } root)
        {
            double maximum = _scroll.Extent.Height - _scroll.Viewport.Height;
            _motion.Wheel(_scroll.Offset.Y, maximum, _scroll.Viewport.Height, root.RenderScaling,
                e.Delta.Y, Motion.WheelLines);
            Review(maximum - _motion.Target > 1);
            e.Handled = true;
            Step(root);
            return;
        }
        _motion.Stop();
        if (e.Delta.Y > 0)
        {
            Review(true);
        }
    }

    private void Review(bool value)
    {
        if (Reviewing != value && _lines.ItemsSource != null)
        {
            Reviewing = value;
            ReviewChanged?.Invoke();
        }
    }

    private void Scrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroll || _lines.ItemsSource == null)
        {
            return;
        }
        _scroll = scroll;
        double height = scroll.Extent.Height - scroll.Viewport.Height;
        if (e.ExtentDelta.Y != 0 || e.ViewportDelta.Y != 0)
        {
            if (!Reviewing)
            {
                Follow(animate: e.ExtentDelta.Y > 0 && e.ViewportDelta.Y == 0);
            }
            else if (height <= 0)
            {
                Review(false);
            }
        }
        else if (e.OffsetDelta.Y != 0 && !_motion.Active && !_motion.Restoring)
        {
            Review(height - scroll.Offset.Y > 1);
        }
        if (Reviewing && !_motion.Active && !_motion.Restoring)
        {
            Point center = new(_lines.Bounds.Width / 2, _lines.Bounds.Height / 2);
            if (_lines.InputHitTest(center) is Control { DataContext: CaptionLine line }
                && line.Id is { } id && _lines.ContainerFromItem(line)?.TranslatePoint(default, _lines) is { } origin)
            {
                _motion.Remember(id, origin.Y);
            }
        }
    }

    private void RestoreReview()
    {
        if (Reviewing && _motion.Restoring && _scroll != null)
        {
            double offset = _motion.Restore(_scroll.Offset.Y, index =>
                _lines.ContainerFromIndex(index)?.TranslatePoint(default, _lines)?.Y);
            _scroll.SetCurrentValue(ScrollViewer.OffsetProperty, new Vector(_scroll.Offset.X, offset));
        }
    }

    private void Follow(bool animate = false)
    {
        if (_scheduled || Reviewing || _lines.ItemCount == 0)
        {
            return;
        }
        _scheduled = true;
        Dispatcher.UIThread.Post(() =>
        {
            _scheduled = false;
            if (Reviewing || !IsEffectivelyVisible || _lines.ItemCount == 0)
            {
                return;
            }
            // 多行或双语的一句可能比视口还高，实时跟随要露出句尾。
            if (_scroll != null && TopLevel.GetTopLevel(this) is { } root)
            {
                double maximum = Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);
                double start = _motion.FollowStart(_scroll.Offset.Y, maximum, RowHeight);
                _motion.Move(start, maximum, _scroll.Viewport.Height, root.RenderScaling,
                    animate && Motion.Enabled(this));
                Step(root);
            }
            else
            {
                _lines.ScrollIntoView(_lines.ItemCount - 1);
            }
        }, DispatcherPriority.Loaded);
    }

    private double RowHeight(int index) => _lines.ContainerFromIndex(index)?.Bounds.Height ?? 0;

    private void Step(TopLevel root)
    {
        if (_scroll == null)
        {
            return;
        }
        double next = _motion.Next(IsEffectivelyVisible && Motion.Enabled(this));
        _scroll.SetCurrentValue(ScrollViewer.OffsetProperty, new Vector(_scroll.Offset.X, next));
        if (_motion.Active && root != _frame)
        {
            _frame = root;
            root.RequestAnimationFrame(Tick);
        }
    }

    private void Tick(TimeSpan timestamp)
    {
        TopLevel? root = _frame;
        _frame = null;
        if (_motion.Active && root != null && TopLevel.GetTopLevel(this) == root)
        {
            Step(root);
        }
    }
}
