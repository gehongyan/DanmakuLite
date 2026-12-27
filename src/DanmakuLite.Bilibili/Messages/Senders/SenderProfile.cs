using DanmakuLite.Bilibili.Messages.Gifts;
using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Senders;

// SEND_GIFT_V2.sender_uinfo 和 INTERACT_WORD_V2.uinfo 共用相同的用户结构。
[ProtoContract]
internal sealed class SenderProfile
{
    [ProtoMember(1)] public long? UserId { get; set; }
    [ProtoMember(2)] public SenderBase? Base { get; set; }
    [ProtoMember(3)] public SenderMedal? Medal { get; set; }
    [ProtoMember(4)] public SenderWealth? Wealth { get; set; }
    [ProtoMember(9)] public byte[]? Anonymous { get; set; }

    internal bool BelongsTo(long senderId) => senderId > 0 && (UserId == null || UserId == senderId);
}
