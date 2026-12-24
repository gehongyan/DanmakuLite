using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class TranslationProfileTests
{
    [Fact]
    public void OldProfilesKeepTheDefaultAndChangingOllamaOnlyAffectsLocalRoutes()
    {
        var original = System.Text.Json.JsonSerializer.Deserialize<TranslationProfile>("""{"Model":"chat-remote"}""")!;
        var local = original.For(TranslationArea.Incoming) with { Mode = TranslationMode.Ollama };
        Assert.Equal("qwen3:1.7b", local.OllamaModel);
        var profile = original.Change(TranslationArea.Captions, local, null)
            .Change(TranslationArea.Incoming, local, null)
            .Change(TranslationArea.Draft, local with { Mode = TranslationMode.OpenAI }, "example");
        var changed = profile.Change(TranslationArea.Incoming, local with { OllamaModel = "other:latest" }, null);
        Assert.False(profile.SameService(changed, TranslationArea.Captions));
        Assert.False(profile.SameService(changed, TranslationArea.Incoming));
        Assert.True(profile.SameService(changed, TranslationArea.Draft));
        Assert.Equal("other:latest", changed.For(TranslationArea.Captions).OllamaModel);
        Assert.Equal("chat-remote", changed.For(TranslationArea.Draft).Model);
    }

    [Fact]
    public void EachAreaStartsOffAndKeepsItsOwnLanguagePairAndDisplayPreference()
    {
        var profile = new TranslationProfile();
        foreach (var area in Enum.GetValues<TranslationArea>())
        {
            Assert.Equal(TranslationMode.Off, profile.For(area).Mode);
            Assert.False(profile.For(area).ShowOriginal);
        }
        var caption = new TranslationOptions(TranslationMode.Ollama, "英语", "繁体中文", ShowOriginal: true);
        var incoming = new TranslationOptions(TranslationMode.Google, "日语", "简体中文");
        var draft = new TranslationOptions(TranslationMode.Google, "中文", "日语");
        var next = profile.Change(TranslationArea.Captions, caption, null)
            .Change(TranslationArea.Incoming, incoming, null, newGoogleKey: "example-google")
            .Change(TranslationArea.Draft, draft, null);
        Assert.Equal(caption, next.For(TranslationArea.Captions));
        Assert.Equal(incoming, next.For(TranslationArea.Incoming));
        Assert.Equal(draft, next.For(TranslationArea.Draft));
        var disabled = next.Change(TranslationArea.Incoming, incoming with { Mode = TranslationMode.Off }, null);
        Assert.True(next.SameService(disabled, TranslationArea.Draft));
        Assert.Equal("example-google", disabled.GoogleKey);
        var cleared = next.Change(TranslationArea.Incoming, incoming with { Mode = TranslationMode.Off }, null, newGoogleKey: "");
        Assert.False(next.SameService(cleared, TranslationArea.Draft));
        Assert.Equal(TranslationMode.Off, cleared.Draft.Mode);
        Assert.True(next.SameService(cleared, TranslationArea.Captions));
    }
}
