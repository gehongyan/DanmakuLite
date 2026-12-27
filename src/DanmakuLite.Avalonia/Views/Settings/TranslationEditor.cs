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
    private readonly StackPanel _fields = Ui.Stack(8);
    private readonly StackPanel _options = Ui.Stack(8);
    private readonly ComboBox _source;
    private readonly ComboBox _target;
    private readonly CheckBox _keep;
    private readonly CheckBox _clear;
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
    private readonly Button _cancel;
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
        _keep = Fields.Toggle("同时显示原文", _original.ShowOriginal, _ => { });
        _clear = Fields.Toggle("清除密钥", false, enabled =>
        {
            _key.IsEnabled = !_shell.Context.Demo && !enabled;
            _key.Clear();
        });
        _models.SelectionChanged += (_, _) =>
        {
            if (_models.SelectedItem is string name)
            {
                (_mode == TranslationMode.Ollama ? _local : _model).Text = name;
            }
        };
        _endpoint.TextChanged += (_, _) => _models.IsVisible = false;
        _key.TextChanged += (_, _) => _models.IsVisible = false;
        _cancel = Ui.Button("取消请求", () => _request?.Cancel(), "link");
        _cancel.IsVisible = false;
        _result.MaxLines = 5;
        ComboBox mode = Fields.Choose(Enum.GetValues<TranslationMode>().Select(Name).ToArray(), (int)_mode,
            index => Select((TranslationMode)index));
        _fields.Children.Add(Fields.Line("翻译服务", mode));
        _fields.Children.Add(_options);
        _fields.Children.Add(_notice);
        string title = TranslationManager.Label(area) + "翻译";
        _dialog = new Sheet(title, Ui.Stack(8, _fields, _cancel, _result, _credit),
            shell.Context.Demo ? "完成" : "保存", 422, 678)
        { Validate = Validate };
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
        TranslationMode.Ollama => "本地 Ollama",
        TranslationMode.OpenAi => "OpenAI 兼容接口",
        TranslationMode.Baidu => "百度翻译",
        TranslationMode.Google => "Google Cloud",
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    private static ComboBox Language(string[] languages, string current) =>
        Fields.Choose(languages, Math.Max(Array.IndexOf(languages, current), 0), _ => { });

    internal async Task<TranslationProfile?> EditAsync() =>
        await _dialog.ShowDialog<bool>(_shell.Window) ? _next : null;

    private void Select(TranslationMode mode)
    {
        _mode = mode;
        _key.Clear();
        _clear.IsChecked = false;
        _models.ItemsSource = null;
        _models.IsVisible = false;
        _credit.Show(false);
        _result.Text = "";
        _options.Children.Clear();
        _notice.Text = _shell.Context.Demo ? "演示模式只预览选项，不发送请求或保存凭据。" : Purpose();
        if (mode == TranslationMode.Off)
        {
            return;
        }

        _options.Children.Add(Ui.Text("原文语言", "subtle"));
        _options.Children.Add(_source);
        _options.Children.Add(Ui.Text("目标语言", "subtle"));
        _options.Children.Add(_target);
        if (_area != TranslationArea.Draft)
        {
            _options.Children.Add(_keep);
        }
        if (mode == TranslationMode.OpenAi)
        {
            _options.Children.Add(Ui.Text("API 地址", "subtle"));
            _options.Children.Add(_endpoint);
        }
        if (mode == TranslationMode.Baidu)
        {
            _options.Children.Add(_appId);
        }
        if (mode != TranslationMode.Ollama)
        {
            _key.PlaceholderText = string.IsNullOrEmpty(_profile.KeyFor(mode)) ? "输入密钥" : "已保存，留空沿用原密钥";
            _key.IsEnabled = !_shell.Context.Demo;
            _options.Children.Add(_key);
            _clear.IsEnabled = !_shell.Context.Demo;
            _options.Children.Add(_clear);
        }
        if (mode is TranslationMode.Ollama or TranslationMode.OpenAi)
        {
            _options.Children.Add(mode == TranslationMode.Ollama ? _local : _model);
            _options.Children.Add(_models);
            if (!_shell.Context.Demo)
            {
                _options.Children.Add(Ui.Button("加载模型列表", () => _ = ExecuteAsync(ListModels, true), "link"));
                if (mode == TranslationMode.Ollama)
                {
                    string title = $"下载 {ChatTranslator.DefaultOllamaModel}";
                    _options.Children.Add(Ui.Button(title, () => _ = DownloadAsync(), "link"));
                }
            }
        }
        if (!_shell.Context.Demo)
        {
            _options.Children.Add(_trial);
            _options.Children.Add(Ui.Button("试译上面的文本", () => _ = ExecuteAsync(Translate), "link"));
        }
    }

    private string Purpose()
    {
        string note = _area switch
        {
            TranslationArea.Incoming => "只翻译正在浏览时收到的文字弹幕。",
            TranslationArea.Draft => "在发送区手动试译草稿，采用译文后仍需手动发送。",
            _ when _mode == TranslationMode.Baidu => "百度字幕仅当前句显示译文，回看只保留原文。",
            _ => "只翻译已识别的字幕，译文不会发送到直播间。"
        };
        return _mode switch
        {
            TranslationMode.Off => note,
            TranslationMode.Ollama => note + "使用本机 Ollama 服务。",
            _ => note + "所选服务会收到原文，可能产生费用。三个翻译区域共用同一服务的凭据。"
        };
    }

    private string? Read(bool modelsOnly, out TranslationOptions next, out string? replacement)
    {
        next = _original with
        {
            Mode = _mode,
            Source = (string?)_source.SelectedItem ?? "",
            Target = (string?)_target.SelectedItem ?? "",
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
            if (_clear.IsChecked == true)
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
        _cancel.IsVisible = true;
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
            _cancel.IsVisible = false;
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
