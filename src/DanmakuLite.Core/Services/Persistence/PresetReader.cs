using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Services.Persistence;

internal static class PresetReader
{
    internal static void Sanitize(JsonObject json, string mode, bool includesShared = false)
    {
        bool streamer = mode == DisplayPreset.Streamer;
        SanitizeScalars(json, includesShared ? typeof(AppSettings) : typeof(DisplayPreset));
        json[nameof(DisplayPreset.ShowMessagePins)] ??= streamer;
        if (json[nameof(DisplayPreset.Composer)] is JsonObject composer)
        {
            SanitizeScalars(composer, typeof(ComposerOptions));
        }
        else
        {
            json.Remove(nameof(DisplayPreset.Composer));
        }
        SanitizeToolbar(json, mode);
        LayoutReader.Sanitize(json, streamer);
        SanitizeEvents(json, nameof(DisplayPreset.EventReadModes), ValidReadMode);
        SanitizeEvents(json, nameof(DisplayPreset.EventVisibility), ValidVisibility);
    }

    private static void SanitizeScalars(JsonObject json, Type target)
    {
        // 根据实际属性类型过滤，新增开关时无需再维护一份字段名列表。
        foreach (PropertyInfo property in target.GetProperties())
        {
            if (!json.TryGetPropertyValue(property.Name, out JsonNode? node))
            {
                continue;
            }

            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (type == typeof(bool) && node.Scalar<bool>() == null
                || type == typeof(string) && node.Text() == null
                || (type == typeof(int) || type.IsEnum) && node.Scalar<int>() == null
                || type == typeof(double) && (node.Scalar<double>() is not { } size || !double.IsFinite(size)))
            {
                json.Remove(property.Name);
            }
        }
    }

    private static void SanitizeToolbar(JsonObject json, string mode)
    {
        List<ToolbarItem> items = [];
        HashSet<ToolbarAction> seen = [];
        if (json[nameof(DisplayPreset.Toolbar)] is JsonArray saved)
        {
            foreach (JsonNode? node in saved)
            {
                if (node is not JsonObject data
                    || data[nameof(ToolbarItem.Action)].Scalar<int>() is not { } action
                    || data[nameof(ToolbarItem.Visibility)].Scalar<int>() is not { } visibility
                    || !Enum.IsDefined((ToolbarAction)action) || !Enum.IsDefined((ToolbarVisibility)visibility)
                    || !seen.Add((ToolbarAction)action))
                {
                    continue;
                }

                items.Add(new ToolbarItem((ToolbarAction)action, (ToolbarVisibility)visibility));
            }
        }

        ToolbarItem[] defaults = ToolbarItem.Defaults(mode);
        if (items.Count < defaults.Length)
        {
            // 保留手动排序。尚未拖动过的工具栏按默认顺序插入新增按钮。
            if (items.Select(i => i.Action).SequenceEqual(defaults.Select(i => i.Action).Where(seen.Contains)))
            {
                Dictionary<ToolbarAction, ToolbarItem> savedItems = items.ToDictionary(i => i.Action);
                items = [.. defaults.Select(i => savedItems.GetValueOrDefault(i.Action, i))];
            }
            else
            {
                items.AddRange(defaults.Where(item => !seen.Contains(item.Action)));
            }
        }

        json[nameof(DisplayPreset.Toolbar)] = JsonSerializer.SerializeToNode(items);
    }

    private static void SanitizeEvents(JsonObject json, string key, Func<LiveEventKind, JsonNode?, bool> validate)
    {
        if (json[key] is not JsonObject entries)
        {
            json.Remove(key);
            return;
        }

        foreach ((string name, JsonNode? value) in entries.ToArray())
        {
            if (!Enum.TryParse(name, out LiveEventKind kind) || kind.ToString() != name || !validate(kind, value))
            {
                entries.Remove(name);
            }
        }
    }

    private static bool ValidReadMode(LiveEventKind kind, JsonNode? value) =>
        LiveEventOptions.HasReadMode(kind) && value.Scalar<int>() is { } mode && Enum.IsDefined((ReadMode)mode);

    private static bool ValidVisibility(LiveEventKind kind, JsonNode? value) =>
        LiveEventOptions.IsConfigurable(kind) && value.Scalar<bool>() != null;
}
