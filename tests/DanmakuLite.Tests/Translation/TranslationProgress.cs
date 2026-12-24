namespace DanmakuLite.Tests.Translation;

internal sealed class TranslationProgress(Action<int> report) : IProgress<int>
{
    public void Report(int value) => report(value);
}
