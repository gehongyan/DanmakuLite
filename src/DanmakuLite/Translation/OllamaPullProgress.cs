using System.IO;
using System.Text.Json;
using static DanmakuLite.Translation.TranslationJson;

namespace DanmakuLite.Translation;

// Ollama 逐层报告换行分隔的 JSON。限制单行长度，只有 success 才表示整个模型下载完成。
internal sealed class OllamaPullProgress(IProgress<int> progress)
{
    private const int MaxLineBytes = 16 * 1024;
    private int _percent;

    internal async Task ReadAsync(Stream input, CancellationToken ct)
    {
        byte[] buffer = new byte[MaxLineBytes];
        int used = 0;
        while (true)
        {
            if (used == buffer.Length)
            {
                throw InvalidReply();
            }

            int read = await input.ReadAsync(buffer.AsMemory(used), ct).ConfigureAwait(false);
            used += read;
            int offset = 0;
            while (offset < used)
            {
                int end = Array.IndexOf(buffer, (byte)'\n', offset, used - offset);
                if (end < 0 && read > 0)
                {
                    break;
                }

                if (end < 0)
                {
                    end = used;
                }

                ReadOnlyMemory<byte> line = buffer.AsMemory(offset, end - offset);
                offset = Math.Min(used, end + 1);
                if (line.IsEmpty || line.Length == 1 && line.Span[0] == '\r')
                {
                    continue;
                }

                if (ReportLine(line, ct))
                {
                    return;
                }
            }

            if (read == 0)
            {
                throw new InvalidOperationException("模型下载中断，请重新下载。");
            }

            buffer.AsSpan(offset, used - offset).CopyTo(buffer);
            used -= offset;
        }
    }

    private bool ReportLine(ReadOnlyMemory<byte> line, CancellationToken ct)
    {
        using JsonDocument json = Parse(line);
        JsonElement row = json.RootElement;
        if (Field(row, "error").ValueKind != JsonValueKind.Undefined)
        {
            throw new InvalidOperationException("Ollama 下载模型失败，请检查网络和磁盘空间。");
        }

        JsonElement status = Field(row, "status");
        if (status.ValueKind != JsonValueKind.String)
        {
            throw InvalidReply();
        }

        if (status.ValueEquals("success"))
        {
            ct.ThrowIfCancellationRequested();
            progress.Report(100);
            return true;
        }

        JsonElement total = Field(row, "total");
        JsonElement completed = Field(row, "completed");
        if (total.ValueKind != JsonValueKind.Number || !total.TryGetInt64(out long size) || size <= 0 ||
            completed.ValueKind != JsonValueKind.Number || !completed.TryGetInt64(out long bytes) ||
            bytes < 0 || bytes > size)
        {
            return false;
        }

        int next = Math.Min(99, (int)(100d * bytes / size));
        if (next > _percent)
        {
            _percent = next;
            progress.Report(next);
        }

        return false;
    }
}
