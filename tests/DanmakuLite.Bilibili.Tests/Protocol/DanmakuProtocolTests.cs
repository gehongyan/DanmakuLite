using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Bilibili.Protocol;

namespace DanmakuLite.Bilibili.Tests.Protocol;

public sealed class DanmakuProtocolTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    private static readonly byte[] Welcome = DanmakuProtocol.Packet(8, """{"code":0}"""u8);
    private static readonly byte[] Chat = DanmakuProtocol.Packet(5,
        """{"cmd":"DANMU_MSG:4:0","info":[[0,0,0,0,1799999999000],"晚安",[100,"听众"]]}"""u8, 0);

    [Theory]
    [InlineData("SEND_GIFT_V2")]
    [InlineData("INTERACT_WORD_V2")]
    [InlineData("ONLINE_RANK_V3")]
    public void InvalidProtobufDoesNotDiscardNeighbouringPackets(string command)
    {
        DanmakuProtocol protocol = new();
        byte[] Invalid(string value) => DanmakuProtocol.Packet(
            5, JsonSerializer.SerializeToUtf8Bytes(new { cmd = command, data = new { pb = value } }), 0);

        byte[] frame =
        [
            .. Welcome,
            .. Chat,
            .. Invalid("not base64"),
            .. Invalid("gA=="),
            .. Invalid(new string('A', 128 * 1024 + 4)),
            .. Chat
        ];

        protocol.Read(frame, Now);

        Assert.Equal(2, protocol.Messages.Count);
        Assert.All(protocol.Messages, message => Assert.Equal("晚安", message.Text));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void JoinContainsOnlyRoomAndAuthenticationFields(bool signedIn)
    {
        DanmakuConnection connection = new(1234, signedIn ? 5600 : 0, signedIn
            ? "sample-device"
            : null, "sample-ticket", []);
        Assert.Equal("直播间 1234", connection.ToString());
        byte[] join = DanmakuProtocol.Join(connection);
        Assert.Equal(join.Length, BinaryPrimitives.ReadInt32BigEndian(join));
        Assert.Equal("001000010000000700000001", Convert.ToHexString(join.AsSpan(4, 12)));
        using JsonDocument json = JsonDocument.Parse(join.AsMemory(16));
        JsonElement body = json.RootElement;
        Assert.Equal(signedIn ? 7 : 6, body.EnumerateObject().Count());
        Assert.Equal(connection.RoomId, body.GetProperty("roomid").GetInt64());
        Assert.Equal(connection.UserId, body.GetProperty("uid").GetInt64());
        Assert.Equal("sample-ticket", body.GetProperty("key").GetString());
        Assert.Equal("web", body.GetProperty("platform").GetString());
        Assert.Equal(2, body.GetProperty("type").GetInt32());
        Assert.Equal(3, body.GetProperty("protover").GetInt32());
        Assert.Equal(signedIn, body.TryGetProperty("buvid", out JsonElement buvid));
        if (signedIn)
        {
            Assert.Equal("sample-device", buvid.GetString());
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void ConsecutivePacketsHonorJoinAndDecodeCompressedBatches(ushort version)
    {
        DanmakuProtocol protocol = new();
        byte[] bad = DanmakuProtocol.Packet(5, "{"u8, 0);
        byte[] invalidUnicode = DanmakuProtocol.Packet(5, """{"cmd":"DANMU_MSG","info":[[],"\uD800"]}"""u8, 0);
        byte[] gift = DanmakuProtocol.Packet(5,
            """{"cmd":"SEND_GIFT","data":{"giftName":"花","num":2,"uname":"甲"}}"""u8, 0);
        byte[] frame = [.. Chat, .. Welcome, .. Compress([.. bad, .. invalidUnicode, .. Chat, .. gift], version)];
        Assert.False(protocol.Read(frame, Now));
        Assert.True(protocol.Joined);
        Assert.Collection(protocol.Messages,
            row => Assert.Equal(new LiveMessage(MessageKind.Chat, "听众", "晚安", Now.AddSeconds(-1), UserId: 100), row),
            row => Assert.Equal(new LiveMessage(MessageKind.Gift, "甲", "花", Now, Count: 2), row));
        Assert.True(protocol.Read(DanmakuProtocol.Packet(3, [0, 0, 0, 1]), Now));
        Assert.Empty(protocol.Messages);
        Assert.False(protocol.Read(Chat, Now));
        Assert.Single(protocol.Messages);
    }

    [Fact]
    public void RejectedTicketIsDistinctFromMalformedResponse()
    {
        DanmakuProtocol protocol = new();
        byte[] refusal = DanmakuProtocol.Packet(8, """{"code":-101,"message":"ignored"}"""u8);
        Assert.Throws<UnauthorizedAccessException>(() => protocol.Read(refusal, Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(DanmakuProtocol.Packet(8, "{}"u8), Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(DanmakuProtocol.Packet(8, "bad"u8), Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(DanmakuProtocol.Packet(8, "null"u8), Now));
        Assert.False(protocol.Joined);
        protocol.Read(DanmakuProtocol.Packet(8, new byte[4]), Now);
        Assert.True(protocol.Joined);
    }

    [Theory]
    [InlineData(0, 16)]
    [InlineData(16, 15)]
    [InlineData(16, 17)]
    [InlineData(17, 16)]
    [InlineData(-1, 16)]
    public void InvalidPacketLengthsAreRejected(int size, ushort header)
    {
        byte[] bytes = new byte[16];
        BinaryPrimitives.WriteInt32BigEndian(bytes, size);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), header);
        Assert.Throws<InvalidDataException>(() => new DanmakuProtocol().Read(bytes, Now));
    }

    [Fact]
    public void WireLimitIsInclusiveAndTrailingFragmentsFail()
    {
        DanmakuProtocol protocol = new();
        byte[] full = DanmakuProtocol.Packet(20, new byte[DanmakuProtocol.MaxFrameSize - 16]);
        Assert.False(protocol.Read(full, Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(new byte[full.Length + 1], Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(Array.Empty<byte>(), Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(new byte[15], Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(Welcome.Concat(new byte[1]).ToArray(), Now));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void SingleCompressedEnvelopeHonorsTheExactExpandedLimit(ushort version)
    {
        DanmakuProtocol protocol = new();
        protocol.Read(Welcome, Now);
        byte[] full = DanmakuProtocol.Packet(20, new byte[DanmakuProtocol.MaxExpandedSize - 16]);
        Assert.False(protocol.Read(Compress(full, version), Now));
        byte[] oversized = Compress([.. full, 1], version);
        InvalidDataException error = Assert.Throws<InvalidDataException>(() => protocol.Read(oversized, Now));
        Assert.Contains("解压后的弹幕数据过大", error.Message);
        Assert.False(protocol.Read(Compress(Chat, version), Now));
        Assert.Single(protocol.Messages);
    }

    [Fact]
    public void ExpansionBudgetIsSharedByAllEnvelopesAndCannotBeNested()
    {
        DanmakuProtocol protocol = new();
        protocol.Read(Welcome, Now);
        byte[] half = Compress(DanmakuProtocol.Packet(20, new byte[DanmakuProtocol.MaxExpandedSize / 2 - 16]), 2);
        byte[] tiny = Compress(Chat, 3);
        byte[] exact = [.. half, .. half];
        Assert.False(protocol.Read(exact, Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(exact.Concat(tiny).ToArray(), Now));
        Assert.Throws<InvalidDataException>(() => protocol.Read(Compress(tiny, 2), Now));
    }

    private static byte[] Compress(byte[] data, ushort version)
    {
        using MemoryStream result = new();
        using (Stream compressor = version == 3
                   ? new BrotliStream(result, CompressionLevel.Fastest, leaveOpen: true)
                   : new ZLibStream(result, CompressionLevel.Fastest, leaveOpen: true))
        {
            compressor.Write(data);
        }

        return DanmakuProtocol.Packet(5, result.ToArray(), version);
    }
}
