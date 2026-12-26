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
    private int _packetsRemaining;
    private int _bytesRemaining;

    internal bool Joined { get; private set; }
    internal bool StreamEnded { get; private set; }
    internal IReadOnlyList<LiveMessage> Messages => _messages;

    internal static byte[] Join(DanmakuConnection connection)
    {
        using var body = new MemoryStream();
        using (var writer = new Utf8JsonWriter(body))
        {
            writer.WriteStartObject();
            writer.WriteNumber("uid", connection.UserId);
            writer.WriteNumber("roomid", connection.RoomId);
            writer.WriteNumber("protover", 3);
            writer.WriteString("platform", "web");
            writer.WriteNumber("type", 2);
            writer.WriteString("key", connection.Token);
            if (!string.IsNullOrEmpty(connection.Buvid)) writer.WriteString("buvid", connection.Buvid);
            writer.WriteEndObject();
        }
        return Packet(7, body.GetBuffer().AsSpan(0, (int)body.Length));
    }

    internal static byte[] Heartbeat() => Packet(2, []);

    internal static byte[] Packet(int operation, ReadOnlySpan<byte> body, ushort version = 1)
    {
        var bytes = new byte[HeaderSize + body.Length];
        BinaryPrimitives.WriteInt32BigEndian(bytes, bytes.Length);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), HeaderSize);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), version);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), operation);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(12), 1);
        body.CopyTo(bytes.AsSpan(HeaderSize));
        return bytes;
    }

    // Only a heartbeat reply resets the watchdog after joining. Ordinary chat cannot mask a dead connection.
    internal bool Read(ReadOnlyMemory<byte> frame, DateTimeOffset now)
    {
        if (frame.IsEmpty || frame.Length > MaxFrameSize) throw new InvalidDataException("弹幕数据帧长度异常。");
        _messages.Clear();
        _packetsRemaining = MaxPackets;
        _bytesRemaining = MaxExpandedSize;
        return ReadPackets(frame, now, compressed: false);
    }

    private bool ReadPackets(ReadOnlyMemory<byte> input, DateTimeOffset now, bool compressed)
    {
        var heartbeat = false;
        while (!input.IsEmpty)
        {
            if (--_packetsRemaining < 0 || input.Length < HeaderSize)
                throw new InvalidDataException("弹幕数据包异常。");
            var span = input.Span;
            var size = BinaryPrimitives.ReadInt32BigEndian(span);
            var header = BinaryPrimitives.ReadUInt16BigEndian(span[4..]);
            var version = BinaryPrimitives.ReadUInt16BigEndian(span[6..]);
            var operation = BinaryPrimitives.ReadInt32BigEndian(span[8..]);
            if (header < HeaderSize || size < header || size > input.Length)
                throw new InvalidDataException("弹幕数据包长度异常。");

            var payload = input[header..size];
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
                    if (compressed) throw new InvalidDataException("弹幕数据包出现嵌套压缩。");
                    heartbeat |= ReadPackets(Inflate(payload, version), now, compressed: true);
                    break;
                case 5 when Joined && version is 0 or 1:
                    try
                    {
                        using var json = JsonDocument.Parse(payload);
                        var command = LiveMessageReader.Read(json.RootElement, now, Add);
                        if (command is "PREPARING" or "CUT_OFF") StreamEnded = true;
                    }
                    catch (Exception error) when (error is JsonException or InvalidOperationException)
                    {
                        // Malformed JSON or invalid UTF-16 in one command cannot invalidate the next packet.
                    }
                    break;
            }
        }
        return heartbeat;
    }

    private void Add(LiveMessage message)
    {
        if (_messages.Count >= MaxPackets) throw new InvalidDataException("单帧弹幕数量过多。");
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
                using var reply = JsonDocument.Parse(payload);
                if (reply.RootElement.ValueKind != JsonValueKind.Object ||
                    !reply.RootElement.TryGetProperty("code", out var field) ||
                    field.ValueKind != JsonValueKind.Number || !field.TryGetInt32(out code))
                    throw new InvalidDataException("无法识别直播间连接响应。");
            }
            catch (JsonException)
            {
                throw new InvalidDataException("无法识别直播间连接响应。");
            }
        }
        if (code != 0) throw new UnauthorizedAccessException("直播间拒绝了本次连接。");
    }

    private ReadOnlyMemory<byte> Inflate(ReadOnlyMemory<byte> payload, ushort version)
    {
        using var source = MemoryMarshal.TryGetArray(payload, out var bytes) && bytes.Array is { } array
            ? new MemoryStream(array, bytes.Offset, bytes.Count, writable: false)
            : new MemoryStream(payload.ToArray());
        using Stream decoder = version == 3
            ? new BrotliStream(source, CompressionMode.Decompress)
            : new ZLibStream(source, CompressionMode.Decompress);
        using var result = new MemoryStream();
        Span<byte> buffer = stackalloc byte[8192];
        int count;
        while ((count = decoder.Read(buffer)) > 0)
        {
            // Share the expansion budget across all envelopes in this WebSocket message.
            if (count > _bytesRemaining) throw new InvalidDataException("解压后的弹幕数据过大。");
            _bytesRemaining -= count;
            result.Write(buffer[..count]);
        }
        return result.GetBuffer().AsMemory(0, (int)result.Length);
    }
}
