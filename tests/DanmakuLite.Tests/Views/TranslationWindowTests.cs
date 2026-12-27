using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Tests.Translation;
using DanmakuLite.Translation;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class TranslationWindowTests(WpfTestHost host)
{
    private static readonly TranslationOptions Saved = new(TranslationMode.OpenAi, Model: "sample-model");

    private static TranslationWindow Create(TranslationOptions? options = null, string? apiKey = "saved-openai",
        string? baiduSecret = null, string? googleKey = null)
    {
        TranslationProfile profile = new TranslationProfile().Change(TranslationArea.Captions, options
            ?? Saved, apiKey, baiduSecret, googleKey);
        return new(profile, TranslationArea.Captions, _ => throw new InvalidOperationException("不能自动下载模型"));
    }

    private static TranslationWindow CreateOllama(HttpClient http) =>
        new(new TranslationProfile { Captions = new(TranslationMode.Ollama) },
            TranslationArea.Captions, _ => new CaptionTranslator(http));

    [Fact]
    public Task BaiduHistoryNoticeIsSpecificToCaptionSettings() => host.RunAsync(() =>
    {
        foreach (TranslationArea area in Enum.GetValues<TranslationArea>())
        {
            TranslationWindow view = new(new TranslationProfile(), area, _ => throw new InvalidOperationException());
            try
            {
                view.Baidu.IsChecked = true;
                Assert.Equal(area == TranslationArea.Captions
                    ? Visibility.Visible
                    : Visibility.Collapsed, view.BaiduHistory.Visibility);
                Assert.Contains("缓存", view.BaiduHistory.Text);
                Assert.Contains("原文", view.BaiduHistory.Text);
                view.Google.IsChecked = true;
                Assert.Equal(Visibility.Collapsed, view.BaiduSettings.Visibility);
            }
            finally
            {
                view.Close();
            }
        }
    });

    [Fact]
    public Task SavedKeyIsNeverDisplayedAndOnlyRetainedOnItsOriginalEndpoint() => host.RunAsync(() =>
    {
        TranslationWindow view = Create();
        try
        {
            Assert.Empty(view.ApiKey.Password);
            Assert.True(view.TrySave());
            Assert.Null(view.NewApiKey);
            Assert.Equal(Saved, view.Result);
            view.ApiKey.Password = "sample-for-old-host";
            view.Endpoint.Text = "https://translate.example.org/v1";
            Assert.Empty(view.ApiKey.Password);
            Assert.False(view.TrySave());
            Assert.Contains("清除密钥", view.Error.Text);
            Assert.Equal(Saved, view.Result);
            view.ApiKey.Password = "sample-for-new-host";
            Assert.True(view.TrySave());
            Assert.Equal("sample-for-new-host", view.NewApiKey);
            Assert.Equal(view.Endpoint.Text, view.Result.Endpoint);
        }
        finally
        {
            view.Close();
        }
    });

    [Fact]
    public Task ClearingTheKeyAllowsAnUnauthenticatedServiceButStillChecksModelAndUrl() => host.RunAsync(() =>
    {
        TranslationWindow view = Create();
        try
        {
            view.Endpoint.Text = "http://translate.example.org/v1";
            view.ClearKey.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.False(view.TrySave());
            view.Endpoint.Text = "http://localhost:1234/v1";
            view.Model.Text = " ";
            Assert.False(view.TrySave());
            view.Model.Text = "local-model";
            Assert.True(view.TrySave());
            Assert.Equal("", view.NewApiKey);
            Assert.Equal("http://localhost:1234/v1", view.Result.Endpoint);
        }
        finally
        {
            view.Close();
        }
    });

    [Fact]
    public Task LocalTranslationPreservesThePreviousServiceAndPreventsIdenticalLanguages() => host.RunAsync(() =>
    {
        TranslationWindow view = Create();
        try
        {
            view.Endpoint.Text = "https://other.example.org/v1";
            view.Ollama.IsChecked = true;
            Assert.Equal(Visibility.Visible, view.Local.Visibility);
            Assert.Equal(Visibility.Collapsed, view.Remote.Visibility);
            RadioButton Language(Panel panel, string name) =>
                panel.Children.OfType<RadioButton>().Single(button => Equals(button.Content, name));
            Language(view.Sources, "日语").IsChecked = true;
            Assert.False(Language(view.Targets, "日语").IsEnabled);
            Language(view.Targets, "英语").IsChecked = true;
            Assert.True(view.TrySave());
            Assert.Equal(Saved with { Mode = TranslationMode.Ollama, Source = "日语", Target = "英语" }, view.Result);
            Assert.Null(view.NewApiKey);
            view.Off.IsChecked = true;
            Assert.True(view.TrySave());
            Assert.Equal(TranslationMode.Off, view.Result.Mode);
        }
        finally
        {
            view.Close();
        }
    });

    [Fact]
    public Task BaiduRequiresAMatchingAppIdAndNeverUsesAnotherServicesKey() => host.RunAsync(() =>
    {
        TranslationOptions options = Saved with { Mode = TranslationMode.Baidu, BaiduAppId = "12345" };
        TranslationWindow view = Create(options, baiduSecret: "saved-baidu");
        try
        {
            Assert.Equal(Visibility.Visible, view.BaiduSettings.Visibility);
            Assert.Empty(view.BaiduSecret.Password);
            Assert.Contains("已保存", view.BaiduHint.Text);
            Assert.True(view.TrySave());
            Assert.Null(view.NewBaiduSecret);
            view.BaiduSecret.Password = "sample-before-change";
            view.BaiduAppId.Text = "abc";
            Assert.Empty(view.BaiduSecret.Password);
            Assert.False(view.TrySave());
            view.BaiduAppId.Text = "45678";
            Assert.False(view.TrySave());
            Assert.Contains("App ID", view.Error.Text);
            Assert.Equal(options, view.Result);
            view.BaiduSecret.Password = "baidu-example";
            view.Google.IsChecked = true;
            Assert.False(view.TrySave());
            view.GoogleKey.Password = "google-example";
            Assert.True(view.TrySave());
            Assert.Equal("google-example", view.NewGoogleKey);
            Assert.Equal("12345", view.Result.BaiduAppId);
            Assert.Null(view.NewBaiduSecret);
            Assert.Null(view.NewApiKey);
            view.Baidu.IsChecked = true;
            Assert.True(view.TrySave());
            Assert.Equal("45678", view.Result.BaiduAppId);
            Assert.Equal("baidu-example", view.NewBaiduSecret);
            Assert.Null(view.NewApiKey);
            Assert.Null(view.NewGoogleKey);
        }
        finally
        {
            view.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task OnlyTheActiveServiceCanClearItsOwnKey(bool baidu) => host.RunAsync(() =>
    {
        TranslationWindow view = Create(Saved with
        {
            BaiduAppId = "123"
        }, baiduSecret: "saved-baidu", googleKey: "saved-google");
        try
        {
            view.ClearKey.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            (baidu ? view.Baidu : view.Google).IsChecked = true;
            Assert.True(view.TrySave());
            Assert.Null(view.NewApiKey);
            Assert.Null(view.NewBaiduSecret);
            Assert.Null(view.NewGoogleKey);
            (baidu ? view.ClearBaidu : view.ClearGoogle).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(view.TrySave());
            Assert.Equal(TranslationMode.Off, view.Result.Mode);
            Assert.Equal("", baidu ? view.NewBaiduSecret : view.NewGoogleKey);
            Assert.Null(baidu ? view.NewGoogleKey : view.NewBaiduSecret);
            Assert.Null(view.NewApiKey);
        }
        finally
        {
            view.Close();
        }
    });

    [Theory]
    [InlineData("粤语", "简体中文")]
    [InlineData("自动检测", "粤语")]
    public Task GoogleRejectsCantoneseForEitherLanguage(string source, string target) => host.RunAsync(() =>
    {
        TranslationWindow view = Create(
            new(TranslationMode.Google, source, target),
            apiKey: null,
            googleKey: "saved-google");
        try
        {
            Assert.Equal(Visibility.Visible, view.GoogleSettings.Visibility);
            Assert.Contains("已保存", view.GoogleHint.Text);
            Assert.Empty(view.GoogleKey.Password);
            Assert.False(view.TrySave());
            Assert.Contains("粤语", view.Error.Text);
            RadioButton cantonese = view.Sources.Children.OfType<RadioButton>().Single(b => b.Content is "粤语");
            Assert.False(cantonese.IsEnabled);
            view.Ollama.IsChecked = true;
            Assert.True(view.TrySave());
            Assert.Equal(source, view.Result.Source);
            Assert.Equal(target, view.Result.Target);
        }
        finally
        {
            view.Close();
        }
    });

    [Fact]
    public Task PullIsExplicitAndAFailureOffersManualInstallation() => host.RunAsync(() =>
    {
        int calls = 0;
        using HttpClient http = new(new TranslationRequestHandler((_, _) =>
        {
            calls++;
            return Task.FromException<HttpResponseMessage>(new HttpRequestException());
        }));
        TranslationWindow view = CreateOllama(http);
        try
        {
            string prompt = "";
            Assert.True(view.RequestDownloadAsync(text =>
            {
                prompt = text;
                return false;
            }).IsCompletedSuccessfully);
            Assert.Equal(0, calls);
            Assert.Contains("qwen3:1.7b", prompt);
            Assert.Contains("1.4 GB", prompt);
            Assert.Contains(@"%USERPROFILE%\.ollama\models", prompt);
            Assert.Contains("OLLAMA_MODELS", prompt);
            Assert.True(view.RequestDownloadAsync(_ => true).IsCompletedSuccessfully);
            Assert.Equal(1, calls);
            Assert.Equal(Visibility.Visible, view.DownloadHelp.Visibility);
            Assert.Contains("ollama pull qwen3:1.7b", view.DownloadHelp.Text);
            Assert.Contains(@"%USERPROFILE%\.ollama\models", view.DownloadHelp.Text);
            Assert.True(view.Download.IsEnabled);
        }
        finally
        {
            view.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BothClosingAndCancellingStopTheModelDownload(bool close)
    {
        Task pull = Task.CompletedTask;
        CancellationToken token = default;
        using HttpClient http = new(new TranslationRequestHandler(async (_, ct) =>
        {
            token = ct;
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("下载应已取消");
        }));
        await host.RunAsync(() =>
        {
            TranslationWindow view = CreateOllama(http);
            try
            {
                pull = view.RequestDownloadAsync(_ => true);
                Assert.False(view.TrySave());
                Assert.False(view.Modes.IsEnabled);
                if (!close)
                {
                    view.Download.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.True(token.IsCancellationRequested);
                }
            }
            finally
            {
                view.Close();
            }
        });
        Assert.True(token.IsCancellationRequested);
        await pull.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
