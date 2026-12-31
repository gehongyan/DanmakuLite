namespace DanmakuLite.Services.Diagnostics;

// 平均值与最大值包含完整区间。极端负载下仅用最近 4096 次计算 P99，避免采样自身无限增长。
internal sealed class DurationBuffer
{
    private readonly double[] _values = new double[4096];
    private long _count;
    private double _total;
    private double _maximum;

    internal void Add(double value)
    {
        _values[_count++ % _values.Length] = value;
        _total += value;
        _maximum = Math.Max(_maximum, value);
    }

    internal DurationSummary Take()
    {
        if (_count == 0)
        {
            return default;
        }

        int length = (int)Math.Min(_count, _values.Length);
        Array.Sort(_values, 0, length);
        double p99 = _values[(length * 99 - 1) / 100];
        DurationSummary result = new(_count, _total / _count, p99, _maximum);
        _count = 0;
        _total = _maximum = 0;
        return result;
    }
}
