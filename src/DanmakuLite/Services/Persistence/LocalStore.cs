using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DanmakuLite.Models;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Translation;

namespace DanmakuLite.Services;

internal sealed class LocalStore
{
    private readonly string _folder;

    public LocalStore()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DanmakuLite"))
    {
    }

    internal LocalStore(string folder) => _folder = folder;

    private string SessionPath => Path.Combine(_folder, "session.dat");
    private string SettingsPath => Path.Combine(_folder, "settings.json");
    private string TranslationPath => Path.Combine(_folder, "translation.dat");

    public AppSettings ReadSettings()
    {
        if (!File.Exists(SettingsPath)) return new();

        try
        {
            return SettingsReader.Read(
                File.ReadAllBytes(SettingsPath),
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // 已有设置无法读取时，不把它当作首次启动自动上报。
            return new() { MaintainPresence = false };
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        settings.Version = Math.Max(1, settings.Version);
        Write(SettingsPath, JsonSerializer.SerializeToUtf8Bytes(settings));
    }

    public string? ReadSession() => File.Exists(SessionPath)
        ? ReadProtected(SessionPath, static bytes => Encoding.UTF8.GetString(bytes))
        : null;

    public void SaveSession(string session) => WriteProtected(SessionPath, Encoding.UTF8.GetBytes(session));

    public void ClearSession() => File.Delete(SessionPath);

    public TranslationProfile ReadTranslation()
    {
        if (!File.Exists(TranslationPath)) return new();

        try
        {
            TranslationProfile? profile = ReadProtected(
                TranslationPath, static bytes => JsonSerializer.Deserialize<TranslationProfile>(bytes));
            if (profile is { Captions: not null, Incoming: not null, Draft: not null } &&
                Enum.IsDefined(profile.Captions.Mode) && Enum.IsDefined(profile.Incoming.Mode) &&
                Enum.IsDefined(profile.Draft.Mode))
                return profile;
        }
        catch (Exception error) when (error is IOException or CryptographicException
            or UnauthorizedAccessException or JsonException)
        {
            // 翻译配置与登录凭据独立。其损坏时保持各项翻译默认关闭。
        }

        return new();
    }

    public void SaveTranslation(TranslationProfile profile) =>
        WriteProtected(TranslationPath, JsonSerializer.SerializeToUtf8Bytes(profile));

    private static T ReadProtected<T>(string path, Func<ReadOnlySpan<byte>, T> deserialize)
    {
        byte[] bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        try
        {
            return deserialize(bytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private void WriteProtected(string path, byte[] bytes)
    {
        try
        {
            Write(path, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(_folder);
        string staging = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(staging, bytes);
            File.Move(staging, path, overwrite: true);
        }
        finally
        {
            File.Delete(staging);
        }
    }
}
