namespace RenderLab.Client;

internal sealed record ClientResult(
    string Scenario,
    int Steps,
    double MedianMs,
    double P95Ms,
    double P99Ms,
    double MaxMs,
    long UiBytesPerStep,
    int Prepared,
    int Realized,
    int ProcessCpuMs,
    int WorkingSetMiB);
