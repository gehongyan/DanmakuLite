namespace DanmakuLite.Updates;

// 仅远端请求、清单和包校验异常允许提示切源。本地安装、缓存、权限错误由原路径处理。
internal sealed class UpdateSourceException(string message, Exception? innerException = null)
    : InvalidOperationException(message, innerException);
