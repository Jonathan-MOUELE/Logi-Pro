using System.Collections.Concurrent;
using SkiaSharp;

namespace OpenCraft.Rendering.Shaders;

/// <summary>
/// Compiled SkSL (Skia Shading Language) runtime shader catalog and thread-safe cache.
/// </summary>
public static class SkslShaders
{
    private static readonly ConcurrentDictionary<string, SKRuntimeEffect> EffectCache = new(StringComparer.Ordinal);

    public const string ColorGradeKey = "color_grade_v1";
    public const string ChromaticAberrationKey = "fx_chromatic_aberration_v1";
    public const string HalationGlowKey = "fx_halation_glow_v1";
    public const string GlitchRgbKey = "fx_glitch_rgb_v1";
    public const string LensDistortionKey = "fx_lens_distortion_v1";
    public const string TiltShiftKey = "fx_tilt_shift_v1";
    public const string UnsharpMaskKey = "fx_unsharp_mask_v1";
    public const string PixelateKey = "fx_pixelate_v1";
    public const string DuotoneKey = "fx_duotone_v1";
    public const string ColorInvertKey = "fx_color_invert_v1";
    public const string FilmGrainKey = "fx_film_grain_v1";
    public const string VignetteKey = "fx_vignette_v1";
    public const string ChromaKey = "fx_chroma_key_v1";
    public const string ClarityDehazeKey = "fx_clarity_dehaze_v1";
    public const string PortraitGlowKey = "fx_portrait_glow_v1";
    public const string LightLeakKey = "fx_light_leak_v1";
    public const string RadialZoomBlurKey = "fx_radial_zoom_blur_v1";
    public const string VhsRetroTapeKey = "fx_vhs_retro_v1";
    public const string AnamorphicFlareKey = "fx_anamorphic_flare_v1";
    public const string CinematicLetterboxKey = "fx_letterbox_v1";
    public const string DirectionalMotionBlurKey = "fx_motion_blur_v1";
    public const string MirrorSymmetryKey = "fx_mirror_symmetry_v1";
    public const string SplitToningProKey = "fx_split_toning_v1";
    public const string ProLookFinishingKey = "pro_look_finishing_v1";
    public const string TransitionKey = "transition_v1";

    public static SKRuntimeEffect GetEffect(string key)
    {
        return EffectCache.GetOrAdd(key, k =>
        {
            string source = k switch
            {
                ColorGradeKey => ColorGradeSksl,
                ChromaticAberrationKey => ChromaticAberrationSksl,
                HalationGlowKey => HalationGlowSksl,
                GlitchRgbKey => GlitchRgbSksl,
                LensDistortionKey => LensDistortionSksl,
                TiltShiftKey => TiltShiftSksl,
                UnsharpMaskKey => UnsharpMaskSksl,
                PixelateKey => PixelateSksl,
                DuotoneKey => DuotoneSksl,
                ColorInvertKey => ColorInvertSksl,
                FilmGrainKey => FilmGrainSksl,
                VignetteKey => VignetteSksl,
                ChromaKey => ChromaKeySksl,
                ClarityDehazeKey => ClarityDehazeSksl,
                PortraitGlowKey => PortraitGlowSksl,
                LightLeakKey => LightLeakSksl,
                RadialZoomBlurKey => RadialZoomBlurSksl,
                VhsRetroTapeKey => VhsRetroTapeSksl,
                AnamorphicFlareKey => AnamorphicFlareSksl,
                CinematicLetterboxKey => CinematicLetterboxSksl,
                DirectionalMotionBlurKey => DirectionalMotionBlurSksl,
                MirrorSymmetryKey => MirrorSymmetrySksl,
                SplitToningProKey => SplitToningProSksl,
                ProLookFinishingKey => ProLookFinishingSksl,
                TransitionKey => TransitionSksl,
                _ => throw new ArgumentException($"Unknown SkSL shader key: {k}", nameof(key))
            };

            var effect = SKRuntimeEffect.CreateShader(source, out string? errorText);
            if (effect == null)
                throw new InvalidOperationException($"SkSL compilation failed for '{k}': {errorText}");
            return effect;
        });
    }

    public static IReadOnlyList<string> AllKeys { get; } =
    [
        ColorGradeKey,
        ChromaticAberrationKey,
        HalationGlowKey,
        GlitchRgbKey,
        LensDistortionKey,
        TiltShiftKey,
        UnsharpMaskKey,
        PixelateKey,
        DuotoneKey,
        ColorInvertKey,
        FilmGrainKey,
        VignetteKey,
        ChromaKey,
        ClarityDehazeKey,
        PortraitGlowKey,
        LightLeakKey,
        RadialZoomBlurKey,
        VhsRetroTapeKey,
        AnamorphicFlareKey,
        CinematicLetterboxKey,
        DirectionalMotionBlurKey,
        MirrorSymmetryKey,
        SplitToningProKey,
        ProLookFinishingKey,
        TransitionKey
    ];

