namespace DanmakuLite.Services.Images;

internal sealed class ImageFailures(TimeProvider clock)
{
    private const int Limit = 256;
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(30);
    private readonly Dictionary<ImageCacheKey, long> _failed = [];

    internal bool IsRecent(ImageCacheKey key)
    {
        lock (_failed)
        {
            if (!_failed.TryGetValue(key, out long time))
            {
                return false;
            }

            if (clock.GetElapsedTime(time) < Cooldown)
            {
                return true;
            }

            _failed.Remove(key);
            return false;
        }
    }

    internal void Record(ImageCacheKey key)
    {
        lock (_failed)
        {
            _failed[key] = clock.GetTimestamp();
            if (_failed.Count > Limit)
            {
                _failed.Remove(_failed.MinBy(item => item.Value).Key);
            }
        }
    }

    internal void Clear()
    {
        lock (_failed)
        {
            _failed.Clear();
        }
    }
}
