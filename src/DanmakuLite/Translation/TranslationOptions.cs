namespace DanmakuLite.Translation;

internal sealed record TranslationOptions(TranslationMode Mode = TranslationMode.Off,
    string Source = "自动检测", string Target = "简体中文",
    string Endpoint = "https://api.openai.com/v1", string Model = "", string BaiduAppId = "",
    bool ShowOriginal = false, string OllamaModel = CaptionTranslator.DefaultOllamaModel);
