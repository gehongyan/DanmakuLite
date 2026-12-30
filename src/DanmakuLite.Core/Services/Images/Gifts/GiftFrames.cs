namespace DanmakuLite.Services.Images;

// 只保留适合 20 DIP 礼物图标的缩略帧。时序按原始时间戳采样，界面忙时直接跳到当前帧。
internal sealed class GiftFrames<T> : IDisposable where T : class
{
    internal const int Edge = 40;
    private readonly List<T> _frames = [];
    private readonly List<int> _ends = [];

    internal int Count => _frames.Count;

    internal static bool Accepts(int width, int height, int frames) =>
        width is > 0 and <= 512 && height is > 0 and <= 512 && frames is > 0 and <= 120
        && width * height * frames <= 8_388_608;

    // 超出播放预算时仍可安全解出首帧，尺寸本身越界时不分配画布。
    internal static int FrameLimit(int width, int height, int count) =>
        count < 1 || !Accepts(width, height, 1) ? 0 : Accepts(width, height, count) ? count : 1;

    internal void Add(T frame, int milliseconds)
    {
        _frames.Add(frame);
        _ends.Add((_ends.Count == 0 ? 0 : _ends[^1]) + Math.Clamp(milliseconds, 10, 10_000));
    }

    internal T At(long milliseconds)
    {
        int index = _ends.BinarySearch((int)(milliseconds % _ends[^1]));
        return _frames[index < 0 ? ~index : index + 1];
    }

    public void Dispose()
    {
        foreach (T frame in _frames)
        {
            (frame as IDisposable)?.Dispose();
        }
        _frames.Clear();
        _ends.Clear();
    }
}
