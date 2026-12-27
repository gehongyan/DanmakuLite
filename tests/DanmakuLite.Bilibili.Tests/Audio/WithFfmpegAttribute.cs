using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Audio;

namespace DanmakuLite.Bilibili.Tests.Audio;

internal sealed class WithFfmpegAttribute : FactAttribute
{
    public WithFfmpegAttribute()
    {
        try
        {
            _ = new FfmpegDecoder();
        }
        catch (BilibiliException)
        {
            Skip = "需要安装本机 FFmpeg 才能运行离线解码测试。";
        }
    }
}
