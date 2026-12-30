using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Speech;
using DanmakuLite.Updates;

namespace DanmakuLite.Services.Persistence;

internal static class SettingsReader
{
    internal static AppSettings Read(ReadOnlySpan<byte> bytes, double maxWidth, double maxHeight)
    {
        JsonObject json = ParseObject(bytes);
        bool streamer = json[nameof(AppSettings.CurrentPreset)].Text() == DisplayPreset.Streamer;
        string mode = streamer ? DisplayPreset.Streamer : DisplayPreset.Viewer;
        json[nameof(AppSettings.CurrentPreset)] = mode;
        if (json[nameof(AppSettings.UpdateSource)] is not JsonValue source
            || !source.TryGetValue(out int value) || !Enum.IsDefined((UpdateSource)value))
        {
            json.Remove(nameof(AppSettings.UpdateSource));
        }

        SanitizeAccount(json);
        SanitizeColors(json, nameof(AppSettings.DarkColors));
        SanitizeColors(json, nameof(AppSettings.LightColors));
        PresetReader.Sanitize(json, mode, includesShared: true);

        if (json[nameof(AppSettings.AlternateLayout)] is JsonObject alternate)
        {
            PresetReader.Sanitize(alternate, streamer ? DisplayPreset.Viewer : DisplayPreset.Streamer);
        }
        else
        {
            json.Remove(nameof(AppSettings.AlternateLayout));
        }

        AppSettings settings = json.Deserialize<AppSettings>() ?? throw new JsonException("无法读取设置。");
        Normalize(settings, maxWidth, maxHeight);
        return settings;
    }

    private static JsonObject ParseObject(ReadOnlySpan<byte> bytes)
    {
        try
        {
            JsonDocumentOptions options = new() { AllowDuplicateProperties = false };
            return JsonNode.Parse(bytes, documentOptions: options) as JsonObject
                ?? throw new JsonException("设置文件必须包含一个对象。");
        }
        catch (InvalidOperationException error)
        {
            // 键名本身无法解码时，不能可靠判定账号归属和在线选项。
            throw new JsonException("设置字段名包含无效字符。", error);
        }
    }

    private static void Normalize(AppSettings settings, double maxWidth, double maxHeight)
    {
        settings.Width = Math.Clamp(settings.Width, 240, Math.Max(240, maxWidth));
        settings.Height = Math.Clamp(settings.Height, 160, Math.Max(160, maxHeight));
        settings.CaptionHistoryHeight = Math.Clamp(settings.CaptionHistoryHeight, 0, Math.Max(160, maxHeight));
        settings.MiniCaptionHistoryHeight = Math.Clamp(settings.MiniCaptionHistoryHeight, 0, Math.Max(160, maxHeight));
        settings.Opacity = Math.Clamp(settings.Opacity, 0, 100);
        settings.ForegroundOpacity = Math.Clamp(settings.ForegroundOpacity, 5, 100);
        settings.FontSize = Math.Clamp(settings.FontSize, 12, 19);
        if (!Enum.IsDefined(settings.Theme))
        {
            settings.Theme = WindowTheme.Dark;
        }

        if (!Enum.IsDefined(settings.AnimationMode))
        {
            settings.AnimationMode = AnimationMode.Automatic;
        }

        if (!Enum.IsDefined(settings.SpeechLanguage))
        {
            settings.SpeechLanguage = SpeechLanguage.LightweightChinese;
        }

        // 仅释放 0.1.0 与 Rider 撤回更改冲突的旧默认值，保留用户主动录入的同名组合。
        if (settings.Version == 0 && settings.HotKey == "Ctrl+Alt+Z")
        {
            settings.HotKey = "";
        }

        settings.HotKey = DesktopShortcut.TryParse(settings.HotKey, out DesktopShortcut gesture)
            ? gesture.ToString()
            : "";
    }

    private static void SanitizeColors(JsonObject json, string key)
    {
        if (json[key] is not JsonObject colors)
        {
            json.Remove(key);
            return;
        }

        foreach ((string name, JsonNode? node) in colors.ToArray())
        {
            if (ThemeColors.Parse(node.Text()) == null)
            {
                colors.Remove(name);
            }
        }
    }

    private static void SanitizeAccount(JsonObject json)
    {
        if (json.TryGetPropertyValue(nameof(AppSettings.Owner), out JsonNode? owner)
            && owner.Scalar<long>() is not >= 0)
        {
            // 无法确定历史记录归属时，不将其或账号在线状态带给下次登录的用户。
            json.Remove(nameof(AppSettings.Owner));
            json[nameof(AppSettings.MaintainPresence)] = false;
            json[nameof(AppSettings.StreamerMaintainPresence)] = false;
            json.Remove(nameof(AppSettings.Stars));
            json.Remove(nameof(AppSettings.Recent));
            json.Remove(nameof(AppSettings.Visits));
            return;
        }

        SanitizePresence(json, nameof(AppSettings.MaintainPresence));
        SanitizePresence(json, nameof(AppSettings.StreamerMaintainPresence));
        SanitizeRoomIds(json, nameof(AppSettings.Stars));
        SanitizeRoomIds(json, nameof(AppSettings.Recent));
        SanitizeVisits(json);
    }

    private static void SanitizePresence(JsonObject json, string key)
    {
        // 缺失字段使用模式默认值，损坏字段则关闭对应的上报。
        if (json.TryGetPropertyValue(key, out JsonNode? value) && value.Scalar<bool>() == null)
        {
            json[key] = false;
        }
    }

    private static void SanitizeRoomIds(JsonObject json, string key)
    {
        if (json[key] is not JsonArray rooms)
        {
            json.Remove(key);
            return;
        }

        for (int i = rooms.Count - 1; i >= 0; i--)
        {
            if (rooms[i].Scalar<long>() is not > 0)
            {
                rooms.RemoveAt(i);
            }
        }
    }

    private static void SanitizeVisits(JsonObject json)
    {
        if (json[nameof(AppSettings.Visits)] is not JsonObject visits)
        {
            json.Remove(nameof(AppSettings.Visits));
            return;
        }

        foreach ((string key, JsonNode? value) in visits.ToArray())
        {
            if (!long.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out long roomId)
                || roomId <= 0
                || key != roomId.ToString(CultureInfo.InvariantCulture)
                || value.Scalar<int>() is not > 0)
            {
                visits.Remove(key);
            }
        }
    }
}
