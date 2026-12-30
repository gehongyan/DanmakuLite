using System.Windows.Controls.Primitives;
using System.Windows.Data;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Rooms;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Views.Messages;

internal partial class ChatComposer
{
    private readonly RoomDrafts _drafts = new();
    private readonly DraftCounter _counter;
    private readonly ComposerToolbar _toolbar;
    private ChatViewModel Model => (ChatViewModel)DataContext;
    private bool _loggedIn;
    private bool _inputOnly;
    private Func<string, CancellationToken, Task<string>>? _translateDraft;
    private CancellationTokenSource? _draftRequest;
    private bool _draftUsesGoogle;

    internal event Action<LiveEmoticon?>? SendRequested;
    internal event Action? LimitRequested;
    internal event Action? LoginRequested;
    internal DraftEditMenu EditMenu { get; }
    internal bool CanCompose => _loggedIn && !Input.IsKeyboardFocused;

    public ChatComposer()
    {
        InitializeComponent();
        EditMenu = new DraftEditMenu(Input);
        Input.ContextMenu = EditMenu;
        _counter = new DraftCounter(this);
        _toolbar = new ComposerToolbar(this, _counter);
        Unloaded += (_, _) => _toolbar.Close();
        DataContextChanged += BindDraft;
        EmojiPopup.CustomPopupPlacementCallback = PlacePicker;
        EmojiPanel.Selected += SelectEmoticon;
        // 输入法开始组词时，TextChanged 可能还没触发。此后不能用上条发送失败的草稿覆盖输入。
        TextCompositionManager.AddPreviewTextInputStartHandler(Input, (_, _) => _drafts.DiscardPending());
        Input.GotKeyboardFocus += (_, _) => RequestLimit();
        Input.TextChanged += (_, _) =>
        {
            _drafts.DiscardPending();
            CloseDraftPreview();
            bool starting = !_counter.HasText;
            _counter.UpdateText(Input.Text);
            if (starting && _counter.HasText)
            {
                RequestLimit();
            }
            UpdateComposerActions();
        };
    }

    private CustomPopupPlacement[] PlacePicker(Size panel, Size button, Point offset)
    {
        // WPF 的自定义弹窗回调使用屏幕像素，间隙随按钮所在屏幕缩放。
        double gap = 4 * VisualTreeHelper.GetDpi(EmojiButton).DpiScaleY;
        double x = button.Width - panel.Width;
        return
        [
            new(new Point(x, -panel.Height - gap), PopupPrimaryAxis.Horizontal),
            new(new Point(x, button.Height + gap), PopupPrimaryAxis.Horizontal)
        ];
    }

    internal void ApplyOptions(ComposerOptions options)
    {
        if (options == _toolbar.Options)
        {
            return;
        }
        ClosePicker();
        _toolbar.SetOptions(options);
        UpdateComposerActions();
    }

    internal void BindSession(ComposerSession? session) => _toolbar.Bind(session);

    private void EditorSizeChanged(object sender, SizeChangedEventArgs e) => _toolbar.Arrange(e.NewSize.Width);

    private void RequestLimit()
    {
        if (_loggedIn && _drafts.RoomId > 0)
        {
            LimitRequested?.Invoke();
        }
    }

    internal void SetLengthLimit(int? limit)
    {
        _counter.SetLimit(limit);
        UpdateComposerActions();
    }

