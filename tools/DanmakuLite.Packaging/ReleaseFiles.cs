using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using DanmakuLite.Updates;

namespace DanmakuLite.Packaging;

internal static class ReleaseFiles
{
    internal static void Sign(string directory, Version version, ECDsa signer)
    {
        JsonObject root = new() { ["version"] = version.ToString() };
        JsonObject variants = new();
        foreach (UpdateChannel channel in UpdateChannel.All)
        {
            UpdateArtifact installer = Inspect(directory, version, channel);
            JsonObject package = channel == UpdateChannel.Wpf ? root : new();
            SignFile(package, installer, channel, version, signer);
            if (package != root)
            {
                variants[channel.Id] = package;
            }
            JsonArray patches = [];
            foreach (Version from in PatchBuilder.Bases(directory, version))
            {
                string file = channel.DeltaName(version, from);
                if (!File.Exists(Path.Combine(directory, file)))
                {
                    continue;
                }
                UpdateArtifact delta = Inspect(directory, version, channel, from);
                if (!UpdateRelease.WorthApplying(delta.Size, installer.Size))
                {
                    throw new InvalidDataException($"Patch exceeds the transfer threshold: {file}");
                }
                PatchBuilder.Verify(directory, version, channel, from);
                JsonObject item = new() { ["from"] = from.ToString() };
                SignFile(item, delta, channel, version, signer, installer.Sha256);
                patches.Add(item);
            }
            if (patches.Count > 0)
            {
                package["deltas"] = patches;
            }
        }
        root["variants"] = variants;
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(root);
        if (manifest.Length > UpdateRelease.MaxManifestBytes)
        {
            throw new InvalidDataException("Oversized signed release manifest.");
        }
        File.WriteAllBytes(Path.Combine(directory, "latest.json"), manifest);
    }

    private static void SignFile(
        JsonObject data,
        UpdateArtifact file,
        UpdateChannel channel,
        Version version,
        ECDsa signer,
        string? installerHash = null)
    {
        byte[] signature = signer.SignData(file.SigningBytes(channel, version, installerHash),
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        data["size"] = file.Size;
        data["sha256"] = file.Sha256;
        data["signature"] = Convert.ToBase64String(signature);
    }

    internal static List<string> Verify(string directory, Version version, string publicKey, bool installersOnly)
    {
        string path = Path.Combine(directory, "latest.json");
        if (new FileInfo(path).Length > UpdateRelease.MaxManifestBytes)
        {
            throw new InvalidDataException("Oversized release manifest.");
        }
        byte[] manifest = File.ReadAllBytes(path);
        List<string> files = [];
        foreach (UpdateChannel channel in UpdateChannel.All)
        {
            UpdateRelease release = UpdateRelease.Verify(manifest, publicKey, channel, strict: true);
            if (release.Version != version || Inspect(directory, version, channel) != release.Installer)
            {
                throw new InvalidDataException($"Installer mismatch: {release.FileName}");
            }
            files.Add(release.FileName);
            if (installersOnly)
            {
                continue;
            }
            foreach (UpdateArtifact patch in release.Deltas)
            {
                if (!UpdateRelease.WorthApplying(patch.Size, release.Size)
                    || Inspect(directory, version, channel, patch.From) != patch)
                {
                    throw new InvalidDataException($"Invalid patch: {patch.FileName}");
                }
                files.Add(patch.FileName);
            }
        }
        files.Add("latest.json");
        return files;
    }

    private static UpdateArtifact Inspect(
        string directory,
        Version version,
        UpdateChannel channel,
        Version? from = null)
    {
        string name = from == null ? channel.InstallerName(version) : channel.DeltaName(version, from);
        string path = Path.Combine(directory, name);
        using FileStream stream = File.OpenRead(path);
        if (stream.Length <= 0 || stream.Length > channel.MaxBytes)
        {
            throw new InvalidDataException($"Invalid file size: {name}");
        }
        if (from == null)
        {
            FileVersionInfo metadata = FileVersionInfo.GetVersionInfo(path);
            if (metadata.FileVersion != $"{version}.0" || metadata.ProductName != "浮幕"
                || metadata.ProductVersion != version.ToString() || metadata.Comments != channel.Id)
            {
                throw new InvalidDataException($"Unexpected installer identity: {name}");
            }
        }
        return new UpdateArtifact(name, stream.Length, Convert.ToHexStringLower(SHA256.HashData(stream)), from);
    }
}
