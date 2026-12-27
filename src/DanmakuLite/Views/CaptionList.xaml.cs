using System.Collections.ObjectModel;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;

namespace DanmakuLite.Views;

/// <summary>显示当前字幕和可滚动的识别历史。</summary>
public partial class CaptionList
{
    private ScrollViewer? _scroll;
    private bool _scrollPending;

    internal bool Reviewing { get; private set; }
    internal event Action? ReviewChanged;

    /// <summary>创建支持字幕修订与译文更新的列表。</summary>
    public CaptionList()
    {
        InitializeComponent();
        Rows.AddHandler(ScrollBar.ScrollEvent, new ScrollEventHandler(ScrollBarMoved), true);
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
        if (!opening)
        {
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
        Rows.ItemsSource = null;
        Rows.DataContext = null;
        Reviewing = false;
    }

    internal void Resume()
    {
        Review(false);
        FollowLatest();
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
        if (e.Delta > 0 && _scroll is { ScrollableHeight: > 0 })
        {
            Review(true);
        }
    }

    private void ScrollBarMoved(object sender, ScrollEventArgs e)
    {
        if (e.OriginalSource is ScrollBar { Orientation: Orientation.Vertical } bar)
        {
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
                FollowLatest();
            }
            else if (scroll.ScrollableHeight <= 0)
            {
                Review(false);
            }
        }
        else if (e.VerticalChange != 0)
        {
            Review(scroll.ScrollableHeight - scroll.VerticalOffset > 1);
        }
    }

    private void FollowLatest()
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
                _scroll.ScrollToEnd();
            }
        }, DispatcherPriority.Loaded);
    }
}
