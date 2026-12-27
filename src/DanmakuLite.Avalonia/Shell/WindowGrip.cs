namespace DanmakuLite.Desktop.Shell;

internal static class WindowGrip
{
    internal static WindowEdge? Edge(Point point, Size size)
    {
        const int grip = 5;
        const int corner = 12;
        double right = size.Width - point.X;
        double bottom = size.Height - point.Y;
        if (point.Y < grip || bottom < grip || point.X < grip || right < grip)
        {
            if (point.Y < corner)
            {
                return point.X < corner ? WindowEdge.NorthWest : right < corner
                    ? WindowEdge.NorthEast : WindowEdge.North;
            }
            if (bottom < corner)
            {
                return point.X < corner ? WindowEdge.SouthWest : right < corner
                    ? WindowEdge.SouthEast : WindowEdge.South;
            }
            return point.X < grip ? WindowEdge.West : WindowEdge.East;
        }
        return null;
    }
}
