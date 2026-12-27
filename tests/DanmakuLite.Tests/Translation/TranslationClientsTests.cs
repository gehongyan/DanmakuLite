using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class TranslationClientsTests
{
    [Fact]
    public void LocalAndRemoteTranslationUseSeparateReusableConnections()
    {
        using TranslationClients clients = new();
        CaptionTranslator local = clients.Get(new(TranslationMode.Ollama));
        CaptionTranslator remote = clients.Get(new(TranslationMode.Google));

        Assert.NotSame(local, remote);
        Assert.Same(local, clients.Get(new(TranslationMode.OpenAI, Endpoint: "http://127.0.0.1:1234/v1")));
        Assert.Same(local, clients.Get(new(TranslationMode.OpenAI, Endpoint: "http://[::1]/v1")));
        Assert.Same(remote, clients.Get(new(TranslationMode.OpenAI)));
        Assert.Same(remote, clients.Get(new(TranslationMode.Baidu)));
        Assert.Null(clients.Bind(new(TranslationMode.Off), null));
    }

    [Fact]
    public void CannotCreateAnotherConnectionAfterShutdown()
    {
        TranslationClients clients = new();
        clients.Dispose();

        Assert.Throws<ObjectDisposedException>(() => clients.Get(new(TranslationMode.Google)));
    }
}
