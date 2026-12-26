using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(SettingsPath));
            if (settings is not { Stars: not null, Recent: not null, Visits: not null }) return new();
            // 0.1.0 默认抢占 Rider 的撤回更改。只迁移旧默认值，保留用户后来主动录入的同名组合。
            if (settings.Version == 0 && settings.HotKey == "Ctrl+Alt+Z")
                settings.HotKey = "";
            settings.HotKey = HotKeyGesture.TryParse(settings.HotKey, out var gesture) ? gesture.ToString() : "";
            settings.Width = Math.Clamp(settings.Width, 240, SystemParameters.VirtualScreenWidth);
            settings.Height = Math.Clamp(settings.Height, 160, SystemParameters.VirtualScreenHeight);
            settings.Opacity = Math.Clamp(settings.Opacity, 0, 100);
            settings.ForegroundOpacity = Math.Clamp(settings.ForegroundOpacity, 5, 100);
            settings.EventVisibility ??= new();
            if (!Enum.IsDefined(settings.Theme)) settings.Theme = WindowTheme.Dark;
            if (!Enum.IsDefined(settings.SpeechLanguage)) settings.SpeechLanguage = Speech.SpeechLanguage.LightweightChinese;
            settings.FontSize = Math.Clamp(settings.FontSize, 12, 19);
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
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
