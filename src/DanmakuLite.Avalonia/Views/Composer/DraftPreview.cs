using Avalonia.Automation;
using Avalonia.Controls.Primitives;

namespace DanmakuLite.Desktop.Views.Composer;

/// <summary>译文只替换本次预览的草稿。关闭浮层、切换房间或再次编辑都会取消旧请求。</summary>
internal sealed class DraftPreview : UserControl
{
    private readonly Flyout _popup;
    private readonly TextBlock _original = Ui.Text("", null, true);
    private readonly TextBlock _result = Ui.Text("", null, true);
    private readonly TranslationCredit _credit = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _adopt;
    private CancellationTokenSource? _request;

    internal bool IsOpen => _popup.IsOpen;
    internal event Action? Closed;
    internal event Action<string, string>? Adopted;

    static DraftPreview() => WidthProperty.OverrideDefaultValue<DraftPreview>(256);

    internal DraftPreview()
    {
        TextBlock heading = Ui.Text("原文", "subtle");
        TextBlock hint = Ui.Text("仅替换草稿，不会发送", "subtle");
        heading.FontSize = hint.FontSize = 11;
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        ScrollViewer original = Ui.Scroll(_original);
        original.MaxHeight = 60;
        original.Margin = new Thickness(0, 4, 0, 8);
        ScrollViewer translated = Ui.Scroll(_result);
        translated.MaxHeight = 96;
        Grid mark = Ui.TranslationMark();
        mark.VerticalAlignment = VerticalAlignment.Top;
        mark.Margin = new Thickness(0, 1, 5, 0);
        Grid result = Ui.Row("Auto,*", mark, translated);
        result.Margin = new Thickness(0, 8, 0, 10);
        AutomationProperties.SetName(_result, "译文");
        _adopt = Ui.Button("采用译文", Adopt, "primary");
        _adopt.Padding = new Thickness(9, 0);
        _adopt.Height = 30;
        Button dismiss = Ui.Button("取消", Close);
        dismiss.Margin = new Thickness(0, 0, 4, 0);
        Content = Ui.Rows("Auto,Auto,Auto,Auto,Auto", Ui.Row("Auto,*", heading, hint), original, Ui.Rule(),
            result, Ui.Row("*,Auto,Auto", _credit, dismiss, _adopt));
        _popup = new Flyout { Content = this, Placement = PlacementMode.Top, VerticalOffset = -4 };
        _popup.Closed += (_, _) =>
        {
            Cancel();
            Closed?.Invoke();
        };
    }

    internal async Task ShowAsync(Control target, string draft, Func<string, CancellationToken, Task<string>> translate,
        bool google)
    {
        if (IsOpen || string.IsNullOrWhiteSpace(draft))
        {
            return;
        }

        using CancellationTokenSource request = _request = new CancellationTokenSource();
        _original.Text = draft;
        _result.Text = google ? "正在通过 Google 翻译…" : "正在翻译…";
        _adopt.IsEnabled = false;
        _credit.Show(false);
        _popup.ShowAt(target);
        Motion.FadeIn(this);
        try
        {
            string text = await translate(draft.Trim(), request.Token);
            if (_request == request)
            {
                _credit.Show(google);
                _result.Text = text.Trim().ReplaceLineEndings(" ");
                _adopt.IsEnabled = !string.IsNullOrWhiteSpace(_result.Text);
            }
        }
        catch (Exception error)
        {
            if (_request == request)
            {
                _result.Text = error is InvalidOperationException ? error.Message : "翻译失败，请检查翻译设置";
            }
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
            }
        }
    }

    internal void Close()
    {
        Cancel();
        _popup.Hide();
    }

    private void Cancel()
    {
        CancellationTokenSource? pending = _request;
        _request = null;
        pending?.Cancel();
    }

    private void Adopt()
    {
        if (IsOpen && _adopt.IsEnabled && _result.Text is { } translated && _original.Text is { } original)
        {
            Close();
            Adopted?.Invoke(original, translated);
        }
    }
}