    public const string ColorGradeSksl = @"
uniform shader u_image;
uniform shader u_curvesLut;
uniform shader u_lut3d;

uniform float2 u_resolution;
uniform float u_exposure;
uniform float u_contrast;
uniform float u_pivot;
uniform float u_temperature;
uniform float u_tint;
uniform float u_highlights;
uniform float u_shadows;
uniform float u_whites;
uniform float u_blacks;
uniform float u_saturation;
uniform float u_vibrance;

uniform float4 u_lift;
uniform float4 u_gamma;
uniform float4 u_gain;
uniform float4 u_offset;

uniform float3 u_hsl0;
uniform float3 u_hsl1;
uniform float3 u_hsl2;
uniform float3 u_hsl3;
uniform float3 u_hsl4;
uniform float3 u_hsl5;
uniform float u_hasHsl;

uniform float u_lutSize;
uniform float u_lutIntensity;
uniform float u_vignetteAmount;
uniform float u_vignetteFeather;
uniform float u_grainAmount;
uniform float u_time;

float3 rgbToHsl(float3 c) {
    float maxC = max(c.r, max(c.g, c.b));
    float minC = min(c.r, min(c.g, c.b));
    float l = (maxC + minC) * 0.5;
    float d = maxC - minC;
    if (d < 0.0001) {
        return float3(0.0, 0.0, l);
    }
    float s = l > 0.5 ? d / max(0.0001, 2.0 - maxC - minC) : d / max(0.0001, maxC + minC);
    float h = 0.0;
    if (maxC == c.r) {
        h = (c.g - c.b) / d + (c.g < c.b ? 6.0 : 0.0);
    } else if (maxC == c.g) {
        h = (c.b - c.r) / d + 2.0;
    } else {
        h = (c.r - c.g) / d + 4.0;
    }
    h /= 6.0;
    return float3(h, s, l);
}

float hueToRgb(float p, float q, float t) {
    if (t < 0.0) t += 1.0;
    if (t > 1.0) t -= 1.0;
    if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
    if (t < 0.5) return q;
    if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
    return p;
}

float3 hslToRgb(float3 hsl) {
    if (hsl.y < 0.0001) {
        return float3(hsl.z);
    }
    float q = hsl.z < 0.5 ? hsl.z * (1.0 + hsl.y) : hsl.z + hsl.y - hsl.z * hsl.y;
    float p = 2.0 * hsl.z - q;
    return float3(
        hueToRgb(p, q, hsl.x + 1.0 / 3.0),
        hueToRgb(p, q, hsl.x),
        hueToRgb(p, q, hsl.x - 1.0 / 3.0)
    );
}

float bandWeight(float hueDeg, float centerDeg) {
    float diff = abs(hueDeg - centerDeg);
    if (diff > 180.0) diff = 360.0 - diff;
    return clamp(1.0 - diff / 60.0, 0.0, 1.0);
}

float hash12(float2 p) {
    float3 p3 = fract(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

half4 main(float2 coord) {
    half4 src = u_image.eval(coord);
    float a = float(src.a);
    float3 rgb = a > 0.0001 ? float3(src.rgb) / a : float3(0.0);

    // 1. White Balance (Temperature + Tint)
    float temp = u_temperature * 0.0025;
    float tint = u_tint * 0.0025;
    rgb.r *= 1.0 + temp;
    rgb.g *= 1.0 - tint * 0.7;
    rgb.b *= 1.0 - temp + tint * 0.3;

    // 2. Exposure
    rgb *= exp2(u_exposure);

    // 3. Contrast around pivot
    float contrastScale = 1.0 + u_contrast;
    rgb = (rgb - u_pivot) * contrastScale + u_pivot;

    // 4. Highlights / Shadows / Whites / Blacks
    float luma = dot(rgb, float3(0.2126, 0.7152, 0.0722));
    float shadowMask = clamp(1.0 - luma * 2.0, 0.0, 1.0);
    float highMask = clamp((luma - 0.45) * 1.8, 0.0, 1.0);
    float blackMask = pow(clamp(1.0 - luma * 2.5, 0.0, 1.0), 1.5);
    float whiteMask = pow(clamp((luma - 0.6) * 2.5, 0.0, 1.0), 1.5);
    rgb += (u_shadows * 0.35 * shadowMask) + (u_highlights * 0.35 * highMask)
         + (u_blacks * 0.25 * blackMask) + (u_whites * 0.25 * whiteMask);

    // 5. DaVinci Lift / Gamma / Gain / Offset wheels
    float3 liftVec = u_lift.rgb + float3(u_lift.w);
    float3 gainVec = u_gain.rgb * max(0.01, u_gain.w);
    float3 gammaVec = clamp(float3(1.0) - (u_gamma.rgb + float3(u_gamma.w)) * 0.5, 0.2, 3.0);
    float3 offsetVec = u_offset.rgb + float3(u_offset.w);

    rgb = clamp(rgb, 0.0, 1.0);
    rgb = rgb + liftVec * (1.0 - rgb);
    rgb = rgb * gainVec + offsetVec;
    rgb = clamp(rgb, 0.0, 1.0);
    rgb = pow(max(rgb, float3(0.0001)), gammaVec);

    // 6. Saturation & Vibrance
    float l2 = dot(rgb, float3(0.2126, 0.7152, 0.0722));
    float satMax = max(rgb.r, max(rgb.g, rgb.b));
    float satMin = min(rgb.r, min(rgb.g, rgb.b));
    float curSat = satMax - satMin;
    float vibFactor = 1.0 + u_vibrance * (1.0 - clamp(curSat * 1.5, 0.0, 1.0));
    rgb = mix(float3(l2), rgb, u_saturation * vibFactor);
    rgb = clamp(rgb, 0.0, 1.0);

    // 7. 4-channel Tone Curves (256x2 opaque LUT: Row 0 = R/G/B, Row 1 = Luma)
    float lumaPre = dot(rgb, float3(0.2126, 0.7152, 0.0722));
    float lumaPost = float(u_curvesLut.eval(float2(clamp(lumaPre, 0.0, 1.0) * 255.0 + 0.5, 1.5)).r);
    float lumaRatio = lumaPre > 0.001 ? lumaPost / lumaPre : 1.0;
    if (lumaPre <= 0.001) {
        rgb += float3(lumaPost - lumaPre);
    } else {
        rgb = clamp(rgb * lumaRatio, 0.0, 1.0);
    }
    rgb.r = float(u_curvesLut.eval(float2(clamp(rgb.r, 0.0, 1.0) * 255.0 + 0.5, 0.5)).r);
    rgb.g = float(u_curvesLut.eval(float2(clamp(rgb.g, 0.0, 1.0) * 255.0 + 0.5, 0.5)).g);
    rgb.b = float(u_curvesLut.eval(float2(clamp(rgb.b, 0.0, 1.0) * 255.0 + 0.5, 0.5)).b);

    // 8. 6-Band HSL Secondary Adjustments
    if (u_hasHsl > 0.5) {
        float3 hsl = rgbToHsl(clamp(rgb, 0.0, 1.0));
        float hDeg = hsl.x * 360.0;
        float3 delta =
            u_hsl0 * bandWeight(hDeg, 0.0) +
            u_hsl1 * bandWeight(hDeg, 60.0) +
            u_hsl2 * bandWeight(hDeg, 120.0) +
            u_hsl3 * bandWeight(hDeg, 180.0) +
            u_hsl4 * bandWeight(hDeg, 240.0) +
            u_hsl5 * bandWeight(hDeg, 300.0);
        hsl.x = fract(hsl.x + delta.x / 360.0);
        hsl.y = clamp(hsl.y * (1.0 + delta.y), 0.0, 1.0);
        hsl.z = clamp(hsl.z + delta.z * 0.35, 0.0, 1.0);
        rgb = hslToRgb(hsl);
    }

    // 9. 3D .cube LUT trilinear lookup
    if (u_lutSize > 1.5 && u_lutIntensity > 0.001) {
        float n = u_lutSize;
        float3 scaled = clamp(rgb, 0.0, 1.0) * (n - 1.0);
        float b0 = floor(scaled.b);
        float b1 = min(b0 + 1.0, n - 1.0);
        float fb = scaled.b - b0;
        float3 lut0 = float3(u_lut3d.eval(float2(b0 * n + scaled.r + 0.5, scaled.g + 0.5)).rgb);
        float3 lut1 = float3(u_lut3d.eval(float2(b1 * n + scaled.r + 0.5, scaled.g + 0.5)).rgb);
        float3 lutRgb = mix(lut0, lut1, fb);
        rgb = mix(rgb, lutRgb, clamp(u_lutIntensity, 0.0, 1.0));
    }

    // 10. Vignette & Film Grain
    if (abs(u_vignetteAmount) > 0.001) {
        float2 uv = coord / max(u_resolution, float2(1.0));
        float dist = length((uv - 0.5) * float2(1.15, 1.0)) * 1.414;
        float feather = max(0.1, u_vignetteFeather);
        float vig = smoothstep(0.45, 0.45 + feather, dist);
        rgb *= (1.0 - u_vignetteAmount * vig);
    }
    if (u_grainAmount > 0.001) {
        float g = (hash12(coord + float2(u_time * 97.3, u_time * 53.1)) - 0.5) * u_grainAmount * 0.16;
        rgb += float3(g);
    }

    rgb = clamp(rgb, 0.0, 1.0);
    return half4(half3(rgb * a), half(a));
}
";

    public const string ChromaticAberrationSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_amount;
uniform float u_radial;

half4 main(float2 coord) {
    float2 center = u_resolution * 0.5;
    float2 dir = coord - center;
    float dist = length(dir) / max(length(center), 1.0);
    float2 normDir = length(dir) > 0.001 ? normalize(dir) : float2(1.0, 0.0);
    float shift = u_amount * mix(1.0, dist, u_radial);
    float2 offset = normDir * shift;

    half r = u_image.eval(coord + offset).r;
    half4 g = u_image.eval(coord);
    half b = u_image.eval(coord - offset).b;
    return half4(r, g.g, b, g.a);
}
";

    public const string HalationGlowSksl = @"
uniform shader u_image;
uniform float u_threshold;
uniform float u_intensity;
uniform float u_radius;

half4 main(float2 coord) {
    half4 base = u_image.eval(coord);
    float3 bloom = float3(0.0);
    float r = max(1.0, u_radius);

    for (int ix = -2; ix <= 2; ix++) {
        for (int iy = -2; iy <= 2; iy++) {
            float2 off = float2(float(ix), float(iy)) * (r * 0.5);
            float3 s = float3(u_image.eval(coord + off).rgb);
            float lum = dot(s, float3(0.2126, 0.7152, 0.0722));
            float mask = smoothstep(u_threshold, 1.0, lum);
            bloom += s * mask;
        }
    }
    bloom /= 25.0;
    // Slight warm red-orange halation bias like celluloid film
    float3 halation = bloom * float3(1.15, 0.92, 0.78) * u_intensity;
    float3 outRgb = clamp(float3(base.rgb) + halation, 0.0, 1.0);
    return half4(half3(outRgb), base.a);
}
";

    public const string GlitchRgbSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_intensity;
uniform float u_slices;
uniform float u_time;

float hash11(float p) {
    p = fract(p * 0.1031);
    p *= p + 33.33;
    p *= p + p;
    return fract(p);
}

half4 main(float2 coord) {
    float band = floor((coord.y / max(u_resolution.y, 1.0)) * max(2.0, u_slices));
    float rnd = hash11(band + floor(u_time * 18.0) * 13.7);
    float active = step(1.0 - u_intensity * 0.65, rnd);
    float shift = (rnd - 0.5) * 70.0 * u_intensity * active;
    float split = (3.0 + 18.0 * u_intensity);

    half r = u_image.eval(coord + float2(shift + split, 0.0)).r;
    half4 g = u_image.eval(coord + float2(shift, 0.0));
    half b = u_image.eval(coord + float2(shift - split, 0.0)).b;
    return half4(r, g.g, b, g.a);
}
";

    public const string LensDistortionSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_strength;

half4 main(float2 coord) {
    float2 uv = (coord / max(u_resolution, float2(1.0))) * 2.0 - 1.0;
    float r2 = dot(uv, uv);
    float2 warped = uv * (1.0 + u_strength * r2);
    float2 sampleCoord = (warped * 0.5 + 0.5) * u_resolution;
    if (sampleCoord.x < 0.0 || sampleCoord.y < 0.0 || sampleCoord.x >= u_resolution.x || sampleCoord.y >= u_resolution.y) {
        return half4(0.0, 0.0, 0.0, 1.0);
    }
    return u_image.eval(sampleCoord);
}
";

    public const string TiltShiftSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_focusY;
uniform float u_bandWidth;
uniform float u_blur;

half4 main(float2 coord) {
    float yNorm = coord.y / max(u_resolution.y, 1.0);
    float dist = max(0.0, abs(yNorm - u_focusY) - u_bandWidth * 0.5);
    float blurAmt = clamp(dist * 3.0, 0.0, 1.0) * u_blur;
    if (blurAmt < 0.25) {
        return u_image.eval(coord);
    }
    half4 acc = half4(0.0);
    for (int ix = -1; ix <= 1; ix++) {
        for (int iy = -1; iy <= 1; iy++) {
            acc += u_image.eval(coord + float2(float(ix), float(iy)) * blurAmt * 0.6);
        }
    }
    return acc / 9.0;
}
";

    public const string UnsharpMaskSksl = @"
uniform shader u_image;
uniform float u_amount;
uniform float u_radius;

half4 main(float2 coord) {
    half4 center = u_image.eval(coord);
    half4 blur = (
        u_image.eval(coord + float2(-u_radius, 0.0)) +
        u_image.eval(coord + float2( u_radius, 0.0)) +
        u_image.eval(coord + float2(0.0, -u_radius)) +
        u_image.eval(coord + float2(0.0,  u_radius))
    ) * 0.25;
    float3 sharp = clamp(float3(center.rgb) + (float3(center.rgb) - float3(blur.rgb)) * u_amount, 0.0, 1.0);
    return half4(half3(sharp), center.a);
}
";

    public const string PixelateSksl = @"
uniform shader u_image;
uniform float u_blockSize;

half4 main(float2 coord) {
    float b = max(2.0, u_blockSize);
    float2 snapped = (floor(coord / b) + 0.5) * b;
    return u_image.eval(snapped);
}
";

    public const string DuotoneSksl = @"
uniform shader u_image;
uniform float u_warmth;
uniform float u_mix;

half4 main(float2 coord) {
    half4 src = u_image.eval(coord);
    float lum = dot(float3(src.rgb), float3(0.2126, 0.7152, 0.0722));
    float3 shadowCol = float3(0.07, 0.14, 0.28);
    float3 highCol = mix(float3(0.95, 0.68, 0.34), float3(1.0, 0.52, 0.22), u_warmth);
    float3 duo = mix(shadowCol, highCol, smoothstep(0.05, 0.95, lum));
    float3 outRgb = mix(float3(src.rgb), duo, clamp(u_mix, 0.0, 1.0));
    return half4(half3(outRgb), src.a);
}
";

    public const string ColorInvertSksl = @"
uniform shader u_image;
uniform float u_mix;

half4 main(float2 coord) {
    half4 src = u_image.eval(coord);
    float3 inv = float3(src.a) - float3(src.rgb);
    float3 outRgb = mix(float3(src.rgb), max(inv, float3(0.0)), clamp(u_mix, 0.0, 1.0));
    return half4(half3(outRgb), src.a);
}
";

    public const string FilmGrainSksl = @"
uniform shader u_image;
uniform float u_amount;
uniform float u_size;
uniform float u_time;

float hash12(float2 p) {
    float3 p3 = fract(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

half4 main(float2 coord) {
    half4 src = u_image.eval(coord);
    float2 cell = floor(coord / max(0.5, u_size));
    float g = (hash12(cell + float2(u_time * 79.1, u_time * 41.7)) - 0.5) * u_amount * 0.22;
    float3 outRgb = clamp(float3(src.rgb) + float3(g * float(src.a)), 0.0, 1.0);
    return half4(half3(outRgb), src.a);
}
";

    public const string VignetteSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_amount;
uniform float u_feather;

half4 main(float2 coord) {
    half4 src = u_image.eval(coord);
    float2 uv = coord / max(u_resolution, float2(1.0));
    float dist = length((uv - 0.5) * float2(1.15, 1.0)) * 1.414;
    float vig = smoothstep(0.45, 0.45 + max(0.1, u_feather), dist);
    float3 outRgb = float3(src.rgb) * (1.0 - u_amount * vig);
    return half4(half3(clamp(outRgb, 0.0, 1.0)), src.a);
}
";

    public const string ChromaKeySksl = @"
uniform shader u_image;
uniform float u_hueTarget;
uniform float u_similarity;
uniform float u_smoothness;
uniform float u_spill;

float getHue(float3 c) {
    float maxC = max(c.r, max(c.g, c.b));
    float minC = min(c.r, min(c.g, c.b));
    float d = maxC - minC;
    if (d < 0.0001) return 0.0;
    float h = 0.0;
    if (maxC == c.r) h = (c.g - c.b) / d + (c.g < c.b ? 6.0 : 0.0);
    else if (maxC == c.g) h = (c.b - c.r) / d + 2.0;
    else h = (c.r - c.g) / d + 4.0;
    return h / 6.0;
}

half4 main(float2 coord) {
    half4 src = u_image.eval(coord);
    float a = float(src.a);
    float3 rgb = a > 0.0001 ? float3(src.rgb) / a : float3(0.0);

    float maxC = max(rgb.r, max(rgb.g, rgb.b));
    float minC = min(rgb.r, min(rgb.g, rgb.b));
    float sat = maxC > 0.001 ? (maxC - minC) / maxC : 0.0;
    float hue = getHue(rgb);

    float hDiff = abs(hue - u_hueTarget);
    if (hDiff > 0.5) hDiff = 1.0 - hDiff;

    // Require minimum saturation + luminance so dark jackets or skin aren't keyed out
    float chromaMask = (1.0 - smoothstep(u_similarity * 0.45, u_similarity * 0.45 + max(0.01, u_smoothness), hDiff))
                     * smoothstep(0.18, 0.38, sat)
                     * smoothstep(0.08, 0.22, maxC);

    float outA = clamp(a * (1.0 - chromaMask), 0.0, 1.0);

    // Green spill suppression on semi-transparent edges
    if (u_spill > 0.001 && u_hueTarget > 0.2 && u_hueTarget < 0.48) {
        float rbMax = max(rgb.r, rgb.b);
        if (rgb.g > rbMax) {
            float lumBefore = dot(rgb, float3(0.2126, 0.7152, 0.0722));
            rgb.g = mix(rgb.g, rbMax, clamp(u_spill, 0.0, 1.0));
            float lumAfter = dot(rgb, float3(0.2126, 0.7152, 0.0722));
            rgb += float3((lumBefore - lumAfter) * 0.35);
        }
    }

    rgb = clamp(rgb, 0.0, 1.0);
    return half4(half3(rgb * outA), half(outA));
}
";

    public const string ClarityDehazeSksl = @"
uniform shader u_image;
uniform float u_clarity;
uniform float u_dehaze;

half4 main(float2 coord) {
    half4 center = u_image.eval(coord);
    float3 blur = (
        float3(u_image.eval(coord + float2(-2.5, 0.0)).rgb) +
        float3(u_image.eval(coord + float2( 2.5, 0.0)).rgb) +
        float3(u_image.eval(coord + float2(0.0, -2.5)).rgb) +
        float3(u_image.eval(coord + float2(0.0,  2.5)).rgb)
    ) * 0.25;

    float3 rgb = float3(center.rgb);
    // Midtone local contrast boost
    float lum = dot(rgb, float3(0.2126, 0.7152, 0.0722));
    float midWeight = 1.0 - abs(lum - 0.5) * 1.6;
    rgb += (rgb - blur) * u_clarity * clamp(midWeight, 0.2, 1.0);

    // Dehaze: remove atmospheric veil & deepen contrast
    float minChan = min(rgb.r, min(rgb.g, rgb.b));
    rgb = (rgb - minChan * u_dehaze * 0.32) / max(0.35, 1.0 - u_dehaze * 0.28);
    return half4(half3(clamp(rgb, 0.0, 1.0)), center.a);
}
";

    public const string PortraitGlowSksl = @"
uniform shader u_image;
uniform float u_smooth;
uniform float u_glow;

half4 main(float2 coord) {
    half4 center = u_image.eval(coord);
    float3 acc = float3(0.0);
    float wSum = 0.0;
    for (int ix = -1; ix <= 1; ix++) {
        for (int iy = -1; iy <= 1; iy++) {
            float3 s = float3(u_image.eval(coord + float2(float(ix), float(iy)) * 2.2).rgb);
            float diff = length(s - float3(center.rgb));
            float w = exp(-diff * 12.0);
            acc += s * w;
            wSum += w;
        }
    }
    float3 smoothed = acc / max(0.001, wSum);
    float3 rgb = mix(float3(center.rgb), smoothed, clamp(u_smooth, 0.0, 1.0));
    float lum = dot(rgb, float3(0.2126, 0.7152, 0.0722));
    rgb += rgb * smoothstep(0.45, 0.95, lum) * u_glow * 0.45;
    return half4(half3(clamp(rgb, 0.0, 1.0)), center.a);
}
";

    public const string LightLeakSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_intensity;
uniform float u_warmth;
uniform float u_time;

half4 main(float2 coord) {
    half4 src = u_image.eval(coord);
    float2 uv = coord / max(u_resolution, float2(1.0));
    float2 origin = float2(0.15 + 0.12 * sin(u_time * 0.8), 0.25 + 0.1 * cos(u_time * 0.6));
    float d1 = exp(-length((uv - origin) * float2(0.9, 1.4)) * 2.6);
    float d2 = exp(-length((uv - float2(0.88, 0.75)) * float2(1.2, 0.9)) * 3.2);
    float3 leak1 = mix(float3(1.0, 0.35, 0.15), float3(1.0, 0.68, 0.25), u_warmth) * d1;
    float3 leak2 = float3(0.95, 0.22, 0.55) * d2 * 0.75;
    float3 outRgb = clamp(float3(src.rgb) + (leak1 + leak2) * u_intensity, 0.0, 1.0);
    return half4(half3(outRgb), src.a);
}
";

    public const string RadialZoomBlurSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_strength;

half4 main(float2 coord) {
    float2 center = u_resolution * 0.5;
    float2 dir = coord - center;
    half4 acc = half4(0.0);
    float s = clamp(u_strength, 0.0, 1.0) * 0.16;
    for (int i = 0; i < 6; i++) {
        float scale = 1.0 - float(i) * s * 0.2;
        acc += u_image.eval(center + dir * scale);
    }
    return acc / 6.0;
}
";

    public const string TransitionSksl = @"
uniform shader u_from;
uniform shader u_to;
uniform float2 u_resolution;
uniform float u_progress;
uniform float u_mode;

// 1=CrossDissolve, 2=DipToBlack, 3=DipToWhite, 4=WipeLeft, 5=WipeRight, 6=WipeUp, 7=WipeDown,
// 8=ZoomIn, 9=ZoomOut, 10=SpinBlur, 11=SlideLeft, 12=SlideRight, 13=GlitchCut, 14=LightLeakFlash, 15=IrisCircle, 16=LumaFade
half4 main(float2 coord) {
    float t = clamp(u_progress, 0.0, 1.0);
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    half4 a = u_from.eval(coord);
    half4 b = u_to.eval(coord);

    if (u_mode < 1.5) {
        return mix(a, b, half(t));
    } else if (u_mode < 2.5) {
        return t < 0.5 ? a * half(1.0 - t * 2.0) : b * half((t - 0.5) * 2.0);
    } else if (u_mode < 3.5) {
        half3 wCol = half3(1.0, 1.0, 1.0);
        float flash = 1.0 - abs(t - 0.5) * 2.0;
        half4 base = t < 0.5 ? a : b;
        return half4(mix(base.rgb, wCol, half(flash)), max(a.a, b.a));
    } else if (u_mode < 4.5) {
        float m = 1.0 - smoothstep(t - 0.02, t + 0.02, uv.x);
        return mix(a, b, half(m));
    } else if (u_mode < 5.5) {
        float m = smoothstep(1.0 - t - 0.02, 1.0 - t + 0.02, uv.x);
        return mix(a, b, half(m));
    } else if (u_mode < 6.5) {
        float m = 1.0 - smoothstep(t - 0.02, t + 0.02, uv.y);
        return mix(a, b, half(m));
    } else if (u_mode < 7.5) {
        float m = smoothstep(1.0 - t - 0.02, 1.0 - t + 0.02, uv.y);
        return mix(a, b, half(m));
    } else if (u_mode < 8.5) {
        float2 c = res * 0.5;
        half4 zb = u_to.eval(c + (coord - c) / (0.65 + 0.35 * t));
        half4 za = u_from.eval(c + (coord - c) * (1.0 - 0.35 * t));
        return mix(za, zb, half(t));
    } else if (u_mode < 9.5) {
        float2 c = res * 0.5;
        half4 zb = u_to.eval(c + (coord - c) * (1.45 - 0.45 * t));
        return mix(a, zb, half(t));
    } else if (u_mode < 10.5) {
        float2 c = res * 0.5;
        float ang = (1.0 - t) * 1.4;
        float ca = cos(ang); float sa = sin(ang);
        float2 d = coord - c;
        float2 rot = c + float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca);
        return mix(a, u_to.eval(rot), half(t));
    } else if (u_mode < 11.5) {
        float shift = t * res.x;
        return coord.x > res.x - shift
            ? u_to.eval(float2(coord.x - (res.x - shift), coord.y))
            : u_from.eval(float2(coord.x + shift, coord.y));
    } else if (u_mode < 12.5) {
        float shift = t * res.x;
        return coord.x < shift
            ? u_to.eval(float2(coord.x + (res.x - shift), coord.y))
            : u_from.eval(float2(coord.x - shift, coord.y));
    } else if (u_mode < 13.5) {
        float band = floor(uv.y * 16.0);
        float off = sin(band * 19.3 + t * 25.0) * 35.0 * (1.0 - abs(t - 0.5) * 2.0);
        half4 gb = half4(u_to.eval(coord + float2(off + 8.0, 0.0)).r, b.g, u_to.eval(coord + float2(off - 8.0, 0.0)).b, b.a);
        return mix(a, gb, half(t));
    } else if (u_mode < 14.5) {
        float flash = exp(-pow((t - 0.5) * 4.0, 2.0));
        half4 base = mix(a, b, half(t));
        half3 warm = half3(1.0, 0.72, 0.32) * half(flash * 0.9);
        return half4(clamp(base.rgb + warm, half3(0.0), half3(1.0)), max(a.a, b.a));
    } else if (u_mode < 15.5) {
        float dist = length((uv - 0.5) * float2(res.x / res.y, 1.0));
        float rad = t * 1.1;
        float m = 1.0 - smoothstep(rad - 0.03, rad + 0.03, dist);
        return mix(a, b, half(m));
    } else {
        float lum = dot(float3(b.rgb), float3(0.2126, 0.7152, 0.0722));
        float m = smoothstep(1.0 - t - 0.15, 1.0 - t + 0.15, lum);
        return mix(a, b, half(m));
    }
}
";

    public const string VhsRetroTapeSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_scanlines;
uniform float u_bleed;
uniform float u_noise;
uniform float u_time;

float hash12(float2 p) {
    float3 p3 = fract(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float jitter = (hash12(float2(floor(uv.y * 120.0), floor(u_time * 24.0))) - 0.5) * 0.008 * u_noise;
    float2 u = clamp(uv + float2(jitter, 0.0), float2(0.0), float2(1.0));
    float shift = u_bleed * 0.008;
    half r = u_image.eval(clamp(u + float2(shift, 0.0), float2(0.0), float2(1.0)) * res).r;
    half g = u_image.eval(u * res).g;
    half b = u_image.eval(clamp(u - float2(shift, 0.0), float2(0.0), float2(1.0)) * res).b;
    half3 col = half3(r, g, b);
    float scan = 1.0 - u_scanlines * (0.25 + 0.25 * sin(coord.y * 1.8));
    float grain = (hash12(coord + float2(u_time * 61.0)) - 0.5) * u_noise * 0.22;
    col = clamp(col * half(scan) + half3(grain), half3(0.0), half3(1.0));
    return half4(col, half(1.0));
}
";

    public const string AnamorphicFlareSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_threshold;
uniform float u_intensity;
uniform float u_warmth;

half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 baseCol = u_image.eval(coord);
    float streak = 0.0;
    for (int i = -6; i <= 6; i++) {
        float2 p = clamp(coord + float2(float(i) * 14.0, 0.0), float2(0.0), res);
        half3 s = u_image.eval(p).rgb;
        float l = dot(float3(s), float3(0.2126, 0.7152, 0.0722));
        float w = 1.0 - abs(float(i)) / 7.0;
        streak += max(0.0, l - u_threshold) * w;
    }
    streak = streak / 4.5 * u_intensity;
    half3 tint = mix(half3(0.2, 0.78, 1.0), half3(1.0, 0.68, 0.28), half(clamp(u_warmth, 0.0, 1.0)));
    return half4(clamp(baseCol.rgb + tint * half(streak), half3(0.0), half3(1.0)), baseCol.a);
}
";

    public const string CinematicLetterboxSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_barHeight;

half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float ny = coord.y / res.y;
    float bar = clamp(u_barHeight, 0.0, 0.35);
    if (ny < bar || ny > 1.0 - bar) {
        return half4(half3(0.0), half(1.0));
    }
    return u_image.eval(coord);
}
";

    public const string DirectionalMotionBlurSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_angle;
uniform float u_strength;

half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 dir = float2(cos(u_angle), sin(u_angle)) * u_strength;
    half4 acc = half4(0.0);
    for (int i = -4; i <= 4; i++) {
        float t = float(i) / 4.0;
        float2 p = clamp(coord + dir * t, float2(0.0), res);
        acc += u_image.eval(p);
    }
    return acc / half(9.0);
}
";

    public const string MirrorSymmetrySksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_mode;

half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    if (u_mode < 0.5) {
        uv.x = uv.x > 0.5 ? 1.0 - uv.x : uv.x;
    } else if (u_mode < 1.5) {
        uv.y = uv.y > 0.5 ? 1.0 - uv.y : uv.y;
    } else {
        uv.x = uv.x > 0.5 ? 1.0 - uv.x : uv.x;
        uv.y = uv.y > 0.5 ? 1.0 - uv.y : uv.y;
    }
    return u_image.eval(clamp(uv, float2(0.0), float2(1.0)) * res);
}
";

