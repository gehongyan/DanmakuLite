using System.Security.Cryptography;
using System.Text;

namespace DanmakuLite.Translation;

// 百度通用翻译的 sign 字段固定使用 MD5，仅用于兼容该服务。避免把密钥和字幕拼进同一条字符串。
internal static class BaiduSignature
{
    internal static string Compute(string appId, string text, string salt, string apiKey)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        Append(appId);
        Append(text);
        Append(salt);
        Append(apiKey);
        return Convert.ToHexStringLower(hash.GetHashAndReset());

        void Append(string value)
        {
            int length = Encoding.UTF8.GetByteCount(value);
            Span<byte> bytes = length <= 256 ? stackalloc byte[length] : new byte[length];
            try
            {
                Encoding.UTF8.GetBytes(value, bytes);
                hash.AppendData(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
    }
}
