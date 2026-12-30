using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DanmakuLite.Updates;

/// <summary>文件名由内置通道推导。差分签名同时绑定来源版本和目标安装包摘要。</summary>
internal sealed record UpdateArtifact(string FileName, long Size, string Sha256, Version? From = null)
{
    internal string DisplaySize => Size switch
    {
        < 1024 => $"{Size} B",
        < 1024 * 1024 => $"{Size / 1024d:0.#} KiB",
        _ => $"{Size / 1048576d:0.##} MiB"
    };

    internal byte[] SigningBytes(UpdateChannel channel, Version version, string? installerHash = null)
    {
        string scope = From == null
            ? channel.SigningScope
            : $"{channel.SigningScope}/delta-v1\n{From}\n{installerHash}";
        return Encoding.UTF8.GetBytes(FormattableString.Invariant($"{scope}\n{version}\n{Size}\n{Sha256}\n"));
    }

    internal static UpdateArtifact Verify(
        JsonElement package,
        ECDsa verifier,
        UpdateChannel channel,
        Version version,
        Version? from = null,
        string? installerHash = null)
    {
        string? Read(string name) => package.TryGetProperty(name, out JsonElement field)
            && field.ValueKind == JsonValueKind.String ? field.GetString() : null;

        if (package.ValueKind != JsonValueKind.Object
            || !package.TryGetProperty("size", out JsonElement sizeField)
            || sizeField.ValueKind != JsonValueKind.Number
            || !sizeField.TryGetInt64(out long size) || size <= 0 || size > channel.MaxBytes
            || Read("sha256") is not { Length: 64 } hash || !hash.All(char.IsAsciiHexDigitLower)
            || Read("signature") is not { } signature)
        {
            throw new InvalidOperationException("更新清单格式不正确。");
        }

        string file = from == null ? channel.InstallerName(version) : channel.DeltaName(version, from);
        UpdateArtifact artifact = new(file, size, hash, from);
        if (!verifier.VerifyData(artifact.SigningBytes(channel, version, installerHash),
            Convert.FromBase64String(signature), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
        {
            throw new InvalidOperationException("更新清单签名校验失败。");
        }
        return artifact;
    }
}
