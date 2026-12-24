using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Gifts;

[ProtoContract]
internal sealed class GiftSender
{
    [ProtoMember(3)]
    public SenderMedal? Medal { get; set; }
}
