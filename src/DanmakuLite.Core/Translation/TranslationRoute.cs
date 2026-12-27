namespace DanmakuLite.Translation;

internal sealed record TranslationRoute(TranslationMode Mode = TranslationMode.Off, string Source = "自动检测",
    string Target = "简体中文", bool ShowOriginal = false);
