using DanmakuLite.Speech;

namespace DanmakuLite.Services.Captions;

internal sealed class SpeechSession
{
    private readonly BilibiliClient _client;

    internal SpeechSession(BilibiliClient client, SpeechLanguage language)
    {
        _client = client;
        Model = new SpeechModel(language);
        Speech = new SpeechController(() => Model.IsInstalled, InstallAsync, ListenAsync);
    }

    internal SpeechModel Model { get; private set; }
    internal SpeechController Speech { get; }
    internal string? DecoderPath { get; set; }

    internal void UseLanguage(SpeechLanguage language)
    {
        if (Speech.Listening || Speech.Installing)
        {
            return;
        }
        Model = new SpeechModel(language);
        Speech.RefreshModel();
    }

    private Task InstallAsync(IProgress<int> progress, CancellationToken token)
    {
        SpeechModel model = Model;
        return Task.Run(() => model.InstallAsync(progress, token), token);
    }

    private Task ListenAsync(long room, Action<string, bool> report, CancellationToken token)
    {
        SpeechModel model = Model;
        return _client.StreamVoiceAsync(room, (pcm, ct) => model.RecognizeAsync(pcm, report, ct), token, DecoderPath);
    }

    internal string ModelPrompt()
    {
        SpeechModelInstallInfo info = Model.InstallInfo;
        return $"下载并安装「{Model.DisplayName}」？\n\n"
            + $"含本机识别组件，首次下载{info.DownloadSize}，安装后{info.InstalledSize}。\n"
            + $"已有的完整文件将复用。\n\n安装目录\n{info.Folder}";
    }
}
