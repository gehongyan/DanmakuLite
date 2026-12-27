using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

internal sealed class SignedManifest : IDisposable
{
    internal const string Package = "package";
    private readonly ECDsa _signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    internal string Key => Convert.ToBase64String(_signer.ExportSubjectPublicKeyInfo());

    internal string Manifest(string version = "0.2.1", long size = 7)
    {
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Package)));
        var data = Encoding.UTF8.GetBytes($"DanmakuLite/win-x64\n{version}\n{size}\n{sha256}\n");
        var signature = Convert.ToBase64String(_signer.SignData(data, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        return JsonSerializer.Serialize(new { version, size, sha256, signature, url = "https://other.invalid/other.exe" });
    }

    internal UpdateRelease Release(string version = "0.2.1") =>
        UpdateRelease.Verify(Encoding.UTF8.GetBytes(Manifest(version)), Key);

    public void Dispose() => _signer.Dispose();
}
