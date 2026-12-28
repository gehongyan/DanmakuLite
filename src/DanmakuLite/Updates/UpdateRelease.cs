using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DanmakuLite.Updates;

internal sealed class UpdateRelease
{
    private const int MaxPackageBytes = 32 * 1024 * 1024;

    public Version Version { get; }
    public long Size { get; }
    public string Sha256 { get; }
    public string FileName => InstallerName(Version);

    private UpdateRelease(Version version, long size, string sha256)
    {
        Version = version;
        Size = size;
        Sha256 = sha256;
    }

    internal static string InstallerName(Version version) => $"DanmakuLite-{version}-win-x64-Setup.exe";

    internal static Version? ParseStableVersion(string? value) =>
        Version.TryParse(value, out Version? version)
        && version.Build >= 0 && version.Revision < 0 && version.ToString() == value
        && version.Major <= 65535 && version.Minor <= 65535 && version.Build <= 65535
            ? version : null;

    internal static UpdateRelease Verify(ReadOnlyMemory<byte> json, string publicKey)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 8,
                AllowDuplicateProperties = false
            });
            JsonElement root = document.RootElement;
            string? Read(string name) => root.TryGetProperty(name, out JsonElement field)
                && field.ValueKind == JsonValueKind.String ? field.GetString() : null;

            if (root.ValueKind != JsonValueKind.Object
                || ParseStableVersion(Read("version")) is not { } version
                || !root.TryGetProperty("size", out JsonElement sizeField)
                || sizeField.ValueKind != JsonValueKind.Number
                || !sizeField.TryGetInt64(out long size) || size is <= 0 or > MaxPackageBytes
                || Read("sha256") is not { Length: 64 } hash || !hash.All(char.IsAsciiHexDigitLower)
                || Read("signature") is not { } signature)
            {
                throw new InvalidOperationException("更新清单格式不正确。");
            }

            // 验签使用发布端的 UTF-8 字段序列，包含末尾的换行，和 JSON 排版无关。
            string payload = FormattableString.Invariant($"DanmakuLite/win-x64\n{version}\n{size}\n{hash}\n");
            byte[] key = Convert.FromBase64String(publicKey);
            using ECDsa verifier = ECDsa.Create();
            verifier.ImportSubjectPublicKeyInfo(key, out int read);
            if (read != key.Length
                || verifier.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value
                || !verifier.VerifyData(Encoding.UTF8.GetBytes(payload), Convert.FromBase64String(signature),
                    HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
            {
                throw new InvalidOperationException("更新清单签名校验失败。");
            }

            return new UpdateRelease(version, size, hash);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("更新清单格式不正确。", ex);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            throw new InvalidOperationException("更新清单签名校验失败。", ex);
        }
    }
}
