namespace DanmakuLite.Models.Settings;

// 数值用于保存和读取设置。标题栏排列由 ToolbarItem 决定。
internal enum ToolbarAction
{
    Pin = 0,
    Mini = 1,
    Captions = 2,
    Composer = 3,
    Pause = 4,
    OnlyUnread = 5,
    MarkRead = 6,
    Presets = 7,
    Settings = 8,
    Hide = 9,
    AddPanel = 10,
    Exit = 11,
    MarkCurrentRead = 12
}
