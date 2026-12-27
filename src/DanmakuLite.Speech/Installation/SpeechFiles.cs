namespace DanmakuLite.Speech.Installation;

internal sealed class SpeechFiles
{
    internal const string RuntimeBase =
        "https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/2.0.4/";

    internal static readonly SpeechFile RuntimePackage = new("org.k2fsa.sherpa.onnx.runtime.win-x64.2.0.4.nupkg",
        9050858, "0BE6EC94FF038281433A58A7F88D28F44EFD33F6B2E7D72D2200E02DF3F7D40D");
    internal static readonly SpeechFile Onnx = new("onnxruntime.dll",
        17799168, "7F66F939A881BAF4F46A2216496798EDF4A1429878B646D12674AA62F27D8A25");
    internal static readonly SpeechFile Sherpa = new("sherpa-onnx-c-api.dll",
        5864960, "ED3560D8ABD22766F97C873C00E51701FA92BE2A2B9A20646E21A8CDE681FB6A");
    internal static readonly SpeechFile Tokens = new("tokens.txt",
        48697, "8B294DB9045D6E5F94647F4C1EEC1AF4DA143A75053C399611444B378FF966AC");
    internal static readonly SpeechFile Encoder = new("encoder-epoch-99-avg-1.int8.onnx",
        21621684, "1C556EA57CEC304E55EC4B72E52C1CC098BB01476ED7D90F3DE939FE126487B1");
    internal static readonly SpeechFile Decoder = new("decoder-epoch-99-avg-1.int8.onnx",
        1888682, "22F123BB8CBA9B38974B3DF18A3F45E7081F4985EBB2E075D9F21F618C468BBF");
    internal static readonly SpeechFile Joiner = new("joiner-epoch-99-avg-1.int8.onnx",
        1795562, "A7CF9D82757BDCF786059454495A9CA95E4BD7347F72473FC08D794475C36169");

    internal static readonly SpeechFile SenseTokens = new("tokens.txt",
        315894, "F449EB28DC567533D7FA59BE34E2ABCA8784F771850C78A47FB731A31429A1DC");
    internal static readonly SpeechFile SenseModel = new("model.int8.onnx",
        239233841, "C71F0CE00BEC95B07744E116345E33D8CBBE08CEF896382CF907BF4B51A2CD51");

    internal static readonly SpeechFile[] Libraries = [Onnx, Sherpa];
    internal static readonly SpeechFiles Zipformer = new("zh-14m-2.0.4",
        "https://huggingface.co/csukuangfj/sherpa-onnx-streaming-zipformer-zh-14M-2023-02-23"
            + "/resolve/204ad334e2e683fd295359930cc16fc0432a23ac/",
        [Tokens, Decoder, Joiner, Encoder]);
    internal static readonly SpeechFiles SenseVoice = new("sensevoice-int8-2.0.4",
        "https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17"
            + "/resolve/2365baeacb507f821a0c8120fcee3d484dba7a07/",
        [SenseTokens, SenseModel]);

    internal string Folder { get; }
    internal string ModelBase { get; }
    internal SpeechFile[] Models { get; }
    internal SpeechFile[] Installed { get; }
    internal long DownloadBytes => RuntimePackage.Size + Models.Sum(file => (long)file.Size);

    private SpeechFiles(string folder, string modelBase, SpeechFile[] models)
    {
        Folder = folder;
        ModelBase = modelBase;
        Models = models;
        Installed = [.. models, .. Libraries];
    }

    internal async Task<bool> VerifyAsync(string folder, CancellationToken ct)
    {
        foreach (SpeechFile file in Installed)
        {
            if (!await file.VerifyAsync(folder, ct).ConfigureAwait(false))
            {
                return false;
            }
        }

        return true;
    }
}
