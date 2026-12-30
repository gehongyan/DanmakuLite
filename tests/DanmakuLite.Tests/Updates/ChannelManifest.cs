using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DanmakuLite.Updates;

namespace DanmakuLite.Tests.Updates;

/// <summary>用临时密钥按协议独立签名，测试不会读取发布凭据。</summary>
internal sealed class ChannelManifest : IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    internal JsonObject Data { get; } = new();
    internal string Key => Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());
    internal byte[] Bytes => JsonSerializer.SerializeToUtf8Bytes(Data);

    internal ChannelManifest(
        string version = "3.0.1",
        byte[]? full = null,
        byte[]? patch = null,
        string from = "3.0.0")
    {
        full ??= new byte[1024];
        patch ??= [1, 2, 3, 4];
        Data["version"] = version;
        JsonObject variants = new();
        foreach (string id in new[] { "wpf-fdd", "wpf-scd", "avalonia-fdd", "avalonia-scd" })
        {
            string scope = id == "wpf-fdd" ? "DanmakuLite/win-x64" : $"DanmakuLite/win-x64/{id}";
            JsonObject item = id == "wpf-fdd" ? Data : new();
            string hash = Sign(item, scope, version, full);
            JsonObject delta = new() { ["from"] = from };
            Sign(delta, $"{scope}/delta-v1\n{from}\n{hash}", version, patch);
            item["deltas"] = new JsonArray(delta);
            if (item != Data)
            {
                variants[id] = item;
            }
        }
        Data["variants"] = variants;
    }

    private string Sign(JsonObject item, string scope, string version, byte[] bytes)
    {
        string hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        string payload = FormattableString.Invariant($"{scope}\n{version}\n{bytes.Length}\n{hash}\n");
        byte[] data = Encoding.UTF8.GetBytes(payload);
        item["size"] = bytes.Length;
        item["sha256"] = hash;
        item["signature"] = Convert.ToBase64String(_key.SignData(data, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        return hash;
    }

    internal UpdateRelease Read(UpdateChannel? channel = null, bool strict = true) =>
        UpdateRelease.Verify(Bytes, Key, channel, strict);

    public void Dispose() => _key.Dispose();
}
