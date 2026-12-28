namespace RenderLab.WpfApp.Scrolling;

internal sealed record ScrollAnomaly(
    int Sequence,
    int Pane,
    double Shift,
    double BottomDeviation,
    double RemainingScroll,
    bool HasGap);
