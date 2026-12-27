using System.Security.Cryptography;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Shell;

internal sealed class TranslationManager(ClientContext context, ChatPage chat, SpeechController speech) : IDisposable
{
    private readonly TranslationClients _clients = new();

    internal TranslationProfile Profile { get; private set; } = context.Store?.ReadTranslation() ?? new();

    internal CaptionTranslator Client(TranslationOptions options) => _clients.Get(options);

    internal static string Label(TranslationArea area) => area switch
    {
        TranslationArea.Captions => "主播字幕",
        TranslationArea.Incoming => "接收弹幕",
        TranslationArea.Draft => "待发弹幕",
        _ => throw new ArgumentOutOfRangeException(nameof(area))
    };

    internal void Apply(TranslationProfile? previous = null)
    {
        if (context.Demo)
        {
            return;
        }
        chat.ApplyTranslation(Profile);
        foreach (TranslationArea area in Enum.GetValues<TranslationArea>())
        {
            TranslationOptions options = Profile.For(area);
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
                    speech.ConfigureTranslation(translate, keepHistory: options.Mode != TranslationMode.Baidu);
                    break;
                case TranslationArea.Incoming:
                    chat.Feed.SetTranslation(translate, options.ShowOriginal);
                    break;
                case TranslationArea.Draft:
                    chat.Composer.SetTranslation(translate, options.Mode == TranslationMode.Google);
                    break;
            }
        }
    }

    internal async Task<bool> SaveAsync(Window owner, TranslationArea area, TranslationProfile next,
        Action<string> toast)
    {
        if (context.Store == null)
        {
            return false;
        }
        TranslationProfile previous = Profile;
        string[] affected = Enum.GetValues<TranslationArea>()
            .Where(other => other != area && !previous.SameService(next, other))
            .Select(Label).ToArray();
        if (affected.Length > 0 && !await Sheet.Ask(owner, "更新共用翻译服务",
            $"「{string.Join("、", affected)}」也使用此服务。保存会同步更新这些区域的服务设置。", "保存"))
        {
            return false;
        }
        if (!owner.IsVisible || previous != Profile)
        {
            return false;
        }
        try
        {
            context.Store.SaveTranslation(next);
            Profile = next;
            Apply(previous);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            toast("无法加密保存翻译设置，请检查用户目录权限");
            return false;
        }
    }

    public void Dispose() => _clients.Dispose();
}
