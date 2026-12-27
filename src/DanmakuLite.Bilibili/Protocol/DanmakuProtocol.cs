using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Protocol;

internal sealed class DanmakuProtocol
{
    private const int HeaderSize = 16;
    internal const int MaxFrameSize = 1024 * 1024;
    internal const int MaxExpandedSize = 4 * 1024 * 1024;
    private const int MaxPackets = 4096;

    private readonly List<LiveMessage> _messages = [];
    private readonly Action<LiveMessage> _publish;
    private int _packetsRemaining;
    private int _bytesRemaining;

    internal bool Joined { get; private set; }
    internal bool StreamEnded { get; private set; }
    internal IReadOnlyList<LiveMessage> Messages => _messages;

    internal DanmakuProtocol() => _publish = Add;

    internal static byte[] Join(DanmakuConnection connection)
    {
        using MemoryStream body = new();
        using (Utf8JsonWriter writer = new(body))
        {
            writer.WriteStartObject();
            writer.WriteNumber("uid", connection.UserId);
            writer.WriteNumber("roomid", connection.RoomId);
            writer.WriteNumber("protover", 3);
            writer.WriteString("platform", "web");
            writer.WriteNumber("type", 2);
            writer.WriteString("key", connection.Token);
            if (!string.IsNullOrEmpty(connection.Buvid))
            {
                writer.WriteString("buvid", connection.Buvid);
            }

            writer.WriteEndObject();
        }
        return Packet(7, body.GetBuffer().AsSpan(0, (int)body.Length));
    }

    internal static byte[] Heartbeat() => Packet(2, []);

    internal static byte[] Packet(int operation, ReadOnlySpan<byte> body, ushort version = 1)
    {
        byte[] bytes = new byte[HeaderSize + body.Length];
        BinaryPrimitives.WriteInt32BigEndian(bytes, bytes.Length);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), HeaderSize);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), version);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), operation);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(12), 1);
        body.CopyTo(bytes.AsSpan(HeaderSize));
        return bytes;
    }

    // 认证完成后，只有心跳回复能重置超时。普通弹幕不能掩盖心跳中断。
    internal bool Read(ReadOnlyMemory<byte> frame, DateTimeOffset now)
    {
        if (frame.IsEmpty || frame.Length > MaxFrameSize)
        {
            throw new InvalidDataException("弹幕数据帧长度异常。");
        }

        _messages.Clear();
        _packetsRemaining = MaxPackets;
        _bytesRemaining = MaxExpandedSize;
        return ReadPackets(frame, now, compressed: false);
    }

    private bool ReadPackets(ReadOnlyMemory<byte> input, DateTimeOffset now, bool compressed)
    {
        bool heartbeat = false;
        while (!input.IsEmpty)
        {
            if (--_packetsRemaining < 0 || input.Length < HeaderSize)
            {
                throw new InvalidDataException("弹幕数据包异常。");
            }

            ReadOnlySpan<byte> span = input.Span;
            int size = BinaryPrimitives.ReadInt32BigEndian(span);
            ushort header = BinaryPrimitives.ReadUInt16BigEndian(span[4..]);
            ushort version = BinaryPrimitives.ReadUInt16BigEndian(span[6..]);
            int operation = BinaryPrimitives.ReadInt32BigEndian(span[8..]);
            if (header < HeaderSize || size < header || size > input.Length)
            {
                throw new InvalidDataException("弹幕数据包长度异常。");
            }

            ReadOnlyMemory<byte> payload = input[header..size];
            input = input[size..];
            switch (operation)
            {
                case 8:
                    CheckWelcome(payload);
                    Joined = true;
                    break;
                case 3 when Joined:
                    heartbeat = true;
                    break;
                case 5 when Joined && version is 2 or 3:
                    if (compressed)
                    {
                        throw new InvalidDataException("弹幕数据包出现嵌套压缩。");
                    }

                    heartbeat |= ReadCompressed(payload, version, now);
                    break;
                case 5 when Joined && version is 0 or 1:
                    ReadEvent(payload, now);
                    break;
            }
        }
        return heartbeat;
    }

    private void ReadEvent(ReadOnlyMemory<byte> payload, DateTimeOffset now)
    {
        try
        {
            using JsonDocument json = JsonDocument.Parse(payload);
            string? command = LiveMessageReader.Read(json.RootElement, now, _publish);
            if (command is "PREPARING" or "CUT_OFF")
            {
                StreamEnded = true;
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // 仅跳过当前事件的无效 JSON 或字符编码，后续数据包仍可解析。
        }
    }

    private void Add(LiveMessage message)
    {
        if (_messages.Count >= MaxPackets)
        {
            throw new InvalidDataException("单帧弹幕数量过多。");
        }

        _messages.Add(message);
    }

    private static void CheckWelcome(ReadOnlyMemory<byte> payload)
    {
        int code;
        if (payload.Length == sizeof(int) && payload.Span[0] is 0 or 0xff)
        {
            code = BinaryPrimitives.ReadInt32BigEndian(payload.Span);
        }
        else
        {
            try
            {
                using JsonDocument reply = JsonDocument.Parse(payload);
                if (reply.RootElement.ValueKind != JsonValueKind.Object ||
                    !reply.RootElement.TryGetProperty("code", out JsonElement field) ||
                    field.ValueKind != JsonValueKind.Number || !field.TryGetInt32(out code))
                {
                    throw new InvalidDataException("无法识别直播间连接响应。");
                }
            }
            catch (JsonException)
            {
                throw new InvalidDataException("无法识别直播间连接响应。");
            }
        }
        if (code != 0)
        {
            throw new UnauthorizedAccessException("直播间拒绝了本次连接。");
        }
    }

    private bool ReadCompressed(ReadOnlyMemory<byte> payload, ushort version, DateTimeOffset now)
    {
        using MemoryStream source = MemoryMarshal.TryGetArray(payload, out ArraySegment<byte> bytes)
            && bytes.Array is { } array
            ? new MemoryStream(array, bytes.Offset, bytes.Count, writable: false)
            : new MemoryStream(payload.ToArray());
        using Stream decoder = version == 3
            ? new BrotliStream(source, CompressionMode.Decompress)
            : new ZLibStream(source, CompressionMode.Decompress);
        using PacketBuffer decoded = new();
        int written = 0;
        while (written < _bytesRemaining)
        {
            int count = decoder.Read(decoded.Writable(written, _bytesRemaining).Span);
            if (count == 0)
            {
                break;
            }

            written += count;
        }

        // 同帧的所有压缩包共用上限。正好写满时需再读一字节才能区分完整帧和超限帧。
        if (written == _bytesRemaining && decoder.ReadByte() != -1)
        {
            throw new InvalidDataException("解压后的弹幕数据过大。");
        }

        _bytesRemaining -= written;
        return ReadPackets(decoded.Written(written), now, compressed: true);
    }
}
