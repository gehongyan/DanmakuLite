namespace DanmakuLite.Models.Layout;

[Flags]
internal enum FeedGroup
{
    None = 0,
    Chat = 1,
    Gift = 2,
    SuperChat = 4,
    Guard = 8,
    Entrance = 16,
    Interaction = 32,
    Activity = 64,
    Room = 128,
    All = Chat | Gift | SuperChat | Guard | Entrance | Interaction | Activity | Room,
    Captions = 256,
    Rank = 512,
    GuardMembers = 1 << 30,
    Tools = Captions | Rank | GuardMembers,
    Custom = 0x3ffffc00,
    Messages = All | Custom
}
