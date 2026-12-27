using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using static DanmakuLite.Translation.TranslationJson;

namespace DanmakuLite.Translation;

internal sealed class CaptionTranslator(HttpClient http)
{
    private const int MaxResponseBytes = 64 * 1024;

    public async Task<IReadOnlyList<string>> ListModelsAsync(
        TranslationOptions options,
        string? apiKey,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (options.Mode is not (TranslationMode.Ollama or TranslationMode.OpenAi))
        {
            throw new InvalidOperationException("当前翻译服务不支持选择模型。");
        }

        bool local = options.Mode == TranslationMode.Ollama;
        Uri endpoint = local
            ? new Uri(ChatTranslator.OllamaRoot + "tags")
            : ChatTranslator.OpenAiEndpoint(options.Endpoint, "models");
        AuthenticationHeaderValue? authorization = local ? null : ChatTranslator.Authorization(apiKey);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            CancellationToken token = timeout.Token;
            TranslationModelCatalog catalog = new(endpoint, local);
            Uri? page = endpoint;
            while (page != null)
            {
                using HttpRequestMessage request = new(HttpMethod.Get, page);
                request.Headers.Authorization = authorization;
                byte[] bytes = await ReadReplyAsync(request, local, catalog.RemainingBytes, token)
                    .ConfigureAwait(false);
                page = catalog.ReadPage(bytes, token);
            }

            token.ThrowIfCancellationRequested();
            return catalog.SortedNames();
        }
        catch (JsonException)
        {
            throw InvalidReply();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("获取模型列表超时，请检查服务或稍后重试。");
        }
    }

    public async Task<string> TranslateAsync(
        TranslationOptions options,
        string? apiKey,
        string text,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (options.Mode is not (TranslationMode.Ollama
            or TranslationMode.OpenAi
            or TranslationMode.Baidu
            or TranslationMode.Google))
        {
            throw new InvalidOperationException("请先选择字幕翻译服务。");
        }

        if (!TranslationValidation.HasLanguagePair(options.Source, options.Target))
        {
            throw new InvalidOperationException("请选择不同的原文语言和目标语言。");
        }

        if (string.IsNullOrWhiteSpace(text) || text.Length > 4096)
        {
            throw new InvalidOperationException("字幕为空或过长，已跳过翻译。");
        }

        bool local = options.Mode == TranslationMode.Ollama;
        bool machine = options.Mode is TranslationMode.Baidu or TranslationMode.Google;
        using HttpRequestMessage request = machine
            ? MachineTranslator.CreateRequest(options, apiKey, text)
            : ChatTranslator.CreateRequest(options, apiKey, text);
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(local ? 45 : 25));
        try
        {
            byte[] bytes = await ReadReplyAsync(request, local, MaxResponseBytes, timeout.Token).ConfigureAwait(false);
            using JsonDocument json = Parse(bytes);
            JsonElement root = json.RootElement;
            if (Field(root, "error").ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            {
                throw InvalidReply();
            }

            string? translated = machine
                ? MachineTranslator.ReadResponse(options.Mode, root)
                : ChatTranslator.ReadResponse(root, local);
            if (translated?.Trim() is not { Length: > 0 and <= 4096 } line)
            {
                throw InvalidReply();
            }

            return line.ReplaceLineEndings(" ");
        }
        catch (JsonException)
        {
            throw InvalidReply();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("翻译超时，请检查服务或稍后重试。");
        }
    }

    private async Task<byte[]> ReadReplyAsync(
        HttpRequestMessage request,
        bool local,
        int maxBytes,
        CancellationToken ct)
    {
        if (request.RequestUri is not { IsAbsoluteUri: true } endpoint)
        {
            throw new InvalidOperationException("翻译接口地址无效，请检查设置。");
        }

        try
        {
            using HttpResponseMessage response = await http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                ct).ConfigureAwait(false);
            CheckResponse(response, endpoint, local, listing: request.Method == HttpMethod.Get);
            if (response.Content.Headers.ContentLength > maxBytes)
            {
                throw InvalidReply();
            }

            await response.Content.LoadIntoBufferAsync(maxBytes, ct).ConfigureAwait(false);
            return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException(local ? "无法连接本机 Ollama，请确认服务已启动。" : "无法连接翻译接口，请检查地址和网络。");
        }
    }

    public async Task PullAsync(IProgress<int> progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromHours(1));
        CancellationToken token = timeout.Token;
        Uri endpoint = new(ChatTranslator.OllamaRoot + "pull");
        using HttpRequestMessage request = new(HttpMethod.Post, endpoint);
        request.Content = JsonContent.Create(new { model = ChatTranslator.DefaultOllamaModel, stream = true });
        try
        {
            progress.Report(0);
            using HttpResponseMessage response = await http.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                token).ConfigureAwait(false);
            CheckResponse(response, endpoint, true);
            await using Stream input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            OllamaPullProgress reader = new(progress);
            await reader.ReadAsync(input, token).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            throw InvalidReply();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("模型下载超时，请稍后重试。");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("模型下载中断，请检查本机 Ollama 服务和网络。");
        }
    }

    private static void CheckResponse(HttpResponseMessage response, Uri endpoint, bool local, bool listing = false)
    {
        if (response.RequestMessage?.RequestUri is { } address && address != endpoint
            || (int)response.StatusCode is >= 300 and < 400)
        {
            throw new InvalidOperationException("翻译接口返回了重定向，请检查接口地址。");
        }

        if (response.StatusCode == HttpStatusCode.OK)
        {
            return;
        }

        throw new InvalidOperationException(response.StatusCode switch
        {
            HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed when listing => "当前接口不支持获取模型列表。",
            HttpStatusCode.NotFound when local => "未找到本地翻译模型，请检查模型名称或先下载该模型。",
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "翻译接口拒绝访问，请检查 API Key 和权限。",
            HttpStatusCode.TooManyRequests => "翻译请求受限，请稍后重试。",
            _ => "翻译服务请求失败，请检查服务、地址和模型。"
        });
    }
}
