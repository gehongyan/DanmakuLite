namespace DanmakuLite.Speech;

/// <summary>本地转写使用的模型和语言。除轻量中文外，其余模式共用多语种模型。</summary>
public enum SpeechLanguage
{
    /// <summary>使用 Zipformer 进行中文流式转写。</summary>
    LightweightChinese,
    /// <summary>使用 SenseVoice 自动检测语种。</summary>
    Auto,
    /// <summary>普通话。</summary>
    Mandarin,
    /// <summary>粤语。</summary>
    Cantonese,
    /// <summary>英语。</summary>
    English,
    /// <summary>日语。</summary>
    Japanese,
    /// <summary>韩语。</summary>
    Korean
}
