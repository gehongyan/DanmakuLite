using System.Security.Cryptography;
using DanmakuLite.Updates;

namespace DanmakuLite.Packaging;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is not [var operation, var version, var path]
            || UpdateRelease.ParseStableVersion(version) is not { } tag)
        {
            Console.Error.WriteLine("Expected: <deltas|sign|verify|verify-base> X.Y.Z <directory>");
            return 2;
        }

        try
        {
            string directory = Path.GetFullPath(path);
            string key = UpdateClient.ReadPublicKey(typeof(UpdateClient).Assembly);
            switch (operation)
            {
                case "deltas":
                    PatchBuilder.Generate(directory, tag);
                    break;
                case "sign":
                    using (ECDsa signer = LoadSigningKey(key))
                    {
                        ReleaseFiles.Sign(directory, tag, signer);
                    }
                    break;
                case "verify":
                case "verify-base":
                    foreach (string file in ReleaseFiles.Verify(directory, tag, key, operation == "verify-base"))
                    {
                        Console.WriteLine(file);
                    }
                    break;
                default:
                    return 2;
            }
            return 0;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException
            or InvalidDataException or FormatException or CryptographicException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static ECDsa LoadSigningKey(string publicKey)
    {
        string? value = Environment.GetEnvironmentVariable("UPDATE_SIGNING_KEY");
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DanmakuLite.Publish", "updates-p256.dpapi");
        byte[] secret = string.IsNullOrEmpty(value)
            ? ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser)
            : Convert.FromBase64String(value);
        ECDsa signer = ECDsa.Create();
        try
        {
            signer.ImportPkcs8PrivateKey(secret, out int read);
            if (read != secret.Length || Convert.ToBase64String(signer.ExportSubjectPublicKeyInfo()) != publicKey)
            {
                throw new InvalidOperationException("Signing key does not match the packaged public key.");
            }
            return signer;
        }
        catch
        {
            signer.Dispose();
            throw;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }
}
