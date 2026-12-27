using System.IO;
using System.Security.Cryptography;
using DanmakuLite.Services.Captions;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Translation;
using DanmakuLite.Views;

namespace DanmakuLite.Shell;

// 三个翻译区域共用服务配置。先确认受影响的区域并加密落盘，再切换正在使用的翻译器。
internal sealed class TranslationCoordinator : IDisposable
{
    private readonly MainWindow _window;
    private readonly LocalStore _store;
    private readonly SpeechController _speech;
    private readonly TranslationClients _clients = new();

    internal TranslationProfile Profile { get; private set; }
    internal event Action? Changed;

    internal TranslationCoordinator(MainWindow window, LocalStore store, SpeechController speech)
    {
        _window = window;
        _store = store;
        _speech = speech;
        Profile = store.ReadTranslation();
        window.Settings.TranslationRequested += OpenTranslation;
    }

    private void OpenTranslation(TranslationArea area)
    {
        TranslationWindow dialog = new(Profile, area, _clients.Get) { Owner = _window };
        if (dialog.ShowDialog() != true || _window.ClosingDown)
        {
            return;
        }

        try
        {
            TranslationProfile previous = Profile;
            TranslationProfile next = previous.Change(
                area,
                dialog.Result,
                dialog.NewApiKey,
                dialog.NewBaiduSecret,
                dialog.NewGoogleKey);
            string[] affected = Enum.GetValues<TranslationArea>().Where(other =>
                area != other && !previous.SameService(next, other))
                .Select(other => other switch
                {
                    TranslationArea.Captions => "主播字幕",
                    TranslationArea.Draft => "待发弹幕",
                    _ => "接收弹幕"
                }).ToArray();
            if (affected.Length != 0 && MessageBox.Show(_window,
                $"「{string.Join("、", affected)}」也在使用此服务。保存会同步修改这些区域的服务设置，清除必需的密钥会关闭相应翻译。\n\n确认保存？",
                "更新共用翻译服务", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
                != MessageBoxResult.OK)
            {
                return;
            }

            if (_window.ClosingDown)
            {
                return;
            }

            _store.SaveTranslation(next);
            Profile = next;
            Configure(previous);
        }
        catch (InvalidOperationException error)
        {
            _window.Toast(error.Message);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            _window.Toast("无法加密保存翻译设置，请检查用户目录权限");
        }
    }

    internal void Configure(TranslationProfile? previous = null)
    {
        foreach (TranslationArea area in Enum.GetValues<TranslationArea>())
        {
            TranslationOptions options = Profile.For(area);
            _window.Settings.ShowTranslation(area, options);
            if (previous != null && previous.SameService(Profile, area)
                && (area != TranslationArea.Incoming || previous.Incoming.ShowOriginal == options.ShowOriginal))
            {
                continue;
            }

            Func<string, CancellationToken, Task<string>>? translate =
                _clients.Bind(options, Profile.KeyFor(options.Mode));
            switch (area)
            {
                case TranslationArea.Captions:
                    _speech.ConfigureTranslation(translate, keepHistory: options.Mode != TranslationMode.Baidu);
                    break;
                case TranslationArea.Incoming:
                    _window.Chat.ConfigureIncomingTranslation(translate, options.ShowOriginal);
                    break;
                case TranslationArea.Draft:
                    _window.Chat.Composer.ConfigureDraftTranslation(translate, options.Mode == TranslationMode.Google);
                    break;
            }
        }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _window.Settings.TranslationRequested -= OpenTranslation;
        _clients.Dispose();
    }
}
