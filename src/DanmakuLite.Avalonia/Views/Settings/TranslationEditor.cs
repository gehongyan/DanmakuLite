using DanmakuLite.Desktop.Shell;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Views.Settings;

// 每次编辑独立。只保留新输入的密钥，已有凭据不写入文本框，切换服务时清空本次输入。
internal sealed class TranslationEditor
{
    private static readonly string[] Sources = ["自动检测", "中文", "粤语", "英语", "日语", "韩语"];
    private static readonly string[] Targets = ["简体中文", "繁体中文", "英语", "日语", "韩语", "粤语"];
    private readonly DesktopShell _shell;
    private readonly TranslationArea _area;
    private readonly TranslationProfile _profile;
    private readonly TranslationOptions _original;
    private readonly StackPanel _fields = Ui.Stack(0);
    private readonly StackPanel _options = Ui.Stack(4);
    private readonly SegmentPicker _source;
    private readonly SegmentPicker _target;
    private readonly CheckBox _keep;
    private readonly Button _clear;
    private readonly TextBlock _keyLabel = Ui.Text("");
    private readonly Grid _keyHeading;
    private bool _clearKey;
    private readonly TextBox _key = new() { PasswordChar = '●', MaxLength = 4096, IsUndoEnabled = false };
    private readonly TextBox _endpoint = new() { MaxLength = 2048 };
    private readonly TextBox _model = new() { MaxLength = 256, PlaceholderText = "输入模型名称" };
    private readonly TextBox _local = new() { MaxLength = 256, PlaceholderText = "输入本地模型名称" };
    private readonly TextBox _appId = new() { MaxLength = 64, PlaceholderText = "百度 App ID" };
    private readonly TextBox _trial = new() { MaxLength = 256, Text = "今天的天气真好。" };
    private readonly TextBlock _notice = Ui.Text("", "subtle", true);
    private readonly TextBlock _result = Ui.Text("", null, true);
    private readonly TranslationCredit _credit = new();
    private readonly Sheet _dialog;
    private readonly Button _test;
    private readonly ComboBox _models = new() { IsVisible = false, HorizontalAlignment = HorizontalAlignment.Stretch };
    private TranslationMode _mode;
    private TranslationProfile? _next;
    private CancellationTokenSource? _request;
    private bool _closed;

    internal TranslationEditor(DesktopShell shell, TranslationArea area)
    {
        _shell = shell;
        _area = area;
        _profile = shell.Translations.Profile;
        _original = _profile.For(area);
        _mode = _original.Mode;
        _model.Text = _original.Model;
        _local.Text = _original.OllamaModel;
        _endpoint.Text = _original.Endpoint;
        _appId.Text = _original.BaiduAppId;
        _source = Language(Sources, _original.Source);
        _target = Language(Targets, _original.Target);
        _keep = Fields.Toggle(area == TranslationArea.Captions ? "收起字幕列表时同时显示原文和译文" : "同时显示原文和译文",
            _original.ShowOriginal, _ => { });
        _keep.IsVisible = area != TranslationArea.Draft;
        _keep.Margin = new Thickness(2, 0, 0, 10);
        _clear = Ui.Button("清除密钥", () => ClearKey(!_clearKey), "link");
        _keyHeading = Ui.Row("*,Auto", _keyLabel, _clear);
        _models.SelectionChanged += (_, _) =>
        {
            if (_models.SelectedItem is string name)
            {
                (_mode == TranslationMode.Ollama ? _local : _model).Text = name;
            }
        };
        _endpoint.TextChanged += (_, _) => _models.IsVisible = false;
        _key.TextChanged += (_, _) => _models.IsVisible = false;
        _test = Ui.Button("测试翻译", TestOrCancel, "link");
        _test.Width = 96;
        _test.IsEnabled = !shell.Context.Demo;
        Ui.AttachMenu(_test, () => [Ui.Menu("自定义试译内容", () => _trial.IsVisible = !_trial.IsVisible)]);
        _result.MaxLines = 5;
        _trial.IsVisible = false;
        string title = TranslationManager.Label(area) + "翻译";
        TextBlock heading = Ui.Text(title);
        heading.FontSize = 17;
        heading.FontWeight = FontWeight.SemiBold;
        StackPanel header = Ui.Inline(8, Ui.Logo(24), heading);
        header.Margin = new Thickness(0, 0, 0, 8);
        SegmentPicker mode = new(Enum.GetValues<TranslationMode>().Select(Name).ToArray(), (int)_mode,
            index => Select((TranslationMode)index), 24, 12)
        { Margin = new Thickness(0, 5, 0, 10) };
        ToolTip.SetTip(mode[(int)TranslationMode.Google], "Google Cloud Translation Basic v2");
        ToolTip.SetTip(mode[(int)TranslationMode.Baidu], "百度通用翻译");
        _fields.Children.AddRange([header, Ui.Text(Purpose(), "subtle", true), mode, Ui.Text("原文语言"),
            _source, Ui.Text("翻译为"), _target, _keep, _options, _notice, _trial]);
        _dialog = new Sheet($"浮幕 · {title}", Ui.Stack(0, _fields, _result, _credit),
            shell.Context.Demo ? "完成" : "保存", _test)
        {
            Width = 470,
            MaxHeight = 730,
            CanResize = false,
            Validate = Validate
        };
        _dialog.Bind(Window.BackgroundProperty, _dialog.GetResourceObservable("Panel"));
        _dialog.Closed += (_, _) =>
        {
            _closed = true;
            _request?.Cancel();
            _key.Clear();
        };
        Select(_mode);
    }

