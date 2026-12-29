using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Views.Tools;

/// <summary>字幕条和独立面板共用虚拟化列表。只在跟随状态下滚动到末尾。</summary>
internal sealed class CaptionHistory : UserControl
{
    private readonly SpeechController _speech;
    private readonly ListBox _lines;
    private readonly TextBlock _empty = Ui.Text("正在连接语音…", "subtle");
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
        _empty.IsVisible = _speech.CaptionLines.Count == 0;
        if (_lines.ItemsSource != null)
        {
            return;
        }
        _lines.ItemsSource = _speech.CaptionLines;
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
        _lines.ItemsSource = null;
        _scroll = null;
        Reviewing = false;
    }

    internal void Resume()
    {
        Review(false);
        Follow();
    }

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y > 0 && _scroll != null && _scroll.Extent.Height > _scroll.Viewport.Height)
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
                Follow();
            }
            else if (height <= 0)
            {
                Review(false);
            }
        }
        else if (e.OffsetDelta.Y != 0)
        {
            Review(height - scroll.Offset.Y > 1);
        }
    }

    private void Follow()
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
            if (_scroll != null)
            {
                _scroll.ScrollToEnd();
            }
            else
            {
                _lines.ScrollIntoView(_lines.ItemCount - 1);
            }
        }, DispatcherPriority.Loaded);
    }
}
