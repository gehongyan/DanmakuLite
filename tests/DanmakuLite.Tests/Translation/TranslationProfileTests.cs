using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class TranslationProfileTests
{
    [Fact]
    public void OldProfilesKeepTheDefaultAndChangingOllamaOnlyAffectsLocalRoutes()
    {
        TranslationProfile? original =
            System.Text.Json.JsonSerializer.Deserialize<TranslationProfile>("""{"Model":"chat-remote"}""");
        Assert.NotNull(original);
        TranslationOptions local = original.For(TranslationArea.Incoming) with { Mode = TranslationMode.Ollama };
        Assert.Equal("qwen3:1.7b", local.OllamaModel);
        TranslationProfile profile = original.Change(TranslationArea.Captions, local, null)
            .Change(TranslationArea.Incoming, local, null)
            .Change(TranslationArea.Draft, local with { Mode = TranslationMode.OpenAi }, "example");
        TranslationProfile changed = profile.Change(TranslationArea.Incoming, local with
        {
            OllamaModel = "other:latest"
        }, null);
        Assert.False(profile.SameService(changed, TranslationArea.Captions));
        Assert.False(profile.SameService(changed, TranslationArea.Incoming));
        Assert.True(profile.SameService(changed, TranslationArea.Draft));
        Assert.Equal("other:latest", changed.For(TranslationArea.Captions).OllamaModel);
        Assert.Equal("chat-remote", changed.For(TranslationArea.Draft).Model);
    }

    [Fact]
    public void EachAreaStartsOffAndKeepsItsOwnLanguagePairAndDisplayPreference()
    {
        TranslationProfile profile = new();
        foreach (TranslationArea area in Enum.GetValues<TranslationArea>())
        {
            Assert.Equal(TranslationMode.Off, profile.For(area).Mode);
            Assert.False(profile.For(area).ShowOriginal);
        }
        TranslationOptions caption = new(TranslationMode.Ollama, "英语", "繁体中文", ShowOriginal: true);
        TranslationOptions incoming = new(TranslationMode.Google, "日语");
        TranslationOptions draft = new(TranslationMode.Google, "中文", "日语");
        TranslationProfile next = profile.Change(TranslationArea.Captions, caption, null)
            .Change(TranslationArea.Incoming, incoming, null, newGoogleKey: "example-google")
            .Change(TranslationArea.Draft, draft, null);
        Assert.Equal(caption, next.For(TranslationArea.Captions));
        Assert.Equal(incoming, next.For(TranslationArea.Incoming));
        Assert.Equal(draft, next.For(TranslationArea.Draft));
        TranslationProfile disabled = next.Change(TranslationArea.Incoming, incoming with
        {
            Mode = TranslationMode.Off
        }, null);
        Assert.True(next.SameService(disabled, TranslationArea.Draft));
        Assert.Equal("example-google", disabled.GoogleKey);
        TranslationProfile cleared = next.Change(TranslationArea.Incoming, incoming with
        {
            Mode = TranslationMode.Off
        }, null, newGoogleKey: "");
        Assert.False(next.SameService(cleared, TranslationArea.Draft));
        Assert.Equal(TranslationMode.Off, cleared.Draft.Mode);
        Assert.True(next.SameService(cleared, TranslationArea.Captions));
    }
}
