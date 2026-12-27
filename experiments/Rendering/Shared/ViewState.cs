namespace RenderLab;

public readonly record struct ViewState(
    int Realized, bool AtEnd, double Offset, double Width, double Height, double LastEdge,
    long LastSequence, int Paints, int? Prepared = null);
