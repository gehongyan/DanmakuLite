using System.Diagnostics;
using System.Security.Cryptography;
using DanmakuLite.Delta;
using DanmakuLite.Updates;

namespace DanmakuLite.Packaging;

internal static class PatchBuilder
{
    internal static IEnumerable<Version> Bases(string directory, Version version)
    {
        string folder = Path.Combine(directory, "bases");
        return !Directory.Exists(folder) ? [] : Directory.EnumerateDirectories(folder)
            .Select(path => UpdateRelease.ParseStableVersion(Path.GetFileName(path)))
            .OfType<Version>()
            .Where(item => item < version)
            .OrderDescending()
            .Take(UpdateRelease.MaxBases);
    }

    internal static void Generate(string directory, Version version)
    {
        foreach (Version from in Bases(directory, version))
        {
            foreach (UpdateChannel channel in UpdateChannel.All)
            {
                string source = Path.Combine(directory, "bases", from.ToString(), channel.Id);
                if (!Directory.Exists(source))
                {
                    continue;
                }
                string target = Path.Combine(directory, "payload", channel.Id);
                string path = Path.Combine(directory, channel.DeltaName(version, from));
                string installer = Path.Combine(directory, channel.InstallerName(version));
                if (!Compatible(source, target))
                {
                    Console.WriteLine($"Using full {channel.Id} installer from {from} after layout changes.");
                    continue;
                }
                using (FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    DeltaPackage.Create(source, target, output, default);
                }

                if (!UpdateRelease.WorthApplying(new FileInfo(path).Length, new FileInfo(installer).Length))
                {
                    File.Delete(path);
                    continue;
                }

                Verify(directory, version, channel, from);
                Console.WriteLine($"Verified {Path.GetFileName(path)} ({new FileInfo(path).Length} bytes)");
            }
        }
    }

    private static bool Compatible(string source, string target)
    {
        const string marker = "update-layout.txt";
        string old = Path.Combine(source, marker);
        string next = Path.Combine(target, marker);
        return File.Exists(old) && new FileInfo(old).Length == 64
            && new FileInfo(next).Length == 64 && File.ReadAllText(old) == File.ReadAllText(next);
    }

    internal static void Verify(string directory, Version version, UpdateChannel channel, Version from)
    {
        string source = Path.Combine(directory, "bases", from.ToString(), channel.Id);
        string target = Path.Combine(directory, "payload", channel.Id);
        string path = Path.Combine(directory, channel.DeltaName(version, from));
        string executable = channel.Executable;
        if (!Compatible(source, target)
            || FileVersionInfo.GetVersionInfo(Path.Combine(source, executable)).FileVersion != $"{from}.0"
            || FileVersionInfo.GetVersionInfo(Path.Combine(target, executable)).FileVersion != $"{version}.0")
        {
            throw new InvalidDataException("Mismatched source or target layout.");
        }

        DirectoryInfo scratch = Directory.CreateTempSubdirectory("DanmakuLite-verify-");
        try
        {
            using FileStream input = File.OpenRead(path);
            DeltaPackage.Apply(source, scratch.FullName, input, executable, default);
            string[] files = PackageFiles.List(target);
            if (!files.SequenceEqual(PackageFiles.List(scratch.FullName)))
            {
                throw new InvalidDataException("Unexpected files after reconstruction.");
            }
            foreach (string name in files)
            {
                using FileStream expected = PackageFiles.Open(target, name);
                using FileStream actual = PackageFiles.Open(scratch.FullName, name);
                if (!SHA256.HashData(expected).SequenceEqual(SHA256.HashData(actual)))
                {
                    throw new InvalidDataException($"Reconstruction mismatch: {name}");
                }
            }
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }
}
