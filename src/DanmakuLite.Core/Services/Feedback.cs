using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;

namespace DanmakuLite.Services;

internal static class Feedback
{
    public static bool NeedsLogin(Exception error) => error is BilibiliException { Code: -101 or -111 or 401 };

    public static string Describe(Exception ex) => ex switch
    {
        BilibiliException error => error.Message,
        HttpRequestException { StatusCode: { } status } => $"平台请求失败（HTTP {(int)status}）",
        HttpRequestException or WebSocketException => "网络连接失败，请检查网络后重试",
        InvalidDataException or JsonException => "平台返回了无法识别的数据",
        TimeoutException or OperationCanceledException => "请求超时，请重试",
        UnauthorizedAccessException => "直播间拒绝连接，请检查登录状态",
        _ => "操作失败，请稍后重试"
    };
}
