namespace DanmakuLite.Translation;

internal sealed class TranslationProfile
{
    public TranslationRoute Captions { get; init; } = new();
    public TranslationRoute Incoming { get; init; } = new();
    public TranslationRoute Draft { get; init; } = new(Source: "中文", Target: "日语");
    public string Endpoint { get; init; } = "https://api.openai.com/v1";
    public string Model { get; init; } = "";
    public string OllamaModel { get; init; } = ChatTranslator.DefaultOllamaModel;
    public string BaiduAppId { get; init; } = "";
    public string? ApiKey { get; init; }
    public string? BaiduSecret { get; init; }
    public string? GoogleKey { get; init; }

    public TranslationOptions For(TranslationArea area)
    {
        TranslationRoute route = area switch
        {
            TranslationArea.Captions => Captions,
            TranslationArea.Incoming => Incoming,
            TranslationArea.Draft => Draft,
            _ => throw new ArgumentOutOfRangeException(nameof(area))
        };
        return new TranslationOptions(route.Mode, route.Source, route.Target, Endpoint, Model, BaiduAppId,
            route.ShowOriginal, OllamaModel);
    }

    public string? KeyFor(TranslationMode mode) => mode switch
    {
        TranslationMode.OpenAi => ApiKey,
        TranslationMode.Baidu => BaiduSecret,
        TranslationMode.Google => GoogleKey,
        _ => null
    };

    public bool SameService(TranslationProfile other, TranslationArea area)
    {
        TranslationOptions current = For(area);
        TranslationOptions next = other.For(area);
        return current.Mode == next.Mode && current.Source == next.Source && current.Target == next.Target &&
            KeyFor(current.Mode) == other.KeyFor(current.Mode) &&
            (current.Mode != TranslationMode.Ollama || OllamaModel == other.OllamaModel) &&
            (current.Mode != TranslationMode.OpenAi || Endpoint == other.Endpoint && Model == other.Model) &&
            (current.Mode != TranslationMode.Baidu || BaiduAppId == other.BaiduAppId);
    }

    public TranslationProfile Change(TranslationArea area, TranslationOptions next, string? newKey,
        string? newBaiduSecret = null, string? newGoogleKey = null)
    {
        // 旧密钥与服务地址一起保存。切换服务时绝不把旧密钥转发到新地址。
        if (newKey == null && next.Endpoint != Endpoint && !string.IsNullOrEmpty(ApiKey))
        {
            throw new InvalidOperationException("服务地址已变更，请重新输入或清除密钥。");
        }

        if (next.Mode == TranslationMode.OpenAi)
        {
            ChatTranslator.ChatEndpoint(next.Endpoint);
        }

        if (newBaiduSecret == null && next.BaiduAppId != BaiduAppId && !string.IsNullOrEmpty(BaiduSecret))
        {
            throw new InvalidOperationException("百度 App ID 已变更，请重新输入或清除密钥。");
        }

        TranslationRoute ChangeRoute(TranslationArea target, TranslationRoute old)
        {
            if (area == target)
            {
                return new TranslationRoute(next.Mode, next.Source, next.Target, next.ShowOriginal);
            }

            if (old.Mode == TranslationMode.Google && newGoogleKey == "" ||
                old.Mode == TranslationMode.Baidu && newBaiduSecret == "")
            {
                return old with { Mode = TranslationMode.Off };
            }

            return old;
        }
        return new TranslationProfile
        {
            Captions = ChangeRoute(TranslationArea.Captions, Captions),
            Incoming = ChangeRoute(TranslationArea.Incoming, Incoming),
            Draft = ChangeRoute(TranslationArea.Draft, Draft),
            Endpoint = next.Endpoint,
            Model = next.Model,
            OllamaModel = next.OllamaModel,
            BaiduAppId = next.BaiduAppId,
            ApiKey = newKey?.Trim() ?? ApiKey,
            BaiduSecret = newBaiduSecret?.Trim() ?? BaiduSecret,
            GoogleKey = newGoogleKey?.Trim() ?? GoogleKey
        };
    }
}