    internal static string Name(TranslationMode mode) => mode switch
    {
        TranslationMode.Off => "关闭",
        TranslationMode.Ollama => "本机 Ollama",
        TranslationMode.OpenAi => "OpenAI 兼容",
        TranslationMode.Baidu => "百度翻译",
        TranslationMode.Google => "Google Cloud",
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    private SegmentPicker Language(string[] languages, string current) =>
        new(languages, Math.Max(Array.IndexOf(languages, current), 0), _ => UpdateLanguages())
        {
            Margin = new Thickness(0, 5, 0, 10)
        };

    private void UpdateLanguages()
    {
        _credit.Show(false);
        _result.Text = "";
        Mark(_source, Sources, Targets[_target.SelectedIndex]);
        Mark(_target, Targets, Sources[_source.SelectedIndex]);

        void Mark(SegmentPicker picker, string[] labels, string other)
        {
            picker.IsEnabled = _mode != TranslationMode.Off;
            for (int i = 0; i < labels.Length; i++)
            {
                picker[i].IsEnabled = labels[i] != other && !(_mode == TranslationMode.Google && labels[i] == "粤语");
            }
        }
    }

    private void TestOrCancel()
    {
        if (_request != null)
        {
            _request.Cancel();
        }
        else
        {
            _ = ExecuteAsync(Translate);
        }
    }

    private void ClearKey(bool clear)
    {
        _clearKey = clear;
        _clear.Content = clear ? "撤销清除" : "清除密钥";
        _key.IsEnabled = !_shell.Context.Demo && !clear;
        _key.Clear();
    }

    internal async Task<TranslationProfile?> EditAsync() =>
        await _dialog.ShowDialog<bool>(_shell.Window) ? _next : null;

    private void Select(TranslationMode mode)
    {
        _mode = mode;
        ClearKey(false);
        _models.ItemsSource = null;
        _models.IsVisible = false;
        _options.Children.Clear();
        _test.IsVisible = mode != TranslationMode.Off;
        _keep.IsEnabled = mode != TranslationMode.Off;
        _trial.IsVisible = false;
        UpdateLanguages();
        _notice.Text = _shell.Context.Demo ? "演示模式只预览选项，不发送请求或保存凭据。"
            : "所选服务会收到原文，可能产生费用。同一服务的凭据和接口配置在三个区域共用。";
        if (mode == TranslationMode.Off)
        {
            _notice.Text = "选择翻译服务后，可设置原文和目标语言。";
            return;
        }
        if (mode == TranslationMode.OpenAi)
        {
            _options.Children.AddRange([Ui.Text("API 地址"), _endpoint]);
        }
        if (mode == TranslationMode.Baidu)
        {
            _options.Children.AddRange([Ui.Text("百度通用翻译 App ID"), _appId]);
        }
        if (mode != TranslationMode.Ollama)
        {
            bool saved = !string.IsNullOrEmpty(_profile.KeyFor(mode));
            _key.PlaceholderText = saved ? "已保存，留空沿用原密钥" : "输入密钥";
            _clear.IsEnabled = !_shell.Context.Demo && saved;
            string label = mode switch
            {
                TranslationMode.Baidu => "百度翻译密钥",
                TranslationMode.Google => "Google Cloud API 密钥",
                _ => "API 密钥"
            };
            _keyLabel.Text = label;
            _options.Children.Add(_keyHeading);
            _options.Children.Add(_key);
            string hint = mode switch
            {
                TranslationMode.OpenAi => "请确认地址可信。加载模型列表时会使用当前密钥。",
                TranslationMode.Google => "Google Cloud Translation Basic v2 模式暂不支持指定粤语。",
                _ when _area == TranslationArea.Captions => "百度字幕仅当前句显示译文，回看只保留原文。",
                _ => ""
            };
            if (hint.Length > 0)
            {
                _options.Children.Add(Ui.Text(hint, "subtle", true));
            }
        }
        if (mode is TranslationMode.Ollama or TranslationMode.OpenAi)
        {
            Button refresh = Ui.Button("刷新列表", () => _ = ExecuteAsync(ListModels, true), "link");
            refresh.IsEnabled = !_shell.Context.Demo;
            _options.Children.Add(Fields.Line("翻译模型", refresh));
            _options.Children.Add(mode == TranslationMode.Ollama ? _local : _model);
            _options.Children.Add(_models);
            if (mode == TranslationMode.Ollama)
            {
                Button download = Ui.Button("下载模型", () => _ = DownloadAsync(), "link");
                download.IsEnabled = !_shell.Context.Demo;
                TextBlock model = Ui.Text($"默认模型 · {ChatTranslator.DefaultOllamaModel}");
                model.FontWeight = FontWeight.SemiBold;
                StackPanel info = Ui.Stack(2, model, Ui.Text("约 1.4 GB · 已有模型可直接使用", "subtle", true));
                _options.Children.Add(Ui.Card(Ui.Row("*,Auto", info, download)));
                _notice.Text = _shell.Context.Demo ? _notice.Text :
                    "请先启动本机 Ollama。选用云模型时，原文会发送到云端，可能产生费用。";
            }
        }
    }

    private string Purpose() => _area switch
    {
        TranslationArea.Incoming => "只翻译正在浏览的新文字弹幕。消息较多时会跳过部分翻译。",
        TranslationArea.Draft => "点击输入框旁的「文A」预览。采用译文只会替换草稿，仍需手动发送。",
        _ => "翻译主播语音转写结果。译文仅在你的字幕栏显示，不会发到直播间。"
    };

    private string? Read(bool modelsOnly, out TranslationOptions next, out string? replacement)
    {
        next = _original with
        {
            Mode = _mode,
            Source = Sources[_source.SelectedIndex],
            Target = Targets[_target.SelectedIndex],
            ShowOriginal = _keep.IsChecked == true
        };
        next = _mode switch
        {
            TranslationMode.OpenAi => next with { Endpoint = Trim(_endpoint), Model = Trim(_model) },
            TranslationMode.Ollama => next with { OllamaModel = Trim(_local) },
            TranslationMode.Baidu => next with { BaiduAppId = Trim(_appId) },
            _ => next
        };
        replacement = null;
        if (_mode is TranslationMode.OpenAi or TranslationMode.Google or TranslationMode.Baidu)
        {
            if (_clearKey)
            {
                replacement = "";
                if (_mode != TranslationMode.OpenAi)
                {
                    next = _original with { Mode = TranslationMode.Off };
                }
            }
            else if (_key.Text is { Length: > 0 })
            {
                replacement = Trim(_key);
                if (replacement.Length == 0)
                {
                    return "请检查密钥格式";
                }
            }
        }
        return TranslationValidation.CheckEdit(_profile, next, replacement, modelsOnly);

        static string Trim(TextBox input) => input.Text?.Trim() ?? "";
    }

    private string? Validate()
    {
        if (_request != null)
        {
            return "请先结束当前请求";
        }
        if (_shell.Context.Demo)
        {
            return null;
        }
        string? error = Read(false, out TranslationOptions next, out string? replacement);
        if (error != null)
        {
            return error;
        }
        try
        {
            _next = _profile.Change(_area, next, _mode == TranslationMode.OpenAi ? replacement : null,
                _mode == TranslationMode.Baidu ? replacement : null,
                _mode == TranslationMode.Google ? replacement : null);
            return null;
        }
        catch (Exception invalid) when (invalid is InvalidOperationException or UriFormatException)
        {
            return "请检查服务地址与密钥";
        }
    }

    private async Task ExecuteAsync(Func<TranslationOptions, string?, CancellationToken, Task> action,
        bool modelsOnly = false)
    {
        if (_closed || _shell.Context.Demo || _request != null)
        {
            return;
        }
        _credit.Show(false);
        string? error = Read(modelsOnly, out TranslationOptions next, out string? replacement);
        if (error != null || next.Mode == TranslationMode.Off)
        {
            _result.Text = error ?? "请先输入密钥";
            return;
        }

        using CancellationTokenSource request = _request =
            CancellationTokenSource.CreateLinkedTokenSource(_shell.Lifetime);
        _fields.IsEnabled = false;
        _test.Content = "取消请求";
        _dialog.CanAccept = false;
        _result.Text = "正在请求…";
        try
        {
            await action(next, replacement ?? _profile.KeyFor(next.Mode), request.Token);
        }
        catch (Exception failure)
        {
            _result.Text = request.IsCancellationRequested ? "请求已取消"
                : failure is InvalidOperationException ? failure.Message : "请求失败，请检查服务设置";
        }
        finally
        {
            _fields.IsEnabled = true;
            _test.Content = "测试翻译";
            _dialog.CanAccept = true;
            _request = null;
        }
    }

    private async Task ListModels(TranslationOptions options, string? key, CancellationToken token)
    {
        var names = await _shell.Translations.Client(options).ListModelsAsync(options, key, token);
        token.ThrowIfCancellationRequested();
        _models.ItemsSource = names;
        _models.IsVisible = names.Count > 0;
        _models.PlaceholderText = "请选择模型";
        _result.Text = names.Count == 0 ? "尚无可用模型" : $"已加载 {names.Count} 个模型";
    }

    private async Task Translate(TranslationOptions options, string? key, CancellationToken token)
    {
        _result.Text = await _shell.Translations.Client(options)
            .TranslateAsync(options, key, _trial.Text ?? "", token);
        _credit.Show(options.Mode == TranslationMode.Google);
    }

    private async Task DownloadAsync()
    {
        string title = $"使用本机 Ollama 下载 {ChatTranslator.DefaultOllamaModel}，需要网络和磁盘空间。";
        if (await Sheet.Ask(_dialog, "下载翻译模型", title, "下载") && _mode == TranslationMode.Ollama)
        {
            await ExecuteAsync(Download, true);
        }
    }

    private async Task Download(TranslationOptions options, string? key, CancellationToken token)
    {
        Progress<int> progress = new(value =>
        {
            if (_request != null && !token.IsCancellationRequested)
            {
                _result.Text = $"下载中  {value}%";
            }
        });
        await _shell.Translations.Client(options).PullAsync(progress, token);
        _local.Text = ChatTranslator.DefaultOllamaModel;
        _result.Text = "模型已下载";
    }
}