    public const string SplitToningProSksl = @"
uniform shader u_image;
uniform float u_shadowHue;
uniform float u_highlightHue;
uniform float u_strength;

float3 hueRgb(float h) {
    float3 p = abs(fract(float3(h) + float3(0.0, 2.0/3.0, 1.0/3.0)) * 6.0 - 3.0);
    return clamp(p - 1.0, 0.0, 1.0);
}

half4 main(float2 coord) {
    half4 c = u_image.eval(coord);
    float l = dot(float3(c.rgb), float3(0.2126, 0.7152, 0.0722));
    float3 sh = hueRgb(u_shadowHue);
    float3 hi = hueRgb(u_highlightHue);
    float3 tone = mix(sh, hi, smoothstep(0.2, 0.8, l));
    float3 res = mix(float3(c.rgb), float3(c.rgb) * (0.55 + tone * 0.9), clamp(u_strength, 0.0, 1.0));
    return half4(half3(clamp(res, 0.0, 1.0)), c.a);
}
";

    public const string ProLookFinishingSksl = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_time;

// Grain Editor (size, roughness, shadows/mids/highlights response, chroma vs mono)
uniform float u_grainAmount;
uniform float u_grainSize;
uniform float u_grainRough;
uniform float3 u_grainWeights;
uniform float u_grainChroma;

// Optics & Finishing
uniform float u_halationAmt;
uniform float u_halationThresh;
uniform float3 u_halationTint;
uniform float u_bloomAmt;
uniform float u_bloomThresh;
uniform float u_chromaAb;
uniform float u_clarity;
uniform float u_dehaze;
uniform float u_blackFade;

// Vignette (color + roundness)
uniform float u_vigAmt;
uniform float u_vigFeather;
uniform float u_vigRound;
uniform float3 u_vigColor;

// Split Toning (color wheel shadows + highlights + balance)
uniform float3 u_splitShadowCol;
uniform float3 u_splitHighCol;
uniform float u_splitShadowStr;
uniform float u_splitHighStr;
uniform float u_splitBal;

// 3x3 Channel Mixer
uniform float3 u_chR;
uniform float3 u_chG;
uniform float3 u_chB;

float hash12(float2 p) {
    float3 p3 = fract(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 centerOffset = uv - float2(0.5);

    // 1. Chromatic Aberration
    half4 src = u_image.eval(coord);
    float3 col = float3(src.rgb);
    if (u_chromaAb > 0.001) {
        float2 shift = centerOffset * u_chromaAb * 10.0;
        float r = u_image.eval(clamp(coord + shift, float2(0.0), res)).r;
        float b = u_image.eval(clamp(coord - shift, float2(0.0), res)).b;
        col = float3(r, col.g, b);
    }

    // 2. Local 5-tap blur sample (reused for Clarity, Halation & Bloom — GPU efficient!)
    if (abs(u_clarity) > 0.001 || u_halationAmt > 0.001 || u_bloomAmt > 0.001) {
        float rPx = max(2.0, min(res.x, res.y) * 0.006);
        float3 b1 = float3(u_image.eval(clamp(coord + float2(rPx, 0.0), float2(0.0), res)).rgb);
        float3 b2 = float3(u_image.eval(clamp(coord - float2(rPx, 0.0), float2(0.0), res)).rgb);
        float3 b3 = float3(u_image.eval(clamp(coord + float2(0.0, rPx), float2(0.0), res)).rgb);
        float3 b4 = float3(u_image.eval(clamp(coord - float2(0.0, rPx), float2(0.0), res)).rgb);
        float3 localBlur = (b1 + b2 + b3 + b4) * 0.25;

        if (abs(u_clarity) > 0.001) {
            float luma = dot(col, float3(0.2126, 0.7152, 0.0722));
            float midWeight = 4.0 * luma * (1.0 - luma);
            col += (col - localBlur) * u_clarity * 0.85 * midWeight;
        }
        if (u_halationAmt > 0.001) {
            float bl = dot(localBlur, float3(0.2126, 0.7152, 0.0722));
            float mask = smoothstep(u_halationThresh, min(0.999, u_halationThresh + 0.22), bl);
            col += u_halationTint * mask * u_halationAmt * 0.55;
        }
        if (u_bloomAmt > 0.001) {
            float bl = dot(localBlur, float3(0.2126, 0.7152, 0.0722));
            float mask = smoothstep(u_bloomThresh, min(0.999, u_bloomThresh + 0.24), bl);
            col += localBlur * mask * u_bloomAmt * 0.65;
        }
    }

    // 3. Dehaze (dark-channel atmospheric clarity)
    if (abs(u_dehaze) > 0.001) {
        float minC = min(col.r, min(col.g, col.b));
        col = (col - minC * u_dehaze * 0.32) / max(0.35, 1.0 - u_dehaze * 0.32);
    }

    // 4. 3x3 Channel Mixer
    col = float3(dot(col, u_chR), dot(col, u_chG), dot(col, u_chB));
    col = clamp(col, 0.0, 1.0);

    // 5. Split Toning (Shadows & Highlights Color Wheel)
    if (u_splitShadowStr > 0.001 || u_splitHighStr > 0.001) {
        float l = dot(col, float3(0.2126, 0.7152, 0.0722));
        float pivot = clamp(0.5 + u_splitBal * 0.35, 0.1, 0.9);
        float shMask = 1.0 - smoothstep(0.0, pivot, l);
        float hiMask = smoothstep(pivot, 1.0, l);
        col = mix(col, mix(col, u_splitShadowCol, 0.55), shMask * u_splitShadowStr);
        col = mix(col, mix(col, u_splitHighCol, 0.55), hiMask * u_splitHighStr);
    }

    // 6. Black Fade / Film Matte Lift
    if (u_blackFade > 0.001) {
        col = col * (1.0 - u_blackFade) + float3(u_blackFade);
    }

    // 7. Advanced Film Grain (Size, Roughness, Shadow/Mid/Highlight Response, Chroma/Mono)
    if (u_grainAmount > 0.001) {
        float cell = max(0.5, u_grainSize);
        float2 gCoord = floor(coord / cell) + float2(u_time * 17.3, u_time * 31.7);
        float n1 = hash12(gCoord) - 0.5;
        float n2 = hash12(gCoord * 1.73 + float2(11.4, 7.2)) - 0.5;
        float monoN = mix((n1 + n2) * 0.7, n1 * 1.25, u_grainRough);
        float3 chromaN = float3(hash12(gCoord + float2(1.0, 0.0)) - 0.5, monoN, hash12(gCoord + float2(0.0, 3.0)) - 0.5);
        float3 grain = mix(float3(monoN), chromaN, u_grainChroma);

        float l = dot(col, float3(0.2126, 0.7152, 0.0722));
        float shW = (1.0 - smoothstep(0.0, 0.45, l)) * u_grainWeights.x;
        float mdW = (4.0 * l * (1.0 - l)) * u_grainWeights.y;
        float hiW = smoothstep(0.55, 1.0, l) * u_grainWeights.z;
        float toneResp = clamp(shW + mdW + hiW, 0.15, 2.0);
        col += grain * u_grainAmount * 0.24 * toneResp;
    }

    // 8. Colored Vignette (Roundness + Custom Color)
    if (u_vigAmt > 0.001) {
        float2 d = centerOffset * float2(mix(1.0, res.x / max(1.0, res.y), u_vigRound), 1.0);
        float dist = length(d) * 1.414;
        float edge = smoothstep(max(0.1, 1.0 - u_vigFeather), 1.15, dist);
        col = mix(col, u_vigColor, clamp(edge * u_vigAmt, 0.0, 1.0));
    }

    return half4(half3(clamp(col, 0.0, 1.0)), src.a);
}
";
}
