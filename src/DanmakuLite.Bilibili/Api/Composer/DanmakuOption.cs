namespace DanmakuLite.Bilibili.Api;

/// <summary>当前房间返回的一项弹幕颜色或位置权益。</summary>
/// <param name="Value">RGB 颜色或位置编号。</param>
/// <param name="Name">选项名称。</param>
/// <param name="Enabled">账号当前是否可用。</param>
/// <param name="Group">平台指定的颜色分组。</param>
public sealed record DanmakuOption(int Value, string Name, bool Enabled, string Group = "");
