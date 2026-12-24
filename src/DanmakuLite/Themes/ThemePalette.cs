namespace DanmakuLite.Themes;

internal static class ThemePalette
{
    private static readonly Uri LightSource = new(
        $"/{typeof(ThemePalette).Assembly.GetName().Name};component/Themes/Light.xaml", UriKind.Relative);

    public static Color Background(bool light) => light
        ? Color.FromRgb(248, 251, 255)
        : Color.FromRgb(18, 31, 48);

    public static void Apply(FrameworkElement target, bool light)
    {
        // 深色为应用默认资源。仅在当前窗口覆盖画刷，保留控件、草稿及滚动位置。
        var dictionaries = target.Resources.MergedDictionaries;
        var current = dictionaries.FirstOrDefault(d => d.Source == LightSource);
        if (light && current == null)
            dictionaries.Add(new ResourceDictionary { Source = LightSource });
        else if (!light && current != null)
            dictionaries.Remove(current);
    }
}
