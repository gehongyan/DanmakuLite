using System.Diagnostics;
using DanmakuLite.Desktop.Interop;

namespace DanmakuLite.Desktop.Themes;

/// <summary>动效只改变渲染属性，完成、隐藏或被下一次操作替代后停止请求帧。</summary>
internal sealed class Motion : AvaloniaObject
{
    internal static readonly AttachedProperty<bool> EnabledProperty =
        AvaloniaProperty.RegisterAttached<Motion, Visual, bool>("Enabled", inherits: true);

    public static readonly AttachedProperty<double> ScaleProperty =
        AvaloniaProperty.RegisterAttached<Motion, Control, double>("Scale", 1);

    static Motion() => ScaleProperty.Changed.AddClassHandler<Control>((target, change) =>
        ScaleTo(target, change.GetNewValue<double>()));

    private Motion() { }

    public static void SetScale(Control control, double value) => control.SetValue(ScaleProperty, value);
    public static double GetScale(Control control) => control.GetValue(ScaleProperty);
    internal static bool Enabled(Visual visual) => visual.GetValue(EnabledProperty);

    // 主窗口收到系统设置变更后更新一次，所有分栏和独立窗口共用，滚动期间无需调用 Win32。
    internal static int WheelLines { get; private set; } = 3;

    internal static void Configure(Window window, AnimationMode mode)
    {
        bool native = window.TryGetPlatformHandle() is { HandleDescriptor: "HWND" };
        if (native)
        {
            WheelLines = SystemMotion.WheelLines;
        }
        bool enabled = mode == AnimationMode.Always
            || mode == AnimationMode.Automatic && native && SystemMotion.Allowed;
        window.SetValue(EnabledProperty, enabled);
    }

    private static void ScaleTo(Control control, double target)
    {
        double current = control.RenderTransform?.Value.M11 ?? 1;
        ScaleTransform scale = new(target, target);
        control.RenderTransform = scale;
        if (current == target || !control.IsEffectivelyEnabled)
        {
            return;
        }
        Run(control, target < current ? 70 : 100, progress =>
        {
            scale.ScaleX = scale.ScaleY = current + (target - current) * progress;
        }, () => ReferenceEquals(scale, control.RenderTransform));
    }

    internal static void FadeIn(Control control)
    {
        if (Enabled(control))
        {
            Run(control, 110, progress => control.Opacity = 0.7 + 0.3 * progress);
        }
    }

    internal static void Run(Control target, int duration, Action<double> update, Func<bool>? current = null)
    {
        if (!Enabled(target) || !target.IsEffectivelyVisible || TopLevel.GetTopLevel(target) is not { } root)
        {
            update(1);
            return;
        }
        long start = Stopwatch.GetTimestamp();
        update(0);
        root.RequestAnimationFrame(Tick);

        void Tick(TimeSpan timestamp)
        {
            if (current != null && !current())
            {
                return;
            }
            double t = Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration;
            if (t >= 1 || !Enabled(target) || !target.IsEffectivelyVisible || TopLevel.GetTopLevel(target) != root)
            {
                update(1);
                return;
            }
            update(t * (2 - t));
            root.RequestAnimationFrame(Tick);
        }
    }
}
