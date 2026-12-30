using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Rooms;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class ChatComposer : UserControl
{
    private readonly ChatViewModel _model;
    private readonly RoomDrafts _drafts = new();
    private readonly EmojiPicker _picker;
    private readonly DraftTextBox _input = new() { Classes = { "bare", "draft" }, MaxLines = 1 };
    private readonly Button _emoji;
    private readonly Button _send;
    private readonly Button _translate;
    private readonly Button _login;
    private readonly Grid _controls;
    private readonly DraftCounter _counter;
    private readonly ComposerToolbar _toolbar;
    private readonly DraftPreview _preview = new();
    private readonly DispatcherTimer _success = new() { Interval = TimeSpan.FromMilliseconds(1100) };
    private Func<string, CancellationToken, Task<string>>? _translator;
    private TextPresenter? _presenter;
    private bool _google;
    private bool _mini;
    private bool _enterDown;

    internal event Action<LiveEmoticon?>? Send;
    internal event Action? Login;
    internal event Action? Expired;
    internal event Action? LimitRequested;
    internal TextBox Input => _input;

    static ChatComposer()
    {
        MarginProperty.OverrideDefaultValue<ChatComposer>(new Thickness(13, 8, 14, 12));
    }

    internal ChatComposer(ClientContext context, ChatViewModel model)
    {
        _model = model;
        _picker = new EmojiPicker(context);
        _picker.Selected += item => Send?.Invoke(item);
        _picker.Expired += () => Expired?.Invoke();
        _emoji = Ui.Icon("\uE899", "直播间表情 · 点击表情直接发送", Emoji);
        _emoji.Focusable = false;
        _translate = Ui.Button("", Translate, "link");
        _translate.Content = Ui.TranslationMark();
        _translate.Width = 26;
        _translate.Height = 30;
        _translate.Padding = default;
        _translate.Focusable = false;
        Ui.Hint(_translate, "将草稿提交给已选翻译服务，预览后可采用译文");
        _preview.Adopted += Adopt;
        _preview.Closed += Refresh;

        _send = Ui.Button("", SendDraft, "primary");
        _send.Width = 42;
        _send.Margin = new Thickness(8, 0, 0, 0);
        _send.Padding = default;
        _send.Focusable = false;
        _send.VerticalAlignment = VerticalAlignment.Center;
        Border field = new() { Classes = { "field" } };
        _counter = new DraftCounter(_input, field, _send);
        _toolbar = new ComposerToolbar(context, model, _counter, _picker.Close, Compose);
        field.Child = Ui.Row("Auto,*,Auto,Auto,Auto,Auto,Auto,Auto",
            _toolbar.Medal, _input, _counter.Label, _translate, _toolbar.Style, _emoji, _toolbar.Like, _toolbar.More);
        _controls = Ui.Row("*,Auto", field, _send);
        _controls.SizeChanged += (_, e) => _toolbar.Arrange(e.NewSize.Width);
        _login = Ui.Button("", () => Login?.Invoke(), "link");
        _login.Content = Ui.Inline(5, Ui.Glyph("\uED14", 14), Ui.Text("扫码登录后发弹幕"));
        _login.HorizontalAlignment = HorizontalAlignment.Left;
        _login.VerticalAlignment = VerticalAlignment.Center;
        _login.Height = 32;
        _login.Margin = new Thickness(3, 0, 0, 0);
        _login.Padding = new Thickness(4, 0);
        _login.FontSize = 12;
        Ui.Hint(_login, "使用哔哩哔哩客户端扫码登录");
        Content = new Panel { VerticalAlignment = VerticalAlignment.Center, Children = { _controls, _login } };

        AutomationProperties.SetName(_input, "弹幕内容");
        _input.PlaceholderText = model.Placeholder;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ChatViewModel.Placeholder))
            {
                _input.PlaceholderText = model.Placeholder;
            }
        };
        _input.TemplateApplied += (_, args) =>
            ObserveComposition(args.NameScope.Find<TextPresenter>("PART_TextPresenter"));
        _input.KeyDown += KeyPressed;
        _input.KeyUp += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                _enterDown = false;
            }
        };
        _input.GotFocus += (_, _) => RequestLimit();
        _input.LostFocus += (_, _) => _enterDown = false;
        _input.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                UpdateDraft();
            }
        };
        _success.Tick += (_, _) => ResetConfirmation();
        DetachedFromVisualTree += (_, _) => HideOverlays();
        SetLoggedIn(false);
    }

    private void ObserveComposition(TextPresenter? presenter)
    {
        if (_presenter != null)
        {
            _presenter.PropertyChanged -= PreeditChanged;
        }
        _presenter = presenter;
        if (_presenter != null)
        {
            _presenter.PropertyChanged += PreeditChanged;
        }
    }

    private void PreeditChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextPresenter.PreeditTextProperty && _presenter?.PreeditText is { Length: > 0 })
        {
            _drafts.DiscardPending();
        }
    }

    private void UpdateDraft()
    {
        _model.Draft = _input.Text ?? "";
        _drafts.DiscardPending();
        _preview.Close();
        bool starting = !_counter.HasText;
        _counter.UpdateText(_model.Draft);
        if (starting && _counter.HasText)
        {
            RequestLimit();
        }
        Refresh();
    }

    private void RequestLimit()
    {
        if (_input.IsVisible && _drafts.RoomId > 0)
        {
            LimitRequested?.Invoke();
        }
    }

    internal void SetLengthLimit(int? limit)
    {
        _counter.SetLimit(limit);
        Refresh();
    }

    internal void Configure(bool compact, bool mini)
    {
        if (mini || compact)
        {
            // 只有发送框避让左下角的手柄，顶部字幕仍铺满窗口。
            Margin = mini ? new Thickness(21, 8, 8, 8) : new Thickness(9, 4, 10, 8);
        }
        else
        {
            ClearValue(MarginProperty);
        }
        if (mini != _mini || !IsVisible)
        {
            HideOverlays();
        }
        _mini = mini;
        if (mini)
        {
            _emoji.Width = 26;
        }
        else
        {
            _emoji.ClearValue(WidthProperty);
        }
        Refresh();
    }

    internal void ApplyOptions(ComposerOptions options)
    {
        if (options == _toolbar.Options)
        {
            return;
        }
        HideOverlays();
        _toolbar.SetOptions(options);
        Refresh();
    }

    internal void BindSession(ComposerSession? session) => _toolbar.Bind(session);

    private void Emoji()
    {
        _toolbar.Close();
        _ = _picker.OpenAsync(_emoji);
    }

    internal void Attach(long room, long anchor)
    {
        HideOverlays();
        _counter.SetLimit(null);
        _picker.Reset(room);
        _model.Sending = false;
        _input.Text = _model.Draft = _drafts.Open(room, anchor, _model.Draft);
        _input.CaretIndex = _model.Draft.Length;
        Refresh();
    }

    internal void SetLoggedIn(bool connected)
    {
        _controls.IsEnabled = connected;
        _input.IsVisible = connected;
        _login.IsVisible = !connected;
        if (!connected)
        {
            _toolbar.Close();
            _input.ContextMenu?.Close();
            _counter.SetLimit(null);
            _picker.Reset(_drafts.RoomId);
            _preview.Close();
        }
        _counter.Render();
        Refresh();
    }

    internal void SetTranslation(Func<string, CancellationToken, Task<string>>? translator, bool google)
    {
        _preview.Close();
        _translator = translator;
        _google = google;
        Refresh();
    }

    internal void HideOverlays()
    {
        _toolbar.Close();
        _input.ContextMenu?.Close();
        _picker.Close();
        _preview.Close();
        ResetConfirmation();
    }

    internal void Compose()
    {
        if (_input.IsVisible && IsEffectivelyVisible)
        {
            _input.Focus();
        }
    }

    private void KeyPressed(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _preview.IsOpen)
        {
            _preview.Close();
            e.Handled = true;
        }
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        // 交给输入法完成候选词选择。发送后始终保留同一个编辑器和焦点。
        if (_presenter?.PreeditText is { Length: > 0 })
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
        if (!_model.Sending && _input.IsVisible && !_preview.IsOpen && !_counter.Exceeded)
        {
            _toolbar.Close();
            _picker.Close();
            if (_counter.HasText)
            {
                Send?.Invoke(null);
            }
            Compose();
        }
    }

    internal void BeginSend(bool emoticon)
    {
        _model.Sending = true;
        ResetConfirmation();
        _preview.Close();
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
        _counter.ShowConfirmation(true);
        _success.Stop();
        _success.Start();
    }

    private void ResetConfirmation()
    {
        _success.Stop();
        _counter.ShowConfirmation(false);
    }

    private void Refresh()
    {
        bool ready = _input.IsVisible && !_model.Sending && !_preview.IsOpen;
        _send.IsEnabled = ready && !_counter.Exceeded;
        bool translate = _toolbar.Options.Translation && _translator != null;
        _emoji.IsEnabled = ready && _toolbar.Options.Emoji;
        _emoji.IsVisible = _toolbar.Options.Emoji && (!_mini || _input.IsVisible);
        _translate.IsVisible = _input.IsVisible && translate;
        _toolbar.SetState(_input.IsVisible, ready, translate);
        _translate.IsEnabled = ready && translate && _counter.HasText;
    }

    private void Translate()
    {
        if (_translator != null && _translate.IsEnabled)
        {
            _toolbar.Close();
            _picker.Close();
            _ = _preview.ShowAsync(_controls, _model.Draft, _translator, _google);
            Refresh();
        }
    }

    private void Adopt(string original, string translated)
    {
        if (_input.IsVisible && !_model.Sending && _input.Text == original)
        {
            _input.Text = translated;
            _input.CaretIndex = translated.Length;
            Compose();
        }
    }
}
