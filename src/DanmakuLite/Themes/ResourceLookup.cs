namespace DanmakuLite.Themes;

// 必需资源在创建控件时一次性校验，不让错误模板延迟到消息到达时才暴露。
internal static class ResourceLookup
{
    internal static T Require<T>(this ResourceDictionary resources) where T : class =>
        RequireValue<T>(typeof(T).Name, resources[typeof(T)]);

    internal static T Require<T>(this ResourceDictionary resources, string key) where T : class =>
        RequireValue<T>(key, resources[key]);

    internal static T RequireResource<T>(this FrameworkElement element, string key) where T : class =>
        RequireValue<T>(key, element.TryFindResource(key));

    private static T RequireValue<T>(string key, object? value) where T : class
    {
        if (value is T resource) return resource;
        string actual = value?.GetType().Name ?? "未找到";
        throw new InvalidOperationException($"界面资源「{key}」需要 {typeof(T).Name}，实际为{actual}。");
    }
}
