using System.Globalization;
using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal static class DanmakuOptionsReader
{
    internal static DanmakuStyle? ReadStyle(JsonElement danmu, long roomId)
    {
        if (Number(danmu, "room_id") is > 0 and var target && roomId != target)
        {
            return null;
        }

        long? position = Number(danmu, "mode");
        int? color = ReadColor(danmu);
        if (position == null && color == null)
        {
            return null;
        }

        int mode = position is 4 or 5 ? (int)position : 1;
        return new DanmakuStyle(color ?? 0xffffff, mode);
    }

    internal static DanmakuOptions Read(JsonElement data)
    {
        List<DanmakuOption> colors = [];
        List<DanmakuOption> modes = [];
        if (Field(data, "group") is { ValueKind: JsonValueKind.Array } groups)
        {
            foreach (JsonElement group in groups.EnumerateArray())
            {
                if (Field(group, "color") is not { ValueKind: JsonValueKind.Array } options)
                {
                    continue;
                }

                string label = Text(group, "name").Trim() switch
                {
                    "普" => "普通",
                    "航" => "航海",
                    "活" => "活动",
                    var value => value
                };
                foreach (JsonElement option in options.EnumerateArray())
                {
                    if (ReadColor(option) is { } color)
                    {
                        string name = Text(option, "name").Trim();
                        colors.Add(new DanmakuOption(color, name.Length == 0 ? $"#{color:X6}" : name,
                            Enabled(option), label));
                    }
                }
            }
        }

        if (Field(data, "mode") is { ValueKind: JsonValueKind.Array } positions)
        {
            foreach (JsonElement item in positions.EnumerateArray())
            {
                if (Number(item, "mode") is (1 or 4 or 5) and var id)
                {
                    string name = id switch { 5 => "顶部", 4 => "底部", _ => "滚动" };
                    modes.Add(new DanmakuOption((int)id, name, Enabled(item)));
                }
            }
        }

        if (colors.Count == 0 && modes.Count == 0)
        {
            throw BilibiliException.InvalidResponse();
        }

        return new DanmakuOptions(colors, modes.OrderByDescending(mode => mode.Value == 1)
            .ThenByDescending(mode => mode.Value).ToArray());
    }

    private static bool Enabled(JsonElement option) => Number(option, "status") == 1
        || Field(option, "status").ValueKind == JsonValueKind.True;

    private static int? ReadColor(JsonElement item)
    {
        if (Number(item, "color") is >= 0 and <= 0xffffff and var color)
        {
            return (int)color;
        }

        string hex = Text(item, "color_hex");
        if (hex.Length == 0)
        {
            string value = Text(item, "color");
            hex = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : "";
        }

        return hex.Length is > 0 and <= 6 && int.TryParse(hex, NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out int parsed) ? parsed : null;
    }
}
