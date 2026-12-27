using System.Diagnostics.CodeAnalysis;

namespace DanmakuLite.Translation;

// 编辑、试译和发出请求复用相同的字段限制。错误消息不包含用户输入或服务返回的正文。
internal static class TranslationValidation
{
    internal static bool IsKey([NotNullWhen(true)] string? key) =>
        key is { Length: > 0 and <= 4096 } && key.All(c => c is >= '!' and <= '~');

    internal static bool IsBaiduAppId([NotNullWhen(true)] string? id) =>
        id is { Length: > 0 and <= 64 } && id.All(char.IsAsciiDigit);

    internal static bool IsModel([NotNullWhen(true)] string? model) =>
        model is { Length: > 0 and <= 256 } && !string.IsNullOrWhiteSpace(model) && !model.Any(char.IsControl);

    internal static bool HasLanguagePair(TranslationOptions options)
    {
        string? source = options.Source?.Trim();
        string? target = options.Target?.Trim();
        return source is { Length: > 0 and <= 32 } && !source.Any(char.IsControl)
            && target is { Length: > 0 and <= 32 } && !target.Any(char.IsControl)
            && target is not ("自动检测" or "自动")
            && !source.Equals(target, StringComparison.OrdinalIgnoreCase);
    }

    // null 表示沿用当前服务的密钥，空字符串表示用户明确清除密钥。
    internal static string? CheckEdit(
        TranslationProfile profile,
        TranslationOptions options,
        string? replacement,
        bool modelsOnly)
    {
        if (options.Mode == TranslationMode.Off)
        {
            return null;
        }

        if (!modelsOnly && !HasLanguagePair(options))
        {
            return "请选择不同的原文和目标语言。";
        }

        string? key = replacement ?? profile.KeyFor(options.Mode);
        if (!string.IsNullOrEmpty(key) && !IsKey(key))
        {
            return "请检查密钥格式。";
        }

        switch (options.Mode)
        {
            case TranslationMode.OpenAi:
                return CheckOpenAi(profile, options, replacement, modelsOnly);
            case TranslationMode.Ollama:
                return modelsOnly || IsModel(options.OllamaModel) ? null : "请填写有效的模型名称。";
            case TranslationMode.Baidu:
                if (!IsBaiduAppId(options.BaiduAppId))
                {
                    return "请填写有效的百度翻译 App ID，仅可输入数字。";
                }

                if (string.IsNullOrEmpty(key) || replacement == null && options.BaiduAppId != profile.BaiduAppId)
                {
                    return "请为当前 App ID 输入百度翻译密钥。";
                }

                return null;
            case TranslationMode.Google:
                if (options.Source == "粤语" || options.Target == "粤语")
                {
                    return "Google Cloud 暂不支持粤语，请调整语言。";
                }

                return string.IsNullOrEmpty(key) ? "请输入 Google Cloud API 密钥。" : null;
            default:
                return "请选择翻译服务。";
        }
    }

    private static string? CheckOpenAi(
        TranslationProfile profile,
        TranslationOptions options,
        string? replacement,
        bool modelsOnly)
    {
        try
        {
            _ = ChatTranslator.ChatEndpoint(options.Endpoint);
        }
        catch (InvalidOperationException error)
        {
            return error.Message;
        }
        catch (UriFormatException)
        {
            return "请填写有效的 API 地址，例如 https://api.openai.com/v1。";
        }

        if (replacement == null && !string.IsNullOrEmpty(profile.ApiKey) && options.Endpoint != profile.Endpoint)
        {
            return "地址已修改，请输入新密钥或点「清除密钥」。";
        }

        return modelsOnly || IsModel(options.Model) ? null : "请填写有效的模型名称。";
    }
}
