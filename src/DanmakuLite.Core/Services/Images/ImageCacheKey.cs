using System.Security.Cryptography;
using System.Text;

namespace DanmakuLite.Services.Images;

// 磁盘键只保留完整请求地址的摘要，避免把查询参数、用户名等写入文件名。
internal readonly record struct ImageCacheKey
{
    internal ImageCacheKey(Uri uri, bool avatar)
    {
        string address = uri.GetComponents(UriComponents.HttpRequestUrl, UriFormat.UriEscaped);
        string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(address)));
        bool face = avatar || uri.AbsolutePath.StartsWith("/bfs/face/", StringComparison.OrdinalIgnoreCase);
        Name = digest + (face ? ".face" : ".img");
    }

    internal string Name { get; }

    internal static bool IsFresh(FileInfo file, DateTime now)
    {
        TimeSpan age = now - file.LastWriteTimeUtc;
        return file.Length is > 0 and <= CdnImages.MaxBytes
            && age >= TimeSpan.Zero && age < TimeSpan.FromDays(file.Extension == ".face" ? 7 : 30);
    }
}
