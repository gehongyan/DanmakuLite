using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class TranslationValidationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavedKeyIsNeverReusedWithAnotherEndpoint(bool modelsOnly)
    {
        TranslationProfile profile = new() { ApiKey = "synthetic-old", Model = "demo" };
        TranslationOptions next = profile.For(TranslationArea.Captions) with
        {
            Mode = TranslationMode.OpenAi,
            Endpoint = "https://example.invalid/v1"
        };

        Assert.NotNull(TranslationValidation.CheckEdit(profile, next, null, modelsOnly));
        Assert.Null(TranslationValidation.CheckEdit(profile, next, "synthetic-new", modelsOnly));
        Assert.Null(TranslationValidation.CheckEdit(profile, next, "", modelsOnly));
        Assert.Equal("synthetic-old", profile.ApiKey);
    }

    [Theory]
    [InlineData("synthetic key")]
    [InlineData("synthetic\nkey")]
    [InlineData("不合法的密钥")]
    public void InvalidSavedKeyIsRejectedWithoutEchoingTheInput(string key)
    {
        TranslationProfile profile = new() { GoogleKey = key };
        TranslationOptions options = new(TranslationMode.Google);

        string? error = TranslationValidation.CheckEdit(profile, options, null, modelsOnly: false);

        Assert.NotNull(error);
        Assert.DoesNotContain(key, error);
        Assert.Null(TranslationValidation.CheckEdit(profile, options, "replacement", modelsOnly: false));
    }

    [Fact]
    public void LoadingModelsDoesNotRequireAnExistingSelection()
    {
        TranslationProfile profile = new();
        TranslationOptions options = new(TranslationMode.OpenAi);
        Assert.Null(TranslationValidation.CheckEdit(profile, options, null, modelsOnly: true));
        Assert.NotNull(TranslationValidation.CheckEdit(profile, options, null, modelsOnly: false));
        Assert.False(TranslationValidation.IsKey(new string('a', 4097)));
        Assert.True(TranslationValidation.IsKey(new string('a', 4096)));
        Assert.False(TranslationValidation.IsModel("bad\rmodel"));
        Assert.False(TranslationValidation.IsBaiduAppId("123４"));
    }
}
