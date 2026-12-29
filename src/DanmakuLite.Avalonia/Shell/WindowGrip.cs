using DanmakuLite.Interop;

namespace DanmakuLite.Desktop.Shell;

internal static class WindowGrip
{
    private const double Corner = 16;
    private const double Grip = WindowRect.ResizeEdge;

    private static readonly Cursor Horizontal = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor Vertical = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor MainDiagonal = new(StandardCursorType.BottomRightCorner);
    private static readonly Cursor CrossDiagonal = new(StandardCursorType.BottomLeftCorner);

    internal static WindowEdge? Edge(Point point, Size size, bool horizontalOnly = false)
    {
        if (point.X < 0 || point.Y < 0 || point.X >= size.Width || point.Y >= size.Height)
        {
            return null;
        }

        double right = size.Width - point.X;
        double bottom = size.Height - point.Y;
        if (!horizontalOnly)
        {
            if (point.X < Corner && point.Y < Corner)
            {
                return WindowEdge.NorthWest;
            }
            if (right <= Corner && point.Y < Corner)
            {
                return WindowEdge.NorthEast;
            }
            if (point.X < Corner && bottom <= Corner)
            {
                return WindowEdge.SouthWest;
            }
            if (right <= Corner && bottom <= Corner)
            {
                return WindowEdge.SouthEast;
            }
        }

        if (point.X < Grip)
        {
            return WindowEdge.West;
        }
        if (right <= Grip)
        {
            return WindowEdge.East;
        }
        if (horizontalOnly)
        {
            return null;
        }
        return point.Y < Grip ? WindowEdge.North : bottom <= Grip ? WindowEdge.South : null;
    }

    internal static Cursor? CursorFor(WindowEdge? edge) => edge switch
    {
        WindowEdge.NorthWest or WindowEdge.SouthEast => MainDiagonal,
        WindowEdge.NorthEast or WindowEdge.SouthWest => CrossDiagonal,
        WindowEdge.West or WindowEdge.East => Horizontal,
        WindowEdge.North or WindowEdge.South => Vertical,
        _ => null
    };
}
