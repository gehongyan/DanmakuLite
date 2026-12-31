using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.ViewModels.Diagnostics;

internal sealed class MetricTrend
{
    internal const int Capacity = PerformanceMonitor.HistorySeconds;

    internal string First { get; private set; } = "";
    internal string Second { get; private set; } = "";
    internal string Scale { get; private set; } = "";
    internal int Count { get; private set; }
    internal double[] Primary { get; } = new double[Capacity];
    internal double[] Secondary { get; } = new double[Capacity];

    internal void Update(PerformanceSample[] samples, int series)
    {
        Count = samples.Length;
        double peak = 0;
        for (int i = 0; i < Count; i++)
        {
            PerformanceSample item = samples[i];
            (double first, double second) = series switch
            {
                1 when item.Layout.Count == 0 => (double.NaN, double.NaN),
                1 => (item.Layout.MeanMs, item.Layout.P99Ms),
                2 => (item.WorkingSet / 1048576d, item.Heap / 1048576d),
                _ => (item.ReceivedPerSecond, item.DisplayedPerSecond)
            };
            Primary[i] = first;
            Secondary[i] = second;
            if (double.IsFinite(first))
            {
                peak = Math.Max(peak, Math.Max(first, second));
            }
        }

        (string primary, string secondary, string unit) = series switch
        {
            1 => ("平均排版", "P99 排版", "ms"),
            2 => ("工作集", "托管堆", "MiB"),
            _ => ("接收", "展示", "条/s")
        };
        First = $"{primary}  {Latest(Primary)}";
        Second = $"{secondary}  {Latest(Secondary)}";
        Scale = $"近 60 秒  ·  峰值 {Number(peak)} {unit}";

        // 按两条曲线的共同峰值归一化，缺失值留作断点，不把空闲秒计为零耗时排版。
        double scale = Math.Max(0.001, peak);
        for (int i = 0; i < Count; i++)
        {
            Primary[i] /= scale;
            Secondary[i] /= scale;
        }

        string Latest(double[] seriesValues) => Count == 0 || !double.IsFinite(seriesValues[Count - 1])
            ? "—" : $"{Number(seriesValues[Count - 1])} {unit}";
        string Number(double value) => value.ToString(series == 1 ? "0.00" : "0.#");
    }
}
