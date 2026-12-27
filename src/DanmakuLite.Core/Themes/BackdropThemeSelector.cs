namespace DanmakuLite.Themes;

internal sealed class BackdropThemeSelector
{
    private bool _initialized;
    private bool _changePending;

    // 亮背景用浅色主题的深色文字，暗背景用深色主题的浅色文字。
    internal bool IsLight { get; private set; }

    internal bool Update(ReadOnlySpan<byte> brightness)
    {
        int light = 0, dark = 0;
        foreach (byte value in brightness)
        {
            if (value >= 148)
            {
                light++;
            }
            else if (value <= 108)
            {
                dark++;
            }
        }

        // 中间灰度不投票，至少三分之二的采样点一致才采用本次判断。
        int required = brightness.Length - brightness.Length / 3;
        if (brightness.Length < 3 || (light < required && dark < required))
        {
            _changePending = false;
            return false;
        }

        bool next = light >= required;
        bool changed = next != IsLight;
        // 首次明确时立即选色，之后连续两次判断相反才切换，过滤短暂闪光。
        if (_initialized && changed && !_changePending)
        {
            _changePending = true;
            return false;
        }

        _initialized = true;
        _changePending = false;
        IsLight = next;
        return changed;
    }
}
