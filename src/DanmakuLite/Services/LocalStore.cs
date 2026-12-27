using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Translation;

namespace DanmakuLite.Services;

internal sealed class LocalStore
{
    private readonly string _folder;

    public LocalStore() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DanmakuLite")) { }

    internal LocalStore(string folder) => _folder = folder;
    private string SessionPath => Path.Combine(_folder, "session.dat");
    private string SettingsPath => Path.Combine(_folder, "settings.json");
    private string TranslationPath => Path.Combine(_folder, "translation.dat");

    public TranslationProfile ReadTranslation()
    {
        if (!File.Exists(TranslationPath)) return new();
        try
        {
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(TranslationPath), null, DataProtectionScope.CurrentUser);
            try
            {
                var profile = JsonSerializer.Deserialize<TranslationProfile>(bytes);
                if (profile is { Captions: not null, Incoming: not null, Draft: not null } &&
                    Enum.IsDefined(profile.Captions.Mode) && Enum.IsDefined(profile.Incoming.Mode) &&
                    Enum.IsDefined(profile.Draft.Mode)) return profile;
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void SaveTranslation(TranslationProfile profile)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(profile);
        try { Write(TranslationPath, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public AppSettings ReadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new();
            var settings = ParseSettings(File.ReadAllBytes(SettingsPath));
            if (settings == null) return new() { MaintainPresence = false };
            // 0.1.0 默认抢占 Rider 的撤回更改。只迁移旧默认值，保留用户后来主动录入的同名组合。
            if (settings.Version == 0 && settings.HotKey == "Ctrl+Alt+Z")
                settings.HotKey = "";
            settings.HotKey = HotKeyGesture.TryParse(settings.HotKey, out var gesture) ? gesture.ToString() : "";
            if (!Enum.IsDefined(settings.SpeechLanguage)) settings.SpeechLanguage = Speech.SpeechLanguage.LightweightChinese;
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // 已有设置无法读取时，不把它当作首次启动自动上报。
            return new() { MaintainPresence = false };
        }
    }

    private static AppSettings? ParseSettings(byte[] bytes)
    {
        // 单项值损坏时只让该项回退到默认值，保留其他偏好。
        var options = new JsonDocumentOptions { AllowDuplicateProperties = false };
        if (JsonNode.Parse(bytes, documentOptions: options) is not JsonObject json) return null;
        bool streamer = json[nameof(AppSettings.CurrentPreset)] is JsonValue current &&
            current.TryGetValue<string>(out var name) && name == DisplayPreset.Streamer;
        var mode = streamer ? DisplayPreset.Streamer : DisplayPreset.Viewer;
        json[nameof(AppSettings.CurrentPreset)] = mode;
        SanitizeAccount(json);
        SanitizeColors(json, nameof(AppSettings.DarkColors));
        SanitizeColors(json, nameof(AppSettings.LightColors));
        SanitizeDisplay(json, mode, includesShared: true);
        if (json[nameof(AppSettings.AlternateLayout)] is JsonObject alternate)
            SanitizeDisplay(alternate, streamer ? DisplayPreset.Viewer : DisplayPreset.Streamer);
        else json.Remove(nameof(AppSettings.AlternateLayout));
        var settings = json.Deserialize<AppSettings>();
        if (settings == null) return null;
        NormalizeAppearance(settings);
        return settings;
    }

    private static void SanitizeColors(JsonObject json, string key)
    {
        if (json[key] is not JsonObject colors) { json.Remove(key); return; }
        foreach (var (name, node) in colors.ToArray())
            if (node is not JsonValue value || !value.TryGetValue<string>(out var text) || ThemeColors.Parse(text) == null)
                colors.Remove(name);
    }

    private static void NormalizeAppearance(AppSettings settings)
    {
        settings.Width = Math.Clamp(settings.Width, 240, Math.Max(240, SystemParameters.VirtualScreenWidth));
        settings.Height = Math.Clamp(settings.Height, 160, Math.Max(160, SystemParameters.VirtualScreenHeight));
        settings.Opacity = Math.Clamp(settings.Opacity, 0, 100);
        settings.ForegroundOpacity = Math.Clamp(settings.ForegroundOpacity, 5, 100);
        settings.FontSize = Math.Clamp(settings.FontSize, 12, 19);
        if (!Enum.IsDefined(settings.Theme)) settings.Theme = WindowTheme.Dark;
    }

    private static void SanitizeToolbar(JsonObject json, string source)
    {
        var defaults = ToolbarItem.Defaults(source);
        List<ToolbarItem> items = [];
        HashSet<ToolbarAction> seen = [];
        if (json[nameof(DisplayPreset.Toolbar)] is JsonArray saved)
        {
            foreach (var node in saved)
            {
                if (node is not JsonObject data ||
                    data[nameof(ToolbarItem.Action)] is not JsonValue key || !key.TryGetValue<int>(out var action) ||
                    data[nameof(ToolbarItem.Visibility)] is not JsonValue value || !value.TryGetValue<int>(out var visibility) ||
                    !Enum.IsDefined((ToolbarAction)action) || !Enum.IsDefined((ToolbarVisibility)visibility) ||
                    !seen.Add((ToolbarAction)action)) continue;
                items.Add(new ToolbarItem((ToolbarAction)action, (ToolbarVisibility)visibility));
            }
        }
        // 沿用默认顺序时把新增按钮放回对应位置。手动排过序则保留原顺序。
        if (items.Count < defaults.Length)
        {
            if (items.Select(i => i.Action).SequenceEqual(defaults.Select(i => i.Action).Where(seen.Contains)))
            {
                var savedItems = items.ToDictionary(i => i.Action);
                items = [.. defaults.Select(i => savedItems.GetValueOrDefault(i.Action, i))];
            }
            else items.AddRange(defaults.Where(item => !seen.Contains(item.Action)));
        }
        json[nameof(DisplayPreset.Toolbar)] = JsonSerializer.SerializeToNode(items);
    }

    private static void SanitizeAccount(JsonObject json)
    {
        if (json.TryGetPropertyValue(nameof(AppSettings.Owner), out var owner) &&
            (owner is not JsonValue id || !id.TryGetValue<long>(out var uid) || uid < 0))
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
        foreach (string key in new[] { nameof(AppSettings.MaintainPresence), nameof(AppSettings.StreamerMaintainPresence) })
        {
            // 缺失字段使用模式默认值，损坏字段则关闭对应的上报。
            if (json.TryGetPropertyValue(key, out var value) &&
                (value is not JsonValue flag || !flag.TryGetValue<bool>(out _)))
                json[key] = false;
        }
        foreach (string key in new[] { nameof(AppSettings.Stars), nameof(AppSettings.Recent) })
        {
            if (json[key] is not JsonArray rooms) { json.Remove(key); continue; }
            for (int i = rooms.Count - 1; i >= 0; i--)
                if (rooms[i] is not JsonValue room || !room.TryGetValue<long>(out var roomId) || roomId <= 0)
                    rooms.RemoveAt(i);
        }
        if (json[nameof(AppSettings.Visits)] is JsonObject visits)
        {
            foreach (var (key, value) in visits.ToArray())
                if (!long.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var roomId) || roomId <= 0 ||
                    key != roomId.ToString(CultureInfo.InvariantCulture) || value is not JsonValue count ||
                    !count.TryGetValue<int>(out var times) || times <= 0)
                    visits.Remove(key);
        }
        else json.Remove(nameof(AppSettings.Visits));
    }

    private static void SanitizeDisplay(JsonObject json, string modeName, bool includesShared = false)
    {
        bool streamer = modeName == DisplayPreset.Streamer;
        SanitizeToolbar(json, modeName);
        var sourceType = includesShared ? typeof(AppSettings) : typeof(DisplayPreset);
        foreach (var property in sourceType.GetProperties())
        {
            if (!json.TryGetPropertyValue(property.Name, out var node)) continue;
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            if (type == typeof(bool) && (node is not JsonValue flag || !flag.TryGetValue<bool>(out _)) ||
                type == typeof(string) && (node is not JsonValue text || !text.TryGetValue<string>(out _)) ||
                (type == typeof(int) || type.IsEnum) && (node is not JsonValue number || !number.TryGetValue<int>(out _)) ||
                type == typeof(double) && (node is not JsonValue size || !size.TryGetValue<double>(out var d) || !double.IsFinite(d)))
                json.Remove(property.Name);
        }
        json[nameof(DisplayPreset.ShowMessagePins)] ??= streamer;
        SanitizeLayout(json, streamer);
        static bool ValidMode(JsonNode? node) => node is JsonValue mode &&
            mode.TryGetValue<int>(out int value) && Enum.IsDefined((ReadMode)value);
        if (json[nameof(AppSettings.EventReadModes)] is JsonObject modes)
        {
            foreach (var (key, value) in modes.ToArray())
                if (!Enum.TryParse<LiveEventKind>(key, out var kind) || !Enum.IsDefined(kind) ||
                    kind.ToString() != key || !LiveEventOptions.HasReadMode(kind) || !ValidMode(value))
                    modes.Remove(key);
        }
        else json.Remove(nameof(AppSettings.EventReadModes));

        if (json[nameof(AppSettings.EventVisibility)] is JsonObject visibility)
        {
            foreach (var (key, value) in visibility.ToArray())
                if (!Enum.TryParse<LiveEventKind>(key, out var kind) || kind.ToString() != key ||
                    !LiveEventOptions.IsConfigurable(kind) || value is not JsonValue flag || !flag.TryGetValue<bool>(out _))
                    visibility.Remove(key);
        }
        else json.Remove(nameof(AppSettings.EventVisibility));

    }

    private static void SanitizeLayout(JsonObject json, bool streamer)
    {
        if (json[nameof(AppSettings.ChatLayout)] is JsonObject layout)
        {
            var custom = SanitizeGroups(layout);
            if (layout.Remove(nameof(ChatLayout.Workspace), out var saved) && saved != null)
            {
                try
                {
                    if (saved.Deserialize<WorkspaceLayout>() is { } restored &&
                        restored.IsValid() && MatchesGroups(restored, custom))
                        layout[nameof(ChatLayout.Workspace)] = saved;
                }
                catch (JsonException) { /* 布局损坏时仍使用用户设置的栏数与分类。 */ }
            }
            string[] fields = [nameof(ChatLayout.Columns), nameof(ChatLayout.Chat), nameof(ChatLayout.Gift),
                nameof(ChatLayout.SuperChat), nameof(ChatLayout.Guard), nameof(ChatLayout.Entrance), nameof(ChatLayout.Interaction)];
            foreach (string field in fields)
                if (layout[field] is not JsonValue number || !number.TryGetValue<int>(out int column) || column is < 1 or > 3)
                    layout.Remove(field);
            if (!layout.ContainsKey(nameof(ChatLayout.Columns)))
                layout[nameof(ChatLayout.Columns)] = streamer || layout.ContainsKey(nameof(ChatLayout.Workspace)) ? 2 : 1;
        }
        else json[nameof(AppSettings.ChatLayout)] = new JsonObject { [nameof(ChatLayout.Columns)] = streamer ? 2 : 1 };

        static FeedGroup SanitizeGroups(JsonObject target)
        {
            if (!target.Remove(nameof(ChatLayout.Groups), out var saved) || saved is not JsonArray { Count: > 0 } items)
                return FeedGroup.None;
            var names = EventGroup.BuiltIn.Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ids = FeedGroup.None;
            List<EventGroup> groups = [];
            foreach (var item in items)
            {
                if (item is not JsonObject group ||
                    group[nameof(EventGroup.Id)] is not JsonValue key || !key.TryGetValue<int>(out var raw) ||
                    group[nameof(EventGroup.Name)] is not JsonValue label || !label.TryGetValue<string>(out var text) ||
                    group[nameof(EventGroup.Events)] is not JsonArray events) continue;
                var id = (FeedGroup)raw;
                if (!System.Numerics.BitOperations.IsPow2(raw) || (id & FeedGroup.Custom) == 0 || (id & ids) != 0) continue;
                string name = text.Trim();
                if (name.Length is < 1 or > 12 || name.Any(char.IsControl) || names.Contains(name)) continue;

                List<LiveEventKind> kinds = [];
                foreach (var value in events)
                    if (value is JsonValue number && number.TryGetValue<int>(out int kind) &&
                        LiveEventOptions.HasReadMode((LiveEventKind)kind) && !kinds.Contains((LiveEventKind)kind))
                        kinds.Add((LiveEventKind)kind);
                if (kinds.Count == 0) continue;
                bool keep = group[nameof(EventGroup.KeepOriginal)] is not JsonValue flag ||
                    !flag.TryGetValue<bool>(out var original) || original;
                groups.Add(new(id, name, [.. kinds], keep));
                ids |= id;
                names.Add(name);
            }
            if (groups.Count > 0) target[nameof(ChatLayout.Groups)] = JsonSerializer.SerializeToNode(groups);
            return ids;
        }

        static bool MatchesGroups(WorkspaceLayout workspace, FeedGroup custom)
        {
            // 自定义组可以停靠或浮动。只要缺少或多出一个组，就按保留下来的组重建布局。
            for (int mask = (int)FeedGroup.Custom; mask != 0; mask &= mask - 1)
            {
                var id = (FeedGroup)(mask & -mask);
                if (workspace.Contains(id) != ((custom & id) != 0)) return false;
            }
            return true;
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        settings.Version = Math.Max(1, settings.Version);
        Write(SettingsPath, JsonSerializer.SerializeToUtf8Bytes(settings));
    }

    public string? ReadSession()
    {
        if (!File.Exists(SessionPath)) return null;
        var bytes = ProtectedData.Unprotect(File.ReadAllBytes(SessionPath), null, DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void SaveSession(string session)
    {
        var bytes = Encoding.UTF8.GetBytes(session);
        try { Write(SessionPath, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    public void ClearSession() => File.Delete(SessionPath);

    private void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(_folder);
        var staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(staging, bytes);
            File.Move(staging, path, true);
        }
        finally { File.Delete(staging); }
    }
}
