using System.IO;
using System.Windows.Media.Effects;

namespace DanmakuLite.Effects;

internal sealed class TextContrastEffect : ShaderEffect
{
    private static readonly Lazy<PixelShader> Shader = new(() =>
    {
        using Stream source = typeof(TextContrastEffect).Assembly.GetManifestResourceStream("TextContrast.ps")
            ?? throw new InvalidOperationException("缺少高对比文字资源。");
        PixelShader shader = new();
        shader.SetStreamSource(source);
        shader.Freeze();
        return shader;
    });

    public static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty(nameof(Input), typeof(TextContrastEffect), 0);

    public static readonly DependencyProperty ForegroundOpacityProperty = DependencyProperty.Register(
        nameof(ForegroundOpacity), typeof(double), typeof(TextContrastEffect),
        new UIPropertyMetadata(1d, PixelShaderConstantCallback(0)));

    private static readonly DependencyProperty LightThemeProperty = DependencyProperty.Register(
        nameof(LightTheme), typeof(double), typeof(TextContrastEffect),
        new UIPropertyMetadata(0d, PixelShaderConstantCallback(2)));

    private double LightTheme
    {
        get => (double)GetValue(LightThemeProperty);
        set => SetValue(LightThemeProperty, value);
    }

    public Brush Input
    {
        get => (Brush)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }

    public double ForegroundOpacity
    {
        get => (double)GetValue(ForegroundOpacityProperty);
        set => SetValue(ForegroundOpacityProperty, value);
    }

    public TextContrastEffect()
    {
        DdxUvDdyUvRegisterIndex = 1;
        PixelShader = Shader.Value;
        UpdateShaderValue(InputProperty);
        UpdateShaderValue(ForegroundOpacityProperty);
        UpdateShaderValue(LightThemeProperty);
    }

    internal static void Apply(UIElement target, bool enabled, double opacity, bool light = false)
    {
        // 高对比时着色器会在描边合成后统一应用前景不透明度，避免重复缩放。
        if (!enabled)
        {
            target.Effect = null;
            target.Opacity = opacity;
            return;
        }
        target.Opacity = 1;
        if (target.Effect is not TextContrastEffect effect)
        {
            target.Effect = effect = new TextContrastEffect();
        }

        effect.ForegroundOpacity = opacity;
        effect.LightTheme = light ? 1 : 0;
    }
}
