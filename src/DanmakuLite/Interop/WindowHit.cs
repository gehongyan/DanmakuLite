namespace DanmakuLite.Interop;

// WM_NCHITTEST 约定的返回值。
internal enum WindowHit
{
    Client = 1,
    Left = 10,
    Right = 11,
    Top = 12,
    TopLeft = 13,
    TopRight = 14,
    Bottom = 15,
    BottomLeft = 16,
    BottomRight = 17
}
