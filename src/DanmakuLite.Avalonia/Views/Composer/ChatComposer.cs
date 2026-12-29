using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class ChatComposer : UserControl
{
    private readonly ChatViewModel _model;
    private readonly RoomDrafts _drafts = new();
    private readonly EmojiPicker _picker;
    private readonly TextBox _input = new() { PlaceholderText = "发条弹幕…", MaxLines = 1 };
    private readonly Button _emoji;
    private readonly Button _send;
    private readonly Button _translate;
    private readonly Button _login;
    private readonly Grid _controls;
    private readonly TextBlock _result = Ui.Text("", null, true);
    private readonly Button _adopt;
    private readonly Border _preview;
    private readonly DispatcherTimer _success = new() { Interval = TimeSpan.FromMilliseconds(1100) };
    private Func<string, CancellationToken, Task<string>>? _translator;
    private CancellationTokenSource? _request;
    private bool _google;
    private readonly TranslationCredit _attribution = new();
    private bool _enterDown;

    internal event Action<LiveEmoticon?>? Send;
    internal event Action? Login;
    internal event Action? Expired;
    internal TextBox Input => _input;

    static ChatComposer()
    {
        MarginProperty.OverrideDefaultValue<ChatComposer>(new Thickness(9, 5, 8, 8));
    }

    internal ChatComposer(ClientContext context, ChatViewModel model)
    {
        _model = model;
        _picker = new EmojiPicker(context);
        _picker.Selected += item => Send?.Invoke(item);
        _picker.Expired += () => Expired?.Invoke();
        _emoji = Ui.Icon("\uE76E", "发送直播表情", Emoji);
        _emoji.Focusable = false;
        _translate = Ui.Icon("\uE8C1", "翻译草稿", () => _ = TranslateAsync());
        _translate.IsVisible = false;
        _send = Ui.Icon("\uE724", "发送弹幕", SendDraft);
        _send.Classes.Add("link");
        _send.Focusable = false;
        _login = Ui.Button("扫码登录后发送弹幕", () => Login?.Invoke(), "link");
        _login.HorizontalAlignment = HorizontalAlignment.Stretch;
        _adopt = Ui.Button("采用译文", Adopt, "link");
        _result.MaxLines = 4;
        _attribution.HorizontalAlignment = HorizontalAlignment.Left;
        Button dismiss = Ui.Icon("\uE711", "取消", CancelTranslation);
        _preview = Ui.Card(Ui.Stack(3, _result, Ui.Row("*,Auto,Auto", _attribution, _adopt, dismiss)));
        _preview.IsVisible = false;
        _preview.Padding = new Thickness(9, 4);
        _preview.Margin = new Thickness(0, 0, 0, 5);
        _controls = Ui.Row("*,Auto,Auto,Auto", _input, _translate, _emoji, _send);
        _controls.ColumnSpacing = 2;
        Content = Ui.Stack(0, _preview, new Panel { Children = { _controls, _login } });
        _input.KeyDown += KeyPressed;
        _input.KeyUp += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                _enterDown = false;
            }
        };
        _input.LostFocus += (_, _) => _enterDown = false;
        _input.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                _model.Draft = _input.Text ?? "";
                _drafts.DiscardPending();
                CancelTranslation();
                Refresh();
            }
        };
        _success.Tick += (_, _) => ResetConfirmation();
        DetachedFromVisualTree += (_, _) => HideOverlays();
        SetLoggedIn(false);
    }

    private void Emoji() => _ = _picker.OpenAsync(_emoji);

    internal void Attach(long room, long anchor)
    {
        _picker.Reset(room);
        _model.Sending = false;
        _input.Text = _model.Draft = _drafts.Open(room, anchor, _model.Draft);
        _input.CaretIndex = _model.Draft.Length;
        ResetConfirmation();
        Refresh();
    }

    internal void SetLoggedIn(bool connected)
    {
        _controls.IsVisible = connected;
        _login.IsVisible = !connected;
        if (!connected)
        {
            _picker.Reset(_drafts.RoomId);
            CancelTranslation();
        }
    }

    internal void SetTranslation(Func<string, CancellationToken, Task<string>>? translator, bool google)
    {
        CancelTranslation();
        _translator = translator;
        _google = google;
        _translate.IsVisible = translator != null;
        Refresh();
    }

    internal void HideOverlays()
    {
        _picker.Close();
        CancelTranslation();
        ResetConfirmation();
    }

    internal void Compose()
    {
        if (_controls.IsVisible && IsEffectivelyVisible)
        {
            _input.Focus();
        }
    }

    private void KeyPressed(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _preview.IsVisible)
        {
            CancelTranslation();
            e.Handled = true;
        }
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        // 交给输入法完成候选词选择。发送后始终保留同一个编辑器和焦点。
        if (_input.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault()?.PreeditText is { Length: > 0 })
        {
            return;
        }
        e.Handled = true;
        if (!_enterDown)
        {
            _enterDown = true;
            SendDraft();
        }
    }

    private void SendDraft()
    {
        if (!_model.Sending && _controls.IsVisible)
        {
            Send?.Invoke(null);
            Compose();
        }
    }

    internal void BeginSend(bool emoticon)
    {
        _model.Sending = true;
        ResetConfirmation();
        CancelTranslation();
        if (!emoticon)
        {
            string draft = _model.Draft;
            _input.Clear();
            _drafts.BeginSend(draft);
        }
        Refresh();
    }

    internal void EndSend(bool success)
    {
        if (_drafts.EndSend(success) is { } draft)
        {
            _input.Text = draft;
            _input.CaretIndex = draft.Length;
        }
        _model.Sending = false;
        Refresh();
    }

    internal void Confirm()
    {
        _send.Content = Ui.Glyph("\uE73E");
        _success.Stop();
        _success.Start();
    }

    private void ResetConfirmation()
    {
        if (_success.IsEnabled)
        {
            _success.Stop();
            _send.Content = Ui.Glyph("\uE724");
        }
    }

    private void Refresh()
    {
        _send.IsEnabled = !_model.Sending && !string.IsNullOrWhiteSpace(_model.Draft);
        _emoji.IsEnabled = !_model.Sending;
        _translate.IsEnabled = _send.IsEnabled && _request == null;
    }

    private async Task TranslateAsync()
    {
        if (_translator == null || _request != null || string.IsNullOrWhiteSpace(_model.Draft))
        {
            return;
        }

        using CancellationTokenSource request = _request = new CancellationTokenSource();
        _preview.IsVisible = true;
        _attribution.Show(false);
        _result.Text = _google ? "正在通过 Google 翻译…" : "正在翻译…";
        _adopt.IsEnabled = false;
        Refresh();
        try
        {
            string text = await _translator(_model.Draft.Trim(), request.Token);
            if (_request == request)
            {
                _attribution.Show(_google);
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
                Refresh();
            }
        }
    }

    private void Adopt()
    {
        if (_adopt.IsEnabled && _preview.IsVisible && !_model.Sending)
        {
            string? translated = _result.Text;
            CancelTranslation();
            _input.Text = translated;
            _input.CaretIndex = translated?.Length ?? 0;
            Compose();
        }
    }

    private void CancelTranslation()
    {
        CancellationTokenSource? pending = _request;
        _request = null;
        pending?.Cancel();
        _preview.IsVisible = false;
        _result.Text = "";
        Refresh();
    }
}
