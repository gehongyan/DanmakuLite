using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Services.Persistence;

internal static class LayoutReader
{
    private static readonly string[] ColumnFields =
    [
        nameof(ChatLayout.Columns),
        nameof(ChatLayout.Chat),
        nameof(ChatLayout.Gift),
        nameof(ChatLayout.SuperChat),
        nameof(ChatLayout.Guard),
        nameof(ChatLayout.Entrance),
        nameof(ChatLayout.Interaction)
    ];

    internal static void Sanitize(JsonObject preset, bool streamer)
    {
        if (preset[nameof(DisplayPreset.ChatLayout)] is not JsonObject layout)
        {
            layout = new JsonObject();
            preset[nameof(DisplayPreset.ChatLayout)] = layout;
        }

        FeedGroup custom = SanitizeGroups(layout);
        SanitizeWorkspace(layout, custom);

        foreach (string field in ColumnFields)
        {
            if (layout[field].Scalar<int>() is not (>= 1 and <= 3))
            {
                layout.Remove(field);
            }
        }

        layout[nameof(ChatLayout.Columns)] ??= streamer || layout.ContainsKey(nameof(ChatLayout.Workspace)) ? 2 : 1;
    }

    private static void SanitizeWorkspace(JsonObject layout, FeedGroup custom)
    {
        if (!layout.Remove(nameof(ChatLayout.Workspace), out JsonNode? saved) || saved == null)
        {
            return;
        }

        try
        {
            WorkspaceLayout? restored = saved.Deserialize<WorkspaceLayout>();
            if (restored?.IsValid(custom) == true)
            {
                layout[nameof(ChatLayout.Workspace)] = saved;
            }
        }
        catch (JsonException)
        {
            // 工作台损坏时只重建停靠树，仍使用用户设置的栏数和分类。
        }
    }

    private static FeedGroup SanitizeGroups(JsonObject layout)
    {
        if (!layout.Remove(nameof(ChatLayout.Groups), out JsonNode? saved)
            || saved is not JsonArray { Count: > 0 } items)
        {
            return FeedGroup.None;
        }

        HashSet<string> names = EventGroup.BuiltIn.Select(item =>
            item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        FeedGroup ids = FeedGroup.None;
        List<EventGroup> groups = [];
        foreach (JsonNode? item in items)
        {
            if (item is not JsonObject row || ReadGroup(row, names, ids) is not { } group)
            {
                continue;
            }

            groups.Add(group);
            ids |= group.Id;
            names.Add(group.Name);
        }

        if (groups.Count > 0)
        {
            layout[nameof(ChatLayout.Groups)] = JsonSerializer.SerializeToNode(groups);
        }

        return ids;
    }

    private static EventGroup? ReadGroup(JsonObject row, HashSet<string> names, FeedGroup ids)
    {
        if (row[nameof(EventGroup.Id)].Scalar<int>() is not { } raw || !BitOperations.IsPow2(raw))
        {
            return null;
        }

        FeedGroup id = (FeedGroup)raw;
        if ((id & FeedGroup.Custom) == 0 || (id & ids) != 0)
        {
            return null;
        }

        string? name = row[nameof(EventGroup.Name)].Text()?.Trim();
        if (name == null || !EventGroup.IsValidName(name) || names.Contains(name))
        {
            return null;
        }

        if (row[nameof(EventGroup.Events)] is not JsonArray events)
        {
            return null;
        }

        List<LiveEventKind> kinds = [];
        foreach (JsonNode? value in events)
        {
            if (value.Scalar<int>() is not { } number)
            {
                continue;
            }

            LiveEventKind kind = (LiveEventKind)number;
            if (LiveEventOptions.HasReadMode(kind) && !kinds.Contains(kind))
            {
                kinds.Add(kind);
            }
        }

        if (kinds.Count == 0)
        {
            return null;
        }

        bool keep = row[nameof(EventGroup.KeepOriginal)].Scalar<bool>() ?? true;
        return new EventGroup(id, name, [.. kinds], keep);
    }
}
