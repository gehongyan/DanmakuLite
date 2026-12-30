using System.Security.Cryptography;
using System.Text.Json;

namespace DanmakuLite.Updates;

internal sealed class UpdateRelease
{
    public UpdateChannel Channel { get; }
    public Version Version { get; }
    internal const int MaxManifestBytes = 16 * 1024;
    internal const int MaxBases = 3;
    internal UpdateArtifact Installer { get; }
    internal IReadOnlyList<UpdateArtifact> Deltas { get; }
    public long Size => Installer.Size;
    public string Sha256 => Installer.Sha256;
    public string FileName => Installer.FileName;

    private UpdateRelease(
        UpdateChannel channel,
        Version version,
        UpdateArtifact installer,
        IReadOnlyList<UpdateArtifact> deltas)
    {
        Channel = channel;
        Version = version;
        Installer = installer;
        Deltas = deltas;
    }

    internal static bool WorthApplying(long delta, long full) => delta > 0 && delta * 10 < full * 7;

    internal UpdateArtifact Select(Version current, UpdateChannel installed, bool managed) =>
        managed && installed == Channel && Version > current
            ? Deltas.FirstOrDefault(item => item.From == current && WorthApplying(item.Size, Size)) ?? Installer
            : Installer;

    internal string Prompt(bool switching, UpdateArtifact artifact)
    {
        string action = switching ? "切换至" : "更新至";
        string transfer = artifact.From == null
            ? $"完整安装包 {Installer.DisplaySize}"
            : $"增量包 {artifact.DisplaySize}，失败时自动下载完整包 {Installer.DisplaySize}";
        return $"{action}浮幕 v{Version}（{Channel.Name}）？\n{Channel.Requirement}。\n{transfer}。\n\n"
            + "下载完成后将重启浮幕，当前字幕和未发送的草稿会清空。登录、设置和模型会保留。";
    }

    internal bool IsEligible(Version current, UpdateChannel installed, bool switching) =>
        switching ? Channel != installed && Version >= current : Channel == installed && Version > current;

    internal static Version? ParseStableVersion(string? value) =>
        Version.TryParse(value, out Version? version)
        && version.Build >= 0 && version.Revision < 0 && version.ToString() == value
        && version.Major <= 65535 && version.Minor <= 65535 && version.Build <= 65535
            ? version : null;

    internal static UpdateRelease Verify(
        ReadOnlyMemory<byte> json,
        string publicKey,
        UpdateChannel? channel = null,
        bool strict = false)
    {
        try
        {
            if (json.Length is 0 or > MaxManifestBytes)
            {
                throw new InvalidOperationException("更新清单大小不正确。");
            }
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 8,
                AllowDuplicateProperties = false
            });
            JsonElement root = document.RootElement;
            channel ??= UpdateChannel.Wpf;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("version", out JsonElement value)
                || value.ValueKind != JsonValueKind.String
                || ParseStableVersion(value.GetString()) is not { } version)
            {
                throw new InvalidOperationException("更新清单版本不正确。");
            }

            JsonElement package = root;
            if (channel != UpdateChannel.Wpf
                && (!root.TryGetProperty("variants", out JsonElement variants)
                    || variants.ValueKind != JsonValueKind.Object
                    || !variants.TryGetProperty(channel.Id, out package)))
            {
                throw new InvalidOperationException("这个版本尚未提供所选安装包。");
            }

            byte[] key = Convert.FromBase64String(publicKey);
            using ECDsa verifier = ECDsa.Create();
            verifier.ImportSubjectPublicKeyInfo(key, out int read);
            if (read != key.Length
                || verifier.ExportParameters(false).Curve.Oid.Value != ECCurve.NamedCurves.nistP256.Oid.Value)
            {
                throw new InvalidOperationException("更新清单签名校验失败。");
            }

            UpdateArtifact installer = UpdateArtifact.Verify(package, verifier, channel, version);
            List<UpdateArtifact> deltas;
            try
            {
                deltas = ReadDeltas(package, verifier, channel, version, installer);
            }
            catch (Exception error) when (!strict && error is InvalidOperationException or FormatException
                or CryptographicException or ArgumentException)
            {
                // 可选补丁损坏时，仍可使用独立验签通过的完整安装包。
                deltas = [];
            }
            return new UpdateRelease(channel, version, installer, deltas);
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

    private static List<UpdateArtifact> ReadDeltas(
        JsonElement package,
        ECDsa verifier,
        UpdateChannel channel,
        Version version,
        UpdateArtifact installer)
    {
        List<UpdateArtifact> result = [];
        if (!package.TryGetProperty("deltas", out JsonElement deltas))
        {
            return result;
        }

        foreach (JsonElement delta in deltas.EnumerateArray())
        {
            if (result.Count >= MaxBases || !delta.TryGetProperty("from", out JsonElement source)
                || ParseStableVersion(source.GetString()) is not { } from || from >= version
                || result.Any(item => item.From == from))
            {
                throw new InvalidOperationException("增量清单版本不正确。");
            }

            result.Add(UpdateArtifact.Verify(delta, verifier, channel, version, from, installer.Sha256));
        }
        return result;
    }
}
