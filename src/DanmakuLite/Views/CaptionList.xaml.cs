using System.Collections.ObjectModel;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DanmakuLite.Effects;
using DanmakuLite.Presentation.Virtualization;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;

namespace DanmakuLite.Views;

/// <summary>显示当前字幕和可滚动的识别历史。</summary>
public partial class CaptionList
{
    private readonly CaptionScroll _motion = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(15)
    };
    private ScrollViewer? _scroll;
    private bool _scrollPending;

    internal bool Reviewing { get; private set; }
    internal event Action? ReviewChanged;

    /// <summary>创建支持字幕修订与译文更新的列表。</summary>
    public CaptionList()
    {
        InitializeComponent();
        Rows.AddHandler(ScrollBar.ScrollEvent, new ScrollEventHandler(ScrollBarMoved), true);
        Rows.PreviewKeyDown += (_, _) => StopMotion();
        _timer.Tick += (_, _) => Step();
        Unloaded += (_, _) => StopMotion();
    }

    internal string Title(TranslationMode mode) =>
        mode == TranslationMode.Baidu ? "百度 · 回看仅原文" : Reviewing ? "字幕回看" : "实时字幕";

    internal static string Hint(SpeechController speech, TranslationMode mode) =>
        speech.TranslationError ?? (mode == TranslationMode.Baidu
            ? TranslationWindow.BaiduCaptionNotice : "上滚回看字幕，下滚至底部恢复跟随");

    internal static bool HasTranslations(SpeechController speech)
    {
        for (int index = speech.CaptionLines.Count - 1; index >= 0; index--)
        {
            if (speech.CaptionLines[index].Translation != null)
            {
                return true;
            }
        }

        return false;
    }

    internal void Display(SpeechController speech)
    {
        ReadOnlyObservableCollection<CaptionLine> lines = speech.CaptionLines;
        bool opening = Rows.ItemsSource == null;
        Rows.DataContext = speech.LiveOnlyTranslation is { } translation && lines.Count != 0
            ? lines[^1] with { Translation = translation } : null;
        Empty.Visibility = lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        bool evicted = _motion.Observe(lines.Count == 0 ? null : lines[0].Id, lines.Count, !Reviewing);
        if (!opening)
        {
            if (evicted)
            {
                FollowLatest(animate: true);
            }
            else if (_motion.Restoring)
            {
                Dispatcher.InvokeAsync(RestoreReview, DispatcherPriority.Loaded);
            }
            return;
        }

        Rows.ItemsSource = lines;
        Reviewing = speech.CaptionsBehind > 0;
        if (Reviewing)
        {
            Rows.ScrollIntoView(lines[^(speech.CaptionsBehind + 1)]);
        }
        else
        {
            FollowLatest();
        }
    }

    internal void Reset()
    {
        _timer.Stop();
        _motion.Reset();
        Rows.ItemsSource = null;
        Rows.DataContext = null;
        Reviewing = false;
    }

    internal void Resume()
    {
        Review(false);
        FollowLatest(animate: true);
    }

    private void Review(bool reviewing)
    {
        if (reviewing == Reviewing || Rows.ItemsSource == null)
        {
            return;
        }

        Reviewing = reviewing;
        ReviewChanged?.Invoke();
    }

    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0 || _scroll is not { ScrollableHeight: > 0 } scroll)
        {
            return;
        }
        if (IsVisible && Motion.IsEnabledFor(this))
        {
            _motion.Wheel(scroll.VerticalOffset, scroll.ScrollableHeight, scroll.ViewportHeight,
                VisualTreeHelper.GetDpi(this).DpiScaleY, (double)e.Delta / Mouse.MouseWheelDeltaForOneLine,
                SystemParameters.WheelScrollLines);
            Review(scroll.ScrollableHeight - _motion.Target > 1);
            e.Handled = true;
            Step();
            return;
        }
        StopMotion();
        if (e.Delta > 0)
        {
            Review(true);
        }
    }

    private void ScrollBarMoved(object sender, ScrollEventArgs e)
    {
        if (e.OriginalSource is ScrollBar { Orientation: Orientation.Vertical } bar)
        {
            StopMotion();
            Review(e.NewValue < bar.Maximum - 1);
        }
    }

    private void Scrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer scroll)
        {
            return;
        }

        _scroll = scroll;
        if (Rows.ItemsSource == null)
        {
            return;
        }

        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
        {
            if (!Reviewing)
            {
                FollowLatest(animate: e.ExtentHeightChange > 0 && e.ViewportHeightChange == 0);
            }
            else if (scroll.ScrollableHeight <= 0)
            {
                Review(false);
            }
        }
        else if (e.VerticalChange != 0 && !_motion.Active && !_motion.Restoring)
        {
            Review(scroll.ScrollableHeight - scroll.VerticalOffset > 1);
        }
        if (Reviewing && !_motion.Active && !_motion.Restoring)
        {
            Point center = new(Rows.ActualWidth / 2, Rows.ActualHeight / 2);
            if (Rows.InputHitTest(center) is DependencyObject hit
                && ItemsControl.ContainerFromElement(Rows, hit) is ListBoxItem { DataContext: CaptionLine line } row
                && line.Id is { } id)
            {
                _motion.Remember(id, row.TranslatePoint(default, Rows).Y);
            }
        }
    }

    private void RestoreReview()
    {
        if (Reviewing && _motion.Restoring && _scroll != null)
        {
            double offset = _motion.Restore(_scroll.VerticalOffset,
                index => Row(index)?.TranslatePoint(default, Rows).Y);
            _scroll.ScrollToVerticalOffset(offset);
        }
    }

    private void FollowLatest(bool animate = false)
    {
        if (_scrollPending || Rows.Items.Count == 0)
        {
            return;
        }

        _scrollPending = true;
        Dispatcher.InvokeAsync(() =>
        {
            _scrollPending = false;
            if (Reviewing || Rows.Items.Count == 0)
            {
                return;
            }

            if (_scroll == null)
            {
                Rows.ScrollIntoView(Rows.Items[^1]);
            }
            else
            {
                double start = _motion.FollowStart(_scroll.VerticalOffset, _scroll.ScrollableHeight, RowHeight);
                _motion.Move(start, _scroll.ScrollableHeight, _scroll.ViewportHeight,
                    VisualTreeHelper.GetDpi(this).DpiScaleY, animate && IsVisible && Motion.IsEnabledFor(this));
                Step();
            }
        }, DispatcherPriority.Loaded);
    }

    private ListBoxItem? Row(int index) => Rows.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem;

    private double RowHeight(int index) => Row(index)?.ActualHeight ?? 0;

    private void Step()
    {
        if (_scroll == null || Rows.ItemsSource == null)
        {
            StopMotion();
            return;
        }
        double next = _motion.Next(IsVisible && Motion.IsEnabledFor(this));
        if (next != _scroll.VerticalOffset)
        {
            _scroll.ScrollToVerticalOffset(next);
        }
        _timer.IsEnabled = _motion.Active;
    }

    private void StopMotion()
    {
        _timer.Stop();
        _motion.Stop();
    }
}
