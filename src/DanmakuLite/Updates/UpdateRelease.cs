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
    public string FileName => $"DanmakuLite-{Version}-win-x64-Setup.exe";

    private UpdateRelease(Version version, long size, string sha256)
    {
        Version = version;
        Size = size;
        Sha256 = sha256;
    }

    internal static UpdateRelease Verify(ReadOnlyMemory<byte> json, string publicKey)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 8, AllowDuplicateProperties = false
            });
            var root = document.RootElement;
            string? Read(string name) => root.TryGetProperty(name, out var field) &&
                field.ValueKind == JsonValueKind.String ? field.GetString() : null;

            if (root.ValueKind != JsonValueKind.Object ||
                !System.Version.TryParse(Read("version"), out var version) ||
                version.Build < 0 || version.Revision >= 0 || version.ToString() != Read("version") ||
                version.Major > 65535 || version.Minor > 65535 || version.Build > 65535 ||
                !root.TryGetProperty("size", out var sizeField) || sizeField.ValueKind != JsonValueKind.Number ||
                !sizeField.TryGetInt64(out var size) || size is <= 0 or > MaxPackageBytes ||
                Read("sha256") is not { Length: 64 } hash || !hash.All(char.IsAsciiHexDigitLower) ||
                Read("signature") is not { } signature)
                throw new InvalidOperationException("更新清单格式不正确。");

            // 验签使用发布端的 UTF-8 字段序列，包含末尾的换行，和 JSON 排版无关。
            var payload = FormattableString.Invariant($"DanmakuLite/win-x64\n{version}\n{size}\n{hash}\n");
            var key = Convert.FromBase64String(publicKey);
            using var verifier = ECDsa.Create();
            verifier.ImportSubjectPublicKeyInfo(key, out var read);
            if (read != key.Length || verifier.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value ||
                !verifier.VerifyData(Encoding.UTF8.GetBytes(payload), Convert.FromBase64String(signature),
                    HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
                throw new InvalidOperationException("更新清单签名校验失败。");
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
