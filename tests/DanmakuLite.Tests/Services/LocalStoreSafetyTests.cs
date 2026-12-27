using System.IO;
using System.Security.Cryptography;
using System.Text;
using DanmakuLite.Models;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Services;

public sealed class LocalStoreSafetyTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("DanmakuLite-");

    private string SettingsPath => Path.Combine(_folder.FullName, "settings.json");

    [Fact]
    public void InaccessiblePreferencesAreNotOverwrittenOnExit()
    {
        LocalStore store = new(_folder.FullName);
        store.SaveSettings(new AppSettings { Width = 510, MaintainPresence = true });
        AppSettings fallback;
        using (File.Open(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            fallback = store.ReadSettings();
            Assert.True(store.SettingsUnavailable);
            Assert.False(fallback.MaintainPresence);
        }

        Assert.Throws<IOException>(() => store.SaveSettings(fallback));
        AppSettings restored = store.ReadSettings();
        Assert.False(store.SettingsUnavailable);
        Assert.Equal(510, restored.Width);
        Assert.True(restored.MaintainPresence);
        restored.Width = 480;
        store.SaveSettings(restored);
        Assert.Equal(480, store.ReadSettings().Width);
    }

    [Fact]
    public void OversizedFilesAreRejectedBeforeParsingOrDecryption()
    {
        LocalStore store = new(_folder.FullName);
        foreach (string name in new[] { "settings.json", "session.dat", "translation.dat" })
        {
            using FileStream file = File.Create(Path.Combine(_folder.FullName, name));
            file.SetLength(LocalStore.MaxFileBytes + 1);
        }

        AppSettings settings = store.ReadSettings();
        Assert.False(settings.MaintainPresence);
        Assert.Throws<IOException>(() => store.SaveSettings(settings));
        Assert.Equal(LocalStore.MaxFileBytes + 1, new FileInfo(SettingsPath).Length);
        Assert.Throws<IOException>(() => store.ReadSession());
        Assert.Equal(TranslationMode.Off, store.ReadTranslation().Incoming.Mode);
    }

    [Fact]
    public void OversizedWriteCannotReplaceASavedSession()
    {
        LocalStore store = new(_folder.FullName);
        store.SaveSession("synthetic-session");
        Assert.Throws<IOException>(() => store.SaveSession(new string('a', LocalStore.MaxFileBytes + 1)));
        Assert.Equal("synthetic-session", store.ReadSession());
        Assert.Empty(_folder.EnumerateFiles("*.tmp"));
    }

    [Theory]
    [InlineData("""{"Incoming":{"Mode":2,"Target":null}}""")]
    [InlineData("""{"Incoming":{"Mode":2},"Endpoint":null}""")]
    [InlineData("""{"Incoming":{"Mode":0,"Mode":2}}""")]
    [InlineData("""{"Incoming":{"Mode":2},"Draft":null}""")]
    public void InvalidTranslationSettingsDoNotEnableAnExternalService(string json)
    {
        byte[] protectedData = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(json),
            null,
            DataProtectionScope.CurrentUser);
        File.WriteAllBytes(Path.Combine(_folder.FullName, "translation.dat"), protectedData);

        TranslationProfile profile = new LocalStore(_folder.FullName).ReadTranslation();
        Assert.Equal(TranslationMode.Off, profile.Incoming.Mode);
        Assert.Equal(TranslationMode.Off, profile.Captions.Mode);
        Assert.Equal(TranslationMode.Off, profile.Draft.Mode);
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
