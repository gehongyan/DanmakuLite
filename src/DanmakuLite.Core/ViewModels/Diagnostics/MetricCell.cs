using CommunityToolkit.Mvvm.ComponentModel;
using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.ViewModels.Diagnostics;

internal sealed class MetricCell(string label, string hint, Func<PerformanceSample, string> read) : ObservableObject
{
    public string Label { get; } = label;
    public string Hint { get; } = hint;
    public string Value
    {
        get;
        private set => SetProperty(ref field, value);
    } = "—";

    internal void Update(PerformanceSample? sample) => Value = sample is { } item ? read(item) : "—";
}