    private void BindDraft(object sender, DependencyPropertyChangedEventArgs e)
    {
        // 嵌套控件的隐式绑定可能延迟到下一轮布局。切换房间和主题前，草稿必须已经同步。
        if (e.NewValue is not ChatViewModel model)
        {
            BindingOperations.ClearBinding(Input, TextBox.TextProperty);
            return;
        }

        Input.SetBinding(TextBox.TextProperty, new Binding(nameof(ChatViewModel.Draft))
        {
            Source = model,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
    }

    internal void Attach(long room, long anchorId)
    {
        ClosePicker();
        EmojiPanel.ForgetSelection();
        _counter.SetLimit(null);
        Model.Draft = _drafts.Open(room, anchorId, Model.Draft);
        Model.Sending = false;
        ShowSendConfirmation(false);
        UpdateComposerActions();
    }

    internal void SetInputOnly(bool inputOnly)
    {
        if (_inputOnly != inputOnly)
        {
            _inputOnly = inputOnly;
            ClosePicker();
            if (inputOnly)
            {
                EmojiButton.Width = 26;
            }
            else
            {
                EmojiButton.ClearValue(WidthProperty);
            }
            UpdateComposerActions();
        }
    }

    internal void SetLoggedIn(bool loggedIn)
    {
        if (!loggedIn)
        {
            ClosePicker();
            EmojiPanel.ForgetSelection();
        }

        _loggedIn = loggedIn;
        Editor.IsEnabled = loggedIn;
        TextEntry.Visibility = loggedIn ? Visibility.Visible : Visibility.Collapsed;
        LoginPrompt.Visibility = loggedIn ? Visibility.Collapsed : Visibility.Visible;
        if (!loggedIn)
        {
            _counter.SetLimit(null);
        }
        _counter.Render();
        UpdateComposerActions();
    }

    internal void ShowSendConfirmation(bool show)
    {
        SendIcon.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        SentIcon.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    internal void BeginSend(bool emoticon)
    {
        Model.Sending = true;
        ShowSendConfirmation(false);
        CloseDraftPreview();
        if (!emoticon)
        {
            string draft = Model.Draft;
            Model.Draft = "";
            // 先清空编辑器，再记录待发送的内容。清空本身也会触发 TextChanged。
            _drafts.BeginSend(draft);
        }
        UpdateComposerActions();
    }

    internal void EndSend(bool success)
    {
        if (_drafts.EndSend(success) is { } draft)
        {
            Model.Draft = draft;
            Input.CaretIndex = draft.Length;
        }
        Model.Sending = false;
        UpdateComposerActions();
    }

    internal void ConfigureDraftTranslation(Func<string, CancellationToken, Task<string>>? translate, bool google)
    {
        CloseDraftPreview();
        _translateDraft = translate;
        _draftUsesGoogle = google;
        UpdateComposerActions();
    }

    private void UpdateComposerActions()
    {
        bool canAct = _loggedIn && !Model.Sending && DraftPreview.Visibility != Visibility.Visible;
        bool translate = _toolbar.Options.Translation && _translateDraft != null;
        EmojiButton.IsEnabled = canAct && _toolbar.Options.Emoji;
        EmojiButton.Visibility = _toolbar.Options.Emoji && (!_inputOnly || _loggedIn)
            ? Visibility.Visible : Visibility.Collapsed;
        Send.IsEnabled = canAct && !_counter.Exceeded;
        TranslateDraft.Visibility = _loggedIn && translate ? Visibility.Visible : Visibility.Collapsed;
        _toolbar.SetState(_loggedIn, canAct, translate);
        TranslateDraft.IsEnabled = canAct && translate && !string.IsNullOrWhiteSpace(Input.Text);
    }

    private async void TranslateDraftClick(object sender, RoutedEventArgs e) => await PreviewDraftAsync();

    internal async Task PreviewDraftAsync()
    {
        if (!TranslateDraft.IsEnabled || _drafts.RoomId == 0 || _translateDraft is not { } translate)
        {
            return;
        }

        ClosePicker();
        using CancellationTokenSource request = _draftRequest = new CancellationTokenSource();
        DraftOriginal.Text = Input.Text;
        DraftResult.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        DraftResult.Text = "正在翻译…";
        DraftPreview.Visibility = Visibility.Visible;
        DraftPopup.IsOpen = IsVisible;
        OriginalScroll.ScrollToHome();
        TranslationScroll.ScrollToHome();
        UpdateComposerActions();
        try
        {
            string translated = await translate(DraftOriginal.Text.Trim(), request.Token);
            // 网络请求即使在取消后才返回，也不得覆盖新的草稿或预览。
            if (_draftRequest != request)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(translated))
            {
                throw new InvalidOperationException("未返回译文，请重试。");
            }

            DraftResult.Text = translated.Trim().ReplaceLineEndings(" ");
            DraftResult.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            DraftGoogleBadge.Visibility = _draftUsesGoogle ? Visibility.Visible : Visibility.Collapsed;
            AdoptTranslation.IsEnabled = true;
        }
        catch (Exception error)
        {
            if (_draftRequest != request)
            {
                return;
            }

            DraftResult.SetResourceReference(TextBlock.ForegroundProperty, "Gold");
            DraftResult.Text = error is InvalidOperationException ? error.Message : "翻译失败，请检查翻译设置或稍后重试。";
        }
        finally
        {
            if (_draftRequest == request)
            {
                _draftRequest = null;
            }
        }
    }

    private void AdoptTranslationClick(object sender, RoutedEventArgs e)
    {
        if (!AdoptTranslation.IsEnabled || !_loggedIn || Model.Sending || Input.Text != DraftOriginal.Text)
        {
            return;
        }

        string translated = DraftResult.Text;
        CloseDraftPreview();
        Model.Draft = translated;
        if (IsVisible)
        {
            Input.Focus();
        }

        Input.CaretIndex = translated.Length;
    }

    private void CancelTranslationClick(object sender, RoutedEventArgs e)
    {
        CloseDraftPreview();
        if (_loggedIn && IsVisible)
        {
            Input.Focus();
        }
    }

    private void DraftPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        CancelTranslationClick(sender, e);
    }

    private void DraftPopupClosed(object? sender, EventArgs e)
    {
        if (!DraftPopup.IsOpen)
        {
            CloseDraftPreview();
        }
    }

    private void CloseDraftPreview()
    {
        if (DraftPreview.Visibility != Visibility.Visible)
        {
            return;
        }

        CancellationTokenSource? pending = _draftRequest;
        _draftRequest = null;
        DraftPreview.Visibility = Visibility.Collapsed;
        DraftPopup.IsOpen = false;
        AdoptTranslation.IsEnabled = false;
        DraftGoogleBadge.Visibility = Visibility.Collapsed;
        DraftOriginal.Text = DraftResult.Text = "";
        UpdateComposerActions();
        pending?.Cancel();
    }

    internal void Compose()
    {
        if (!_loggedIn || Input.IsKeyboardFocused)
        {
            return;
        }

        Input.Focus();
        Input.CaretIndex = Model.Draft.Length;
    }

    internal bool CloseComposer()
    {
        if (!EditMenu.IsOpen && !ToolsPopup.IsOpen && EmojiPanel.Visibility != Visibility.Visible
            && DraftPreview.Visibility != Visibility.Visible)
        {
            return false;
        }

        ClosePicker();
        return true;
    }

    internal void ClosePicker()
    {
        EditMenu.IsOpen = false;
        _toolbar.Close();
        CloseDraftPreview();
        if (EmojiPanel.Visibility != Visibility.Visible)
        {
            return;
        }

        EmojiPanel.Visibility = Visibility.Collapsed;
        EmojiPopup.IsOpen = false;
        EmojiPanel.Reset();
    }

    private void SelectEmoticon(LiveEmoticon item)
    {
        if (EmojiPanel.Visibility != Visibility.Visible || !_loggedIn || Model.Sending)
        {
            return;
        }

        ClosePicker();
        SendRequested?.Invoke(item);
    }

    private void PickerClosed(object? sender, EventArgs e)
    {
        if (EmojiPanel.Visibility == Visibility.Visible && !EmojiPopup.IsOpen)
        {
            ClosePicker();
        }
    }

    private void PickerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        ClosePicker();
        Compose();
    }

    private void InputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        if (!e.IsRepeat)
        {
            SendClick(sender, e);
        }
    }

    private void SendClick(object sender, RoutedEventArgs e)
    {
        if (DraftPreview.Visibility == Visibility.Visible)
        {
            return;
        }

        ClosePicker();
        if (!Model.Sending && _loggedIn && !_counter.Exceeded)
        {
            SendRequested?.Invoke(null);
        }
    }

    private void LoginClick(object sender, RoutedEventArgs e)
    {
        if (!_loggedIn && !Model.Sending)
        {
            LoginRequested?.Invoke();
        }
    }

    private async void EmojiClick(object sender, RoutedEventArgs e)
    {
        if (!_loggedIn
            || Model.Sending
            || _drafts.RoomId == 0
            || DraftPreview.Visibility == Visibility.Visible)
        {
            return;
        }

        if (EmojiPanel.Visibility == Visibility.Visible)
        {
            ClosePicker();
            return;
        }
        _toolbar.Close();
        EmojiPanel.Visibility = Visibility.Visible;
        EmojiPopup.IsOpen = IsVisible;
        await EmojiPanel.LoadAsync(_drafts.RoomId);
    }
}
