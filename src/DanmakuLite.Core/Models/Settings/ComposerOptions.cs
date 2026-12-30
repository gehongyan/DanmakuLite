namespace DanmakuLite.Models.Settings;

// 只控制发送框的显示，账号佩戴状态、弹幕样式和翻译服务仍由各自的配置管理。
internal sealed record ComposerOptions
{
    public bool Medal { get; init; } = true;
    public bool Counter { get; init; } = true;
    public bool Translation { get; init; } = true;
    public bool Style { get; init; } = true;
    public bool Emoji { get; init; } = true;
    public bool Like { get; init; } = true;
}
