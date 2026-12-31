using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DanmakuLite.Models;
using DanmakuLite.Translation;

namespace DanmakuLite.Services.Persistence;

internal sealed class LocalStore
{
    // 三份文件均为少量设置或凭据。读取和写入共用上限，避免生成下次无法读取的文件。
    internal const int MaxFileBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions TranslationJsonOptions = new()
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true
    };

    private readonly string _folder;
    internal bool SettingsUnavailable { get; private set; }

    public LocalStore()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DanmakuLite"))
    {
    }

    internal LocalStore(string folder) => _folder = folder;

    internal string DataFolder => _folder;
    private string SessionPath => Path.Combine(_folder, "session.dat");
    private string SettingsPath => Path.Combine(_folder, "settings.json");
    private string TranslationPath => Path.Combine(_folder, "translation.dat");

    public AppSettings ReadSettings(double screenWidth = 16384, double screenHeight = 16384)
    {
        SettingsUnavailable = false;

        try
        {
            return SettingsReader.Read(ReadFile(SettingsPath), screenWidth, screenHeight);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return new();
        }
        catch (JsonException)
        {
            // 文件内容无法解析时关闭在线上报，允许用户重新设置。
            return new() { MaintainPresence = false };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // 文件可能只是被占用。禁止保存计时器或退出流程用默认值覆盖尚未读取的设置。
            SettingsUnavailable = true;
            return new() { MaintainPresence = false };
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        if (SettingsUnavailable)
        {
            throw new IOException("尚未读取原设置，已停止写入。");
        }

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
        if (!File.Exists(TranslationPath))
        {
            return new();
        }

        try
        {
            TranslationProfile? profile = ReadProtected(
                TranslationPath, static bytes =>
                    JsonSerializer.Deserialize<TranslationProfile>(bytes, TranslationJsonOptions));
            if (profile != null
                && Enum.IsDefined(profile.Captions.Mode) && Enum.IsDefined(profile.Incoming.Mode)
                && Enum.IsDefined(profile.Draft.Mode))
            {
                return profile;
            }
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
        byte[] bytes = ProtectedData.Unprotect(ReadFile(path), null, DataProtectionScope.CurrentUser);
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
            CheckSize(bytes.Length);
            Write(path, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static byte[] ReadFile(string path)
    {
        using FileStream source = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long size = source.Length;
        CheckSize(size);
        byte[] bytes = new byte[(int)size];
        source.ReadExactly(bytes);
        return bytes;
    }

    private static void CheckSize(long size)
    {
        if (size > MaxFileBytes)
        {
            throw new IOException("本地配置文件过大。");
        }
    }

    private void Write(string path, byte[] bytes)
    {
        CheckSize(bytes.Length);
        Directory.CreateDirectory(_folder);
        string staging = $"{path}.{Guid.NewGuid():N}.tmp";
        FileStream target = new(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (target)
            {
                target.Write(bytes);
            }
            File.Move(staging, path, overwrite: true);
        }
        finally
        {
            File.Delete(staging);
        }
    }
}
