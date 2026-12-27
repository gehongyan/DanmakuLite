using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls.Primitives;
using DanmakuLite.Tests.Translation;
using DanmakuLite.Translation;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class TranslationPreviewTests(WpfTestHost host)
{
    private static readonly TranslationProfile Saved = new()
    {
        Captions = new(TranslationMode.OpenAi),
        Incoming = new(TranslationMode.Ollama, "日语"),
        Draft = new(TranslationMode.Baidu, "中文", "英语"),
        Endpoint = "https://previous.invalid/v1",
        ApiKey = "previous-key",
        Model = "previous-model",
        BaiduAppId = "123",
        BaiduSecret = "example-baidu",
        GoogleKey = "example-google"
    };

    private static HttpResponseMessage Reply(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body) };

    [Fact]
    public Task PickingAListedModelTestsUnsavedValuesAndPreservesManualNames() => host.RunAsync(() =>
    {
        List<string> requests = new();
        using HttpClient http = new(new TranslationRequestHandler(async (request, ct) =>
        {
            Assert.NotNull(request.RequestUri);
            requests.Add(request.RequestUri.AbsoluteUri);
            Assert.Equal("Bearer entered-key", request.Headers.Authorization?.ToString());
            if (request.Method == HttpMethod.Get)
            {
                return Reply("""{"data":[{"id":"alpha"},{"id":"beta"}]}""");
            }

            Assert.NotNull(request.Content);
            string body = await request.Content.ReadAsStringAsync(ct);
            Assert.Contains("\"model\":\"beta\"", body);
            return Reply("""{"choices":[{"message":{"content":"译文"}}]}""");
        }));
        CaptionTranslator translator = new(http);
        TranslationWindow view = new(Saved, TranslationArea.Captions, _ => translator);
        try
        {
            view.Model.ApplyTemplate();
            view.Endpoint.Text = "https://new.invalid/v1";
            Assert.True(view.LoadModelsAsync().IsCompletedSuccessfully);
            Assert.True(view.TestTranslationAsync().IsCompletedSuccessfully);
            Assert.Contains("地址已修改", view.Error.Text);
            Assert.Empty(requests);
            view.ApiKey.Password = "entered-key";
            view.Model.Text = "";
            view.RefreshModels.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(["alpha", "beta"], view.Model.Items.Cast<string>());
            Assert.Empty(view.Model.Text);
            view.Model.SelectedIndex = 1;
            Assert.Equal("beta", view.Model.Text);
            view.Test.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal("译文", view.TestResult.Text);
            Assert.Equal(Visibility.Visible, view.TestPreview.Visibility);
            Assert.Equal(Saved.For(TranslationArea.Captions), view.Result);
            Assert.Null(view.NewApiKey);
            Assert.Equal(["https://new.invalid/v1/models", "https://new.invalid/v1/chat/completions"], requests);
            view.ApiKey.Password = "updated-key";
            Assert.Empty(view.Model.Items);
            Assert.Equal("beta", view.Model.Text);
            Assert.Equal(Visibility.Collapsed, view.TestPreview.Visibility);
            view.Model.Text = "manual";
            Assert.True(view.TrySave());
            Assert.Equal("manual", view.Result.Model);
            Assert.Equal("updated-key", view.NewApiKey);
        }
        finally
        {
            view.Close();
        }
    });

    [Fact]
    public Task OllamaSelectionIsIndependentOfOpenAiAndSurvivesAnEmptyRefresh() => host.RunAsync(() =>
    {
        int calls = 0;
        using HttpClient http = new(new TranslationRequestHandler(async (request, ct) =>
        {
            Assert.NotNull(request.RequestUri);
            Assert.True(request.RequestUri.IsLoopback);
            Assert.Null(request.Headers.Authorization);
            if (request.Method == HttpMethod.Get)
            {
                return Reply(++calls == 1 ? """{"models":[{"name":"sample:1"}]}""" : """{"models":[]}""");
            }

            Assert.NotNull(request.Content);
            Assert.Contains("sample:1", await request.Content.ReadAsStringAsync(ct));
            return Reply("""{"message":{"content":"欢迎"}}""");
        }));
        CaptionTranslator translator = new(http);
        TranslationWindow view = new(Saved, TranslationArea.Incoming, _ => translator);
        try
        {
            Assert.True(view.LoadModelsAsync().IsCompletedSuccessfully);
            Assert.Equal("qwen3:1.7b", view.LocalModel.Text);
            view.LocalModel.SelectedIndex = 0;
            Assert.True(view.LoadModelsAsync().IsCompletedSuccessfully);
            Assert.Empty(view.LocalModel.Items);
            Assert.Equal("sample:1", view.LocalModel.Text);
            Assert.True(view.TestTranslationAsync().IsCompletedSuccessfully);
            Assert.Contains("こんにちは", view.Sample.Text);
            Assert.Equal("欢迎", view.TestResult.Text);
            view.OpenAi.IsChecked = true;
            Assert.Equal("previous-model", view.Model.Text);
            Assert.Equal(Visibility.Collapsed, view.TestPreview.Visibility);
            view.Ollama.IsChecked = true;
            Assert.True(view.TrySave());
            Assert.Equal("sample:1", view.Result.OllamaModel);
            Assert.Equal("previous-model", view.Result.Model);
        }
        finally
        {
            view.Close();
        }
    });

    [Fact]
    public Task MachineTestsUseTheSelectedCredentialsAndNeverSaveOrSendTheDraft() => host.RunAsync(() =>
    {
        TranslationHandler baidu = new("""{"trans_result":[{"dst":"Hello"}]}""");
        TranslationHandler google = new("""{"data":{"translations":[{"translatedText":"Welcome"}]}}""");
        using HttpClient first = new(baidu);
        using HttpClient second = new(google);
        CaptionTranslator baiduClient = new(first);
        CaptionTranslator googleClient = new(second);
        TranslationWindow view = new(Saved, TranslationArea.Draft,
            options => options.Mode == TranslationMode.Baidu ? baiduClient : googleClient);
        try
        {
            Assert.Equal(Visibility.Collapsed, view.ModelSettings.Visibility);
            view.BaiduAppId.Text = "456";
            Assert.True(view.TestTranslationAsync().IsCompletedSuccessfully);
            Assert.Null(baidu.Endpoint);
            view.BaiduSecret.Password = "new-baidu";
            Assert.True(view.TestTranslationAsync().IsCompletedSuccessfully);
            Assert.Equal("Hello", view.TestResult.Text);
            Assert.Contains("appid=456", baidu.Form);
            Assert.Contains(view.Sample.Text, WebUtility.UrlDecode(baidu.Form));
            view.Google.IsChecked = true;
            Assert.True(view.TestTranslationAsync().IsCompletedSuccessfully);
            Assert.Equal("example-google", google.GoogleKey);
            Assert.Equal("Welcome", view.TestResult.Text);
            Assert.Equal(Visibility.Visible, view.GoogleCredit.Visibility);
            view.ClearGoogle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(view.TestTranslationAsync().IsCompletedSuccessfully);
            Assert.Contains("清除密钥", view.Error.Text);
            Assert.Equal(Visibility.Collapsed, view.TestPreview.Visibility);
            Assert.Equal(Saved.For(TranslationArea.Draft), view.Result);
            Assert.Null(view.NewBaiduSecret);
            view.Off.IsChecked = true;
            Assert.Equal(Visibility.Collapsed, view.Test.Visibility);
        }
        finally
        {
            view.Close();
        }
    });

    [Fact]
    public Task UnsupportedListingAllowsAManualModelAndFailedTestKeepsTheDialogEditable() => host.RunAsync(() =>
    {
        using HttpClient http = new(new TranslationRequestHandler((request, _) =>
        {
            Assert.Equal("Bearer previous-key", request.Headers.Authorization?.ToString());
            return Task.FromResult(Reply("private", request.Method == HttpMethod.Get
                ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden));
        }));
        CaptionTranslator translator = new(http);
        TranslationWindow view = new(Saved, TranslationArea.Captions, _ => translator);
        try
        {
            Assert.True(view.LoadModelsAsync().IsCompletedSuccessfully);
            Assert.Contains("手动", view.ModelHint.Text);
            Assert.Equal("previous-model", view.Model.Text);
            view.Model.Text = "manual";
            Assert.True(view.TestTranslationAsync().IsCompletedSuccessfully);
            Assert.Contains("权限", view.Error.Text);
            Assert.DoesNotContain("private", view.Error.Text);
            Assert.True(view.TrySave());
            Assert.Equal("manual", view.Result.Model);
        }
        finally
        {
            view.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosingOrChangingServiceCancelsOutstandingRequests(bool close)
    {
        CancellationToken token = default;
        using HttpClient http = new(new TranslationRequestHandler(async (_, ct) =>
        {
            token = ct;
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException();
        }));
        CaptionTranslator translator = new(http);
        Task lookup = Task.CompletedTask, test = Task.CompletedTask;
        await host.RunAsync(() =>
        {
            TranslationWindow view = new(Saved, TranslationArea.Captions, _ => translator);
            try
            {
                lookup = view.LoadModelsAsync();
                view.ApiKey.Password = "replacement";
                Assert.True(token.IsCancellationRequested);
                test = view.TestTranslationAsync();
                Assert.False(token.IsCancellationRequested);
                Assert.Equal("取消测试", view.Test.Content);
                if (!close)
                {
                    view.Google.IsChecked = true;
                    Assert.True(token.IsCancellationRequested);
                    Assert.Equal(Visibility.Collapsed, view.TestPreview.Visibility);
                }
            }
            finally
            {
                view.Close();
            }
        });
        Assert.True(token.IsCancellationRequested);
        await Task.WhenAll(lookup, test).WaitAsync(TimeSpan.FromSeconds(5));
    }
}
