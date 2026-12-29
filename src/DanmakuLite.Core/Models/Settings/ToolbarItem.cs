using System.Text.Json.Serialization;

namespace DanmakuLite.Models.Settings;

internal sealed record ToolbarItem(ToolbarAction Action, ToolbarVisibility Visibility)
{
    private static readonly ToolbarAction[] DefaultOrder =
    [
        ToolbarAction.Pin, ToolbarAction.Mini, ToolbarAction.Captions, ToolbarAction.Composer,
        ToolbarAction.Pause, ToolbarAction.OnlyUnread, ToolbarAction.MarkCurrentRead, ToolbarAction.MarkRead,
        ToolbarAction.AddPanel, ToolbarAction.Presets, ToolbarAction.Settings, ToolbarAction.Hide, ToolbarAction.Exit
    ];

    [JsonIgnore]
    public string Label => Action switch
    {
        ToolbarAction.Pin => "窗口置顶",
        ToolbarAction.Mini => "迷你模式",
        ToolbarAction.Captions => "实时字幕",
        ToolbarAction.Composer => "发送框",
        ToolbarAction.Pause => "暂停滚动",
        ToolbarAction.OnlyUnread => "仅看未读",
        ToolbarAction.MarkCurrentRead => "当前已读",
        ToolbarAction.MarkRead => "全部已读",
        ToolbarAction.AddPanel => "添加标签或面板",
        ToolbarAction.Presets => "切换模式",
        ToolbarAction.Settings => "设置",
        ToolbarAction.Hide => "隐藏窗口",
        ToolbarAction.Exit => "退出浮幕",
        _ => throw new ArgumentOutOfRangeException(nameof(Action))
    };

    internal static string MarkReadLabel(int unread) =>
        unread > 0 ? $"全部已读 · {unread} 条未读" : "全部已读 · 所有分类和浮窗";

    internal static ToolbarItem[] Defaults(string source)
    {
        // 收纳的按钮也占据相同的排序位置，重新显示时不会跳到队尾。
        bool Visible(ToolbarAction action) => action is ToolbarAction.Pin or ToolbarAction.AddPanel
            or ToolbarAction.Settings or ToolbarAction.Hide
            || (source == DisplayPreset.Streamer
                ? action is ToolbarAction.Pause or ToolbarAction.OnlyUnread or ToolbarAction.MarkRead
                : action is ToolbarAction.Mini or ToolbarAction.Captions);
        return [.. DefaultOrder.Select(action =>
            new ToolbarItem(action, Visible(action) ? ToolbarVisibility.Visible : ToolbarVisibility.Overflow))];
    }
}
