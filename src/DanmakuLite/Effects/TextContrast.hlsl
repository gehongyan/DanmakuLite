// Only the foreground is sampled. The window fill and desktop are separate.
sampler2D foreground : register(s0);
float opacity : register(c0);
float4 pixelStep : register(c1);
float lightTheme : register(c2);

float light(float4 pixel)
{
    // WPF samples are premultiplied, so translucent panels contribute little.
    float4 luma = float4(0.299, 0.587, 0.114, 0);
    return dot(pixel, lerp(luma, float4(0, 0, 0, 1) - luma, lightTheme));
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 x = pixelStep.xy;
    float2 y = pixelStep.zw;
    float4 source = tex2D(foreground, uv);
    float adjacent = max(light(tex2D(foreground, uv + x)), light(tex2D(foreground, uv - x)));
    adjacent = max(adjacent, max(light(tex2D(foreground, uv + y)), light(tex2D(foreground, uv - y))));
    float diagonal = max(light(tex2D(foreground, uv + x + y)), light(tex2D(foreground, uv - x - y)));
    diagonal = max(diagonal, max(light(tex2D(foreground, uv + x - y)), light(tex2D(foreground, uv - x + y))));

    // Strengthen the text in either palette while keeping tinted surfaces subtle.
    float ink = saturate((light(source) - 0.12) * 1.8);
    float4 result = source;
    result.rgb = lerp(result.rgb, result.aaa * (1.0 - lightTheme), 0.36 * ink);

    // Composite a one-pixel contrasting outline behind the anti-aliased foreground.
    float outline = saturate((max(adjacent, diagonal * 0.78) - 0.20) * 1.6);
    float edge = (1.0 - source.a) * outline * 0.90;
    result.a += edge;
    result.rgb += edge * lightTheme;
    // Apply the slider once to the complete premultiplied foreground, including its outline.
    return result * opacity;
}
