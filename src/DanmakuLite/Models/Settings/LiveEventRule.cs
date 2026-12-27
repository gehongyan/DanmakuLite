using DanmakuLite.Models.Layout;
namespace DanmakuLite.Models.Settings;

// 主播默认订阅所有可配置事件，观众默认静默。这里只记录因事件而异的两项默认值。
internal readonly record struct LiveEventRule(
    string Label,
    FeedGroup Feed,
    bool ViewerVisible,
    ReadMode StreamerReadMode);
