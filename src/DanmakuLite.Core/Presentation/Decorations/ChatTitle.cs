namespace DanmakuLite.Presentation;

internal sealed record ChatTitle(string Name, int Width, string ImageUrl)
{
    internal const int Height = 20;
    internal const int Gap = 4;
}
