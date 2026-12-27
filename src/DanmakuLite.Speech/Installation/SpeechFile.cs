using System.Security.Cryptography;

namespace DanmakuLite.Speech.Installation;

internal sealed record SpeechFile(string Name, int Size, string Sha256)
{
    internal bool HasExpectedSize(string folder) =>
        new FileInfo(Path.Combine(folder, Name)) is { Exists: true } file && file.Length == Size;

    internal static InvalidOperationException CorruptFile() =>
        new("转写组件校验失败，请检查网络后重新安装。");

    internal async Task VerifyOrThrowAsync(string folder, CancellationToken ct)
    {
        if (!await VerifyAsync(folder, ct).ConfigureAwait(false))
        {
            throw CorruptFile();
        }
    }

    internal async Task<bool> VerifyAsync(string folder, CancellationToken ct)
    {
        if (!HasExpectedSize(folder))
        {
            return false;
        }

        await using FileStream file = File.OpenRead(Path.Combine(folder, Name));
        byte[] actual = await SHA256.HashDataAsync(file, ct).ConfigureAwait(false);
        return Convert.ToHexString(actual) == Sha256;
    }
}
