using System.Collections.Concurrent;
using OpenCraft.Core.Effects;
using SkiaSharp;

namespace OpenCraft.Rendering.Shaders;

/// <summary>
/// 38 extended GPU SkSL effects (total 61 GPU video/photo effects with SkslShaders) covering Flous, Rétro/VHS/Film,
/// Glitch/Distorsion, Lumière/Glow, Stylisation & Vision (Thermal, Night, X-Ray).
/// </summary>
public static class ExtendedEffectShaders
{
    private static readonly ConcurrentDictionary<EffectType, SKRuntimeEffect> Cache = new();

    private const string Header = @"
uniform shader u_image;
uniform float2 u_resolution;
uniform float u_p1;
uniform float u_p2;
uniform float u_time;

half4 sampleUv(float2 uv) {
    return u_image.eval(clamp(uv, float2(0.0), float2(1.0)) * max(u_resolution, float2(1.0)));
}

float hash21(float2 p) {
    p = fract(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float lumaOf(half3 c) {
    return dot(float3(c), float3(0.2126, 0.7152, 0.0722));
}
";

    public static bool Handles(EffectType type) => GetBody(type) != null;

    public static SKImage? TryApplyEffect(SKImage input, EffectNode fx, double timeSeconds)
    {
        string? body = GetBody(fx.Type);
        if (body == null) return null;

        int w = input.Width;
        int h = input.Height;

        var effect = Cache.GetOrAdd(fx.Type, t =>
        {
            string full = Header + (GetBody(t) ?? "");
            var compiled = SKRuntimeEffect.CreateShader(full, out string? err);
            if (compiled == null)
                throw new InvalidOperationException($"SkSL extended effect '{t}' failed: {err}");
            return compiled;
        });

        float p1 = GetPrimaryParam(fx, timeSeconds);
        float p2 = GetSecondaryParam(fx, timeSeconds);

        using var imgShader = input.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
        var children = new SKRuntimeEffectChildren(effect);
        children["u_image"] = imgShader;

        var uniforms = new SKRuntimeEffectUniforms(effect);
        uniforms["u_resolution"] = new[] { (float)w, (float)h };
        uniforms["u_p1"] = p1;
        uniforms["u_p2"] = p2;
        uniforms["u_time"] = (float)timeSeconds;

        using var shader = effect.ToShader(uniforms, children);
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        using var paint = new SKPaint { Shader = shader };
        surface.Canvas.DrawRect(0, 0, w, h, paint);
        return surface.Snapshot();
    }

    private static float GetPrimaryParam(EffectNode fx, double t)
    {
        if (fx.Parameters.ContainsKey("intensity")) return fx.GetEvaluatedParam("intensity", t);
        if (fx.Parameters.ContainsKey("amount")) return fx.GetEvaluatedParam("amount", t);
        if (fx.Parameters.ContainsKey("levels")) return fx.GetEvaluatedParam("levels", t);
        if (fx.Parameters.ContainsKey("threshold")) return fx.GetEvaluatedParam("threshold", t);
        if (fx.Parameters.ContainsKey("segments")) return fx.GetEvaluatedParam("segments", t);
        if (fx.Parameters.ContainsKey("size")) return fx.GetEvaluatedParam("size", t);
        return fx.Parameters.Count > 0 ? fx.GetEvaluatedParam(fx.Parameters.Keys.First(), t) : 0.6f;
    }

    private static float GetSecondaryParam(EffectNode fx, double t)
    {
        if (fx.Parameters.ContainsKey("frequency")) return fx.GetEvaluatedParam("frequency", t);
        if (fx.Parameters.ContainsKey("size")) return fx.GetEvaluatedParam("size", t);
        if (fx.Parameters.ContainsKey("intensity")) return fx.GetEvaluatedParam("intensity", t);
        return fx.Parameters.Count > 1 ? fx.GetEvaluatedParam(fx.Parameters.Keys.Skip(1).First(), t) : 1.0f;
    }

    private static string? GetBody(EffectType t) => t switch
    {
        EffectType.LensBokeh => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float r = clamp(u_p1, 0.0, 1.0) * 14.0 / res.x;
    half4 acc = half4(0.0);
    float wsum = 0.0;
    for (int i = 0; i < 8; i++) {
        float ang = float(i) * 0.785398;
        half4 s = sampleUv(uv + float2(cos(ang), sin(ang)) * r);
        float w = 1.0 + pow(lumaOf(s.rgb), 3.0) * 2.5;
        acc += s * half(w);
        wsum += w;
    }
    return acc / half(max(wsum, 0.001));
}",
        EffectType.BoxBlur => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 stepUv = (clamp(u_p1, 0.0, 1.0) * 10.0) / res;
    half4 acc = half4(0.0);
    for (int y = -1; y <= 1; y++) {
        for (int x = -1; x <= 1; x++) {
            acc += sampleUv(uv + float2(float(x), float(y)) * stepUv);
        }
    }
    return acc / half(9.0);
}",
        EffectType.SpinBlur => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 d = uv - 0.5;
    float str = clamp(u_p1, 0.0, 1.0) * 0.16;
    half4 acc = half4(0.0);
    for (int i = -3; i <= 3; i++) {
        float a = float(i) * str / 3.0;
        float ca = cos(a); float sa = sin(a);
        float2 ruv = float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca) + 0.5;
        acc += sampleUv(ruv);
    }
    return acc / half(7.0);
}",
        EffectType.VhsTapeII => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float amt = clamp(u_p1, 0.0, 1.0);
    float band = smoothstep(0.92, 1.0, sin(uv.y * 9.0 - u_time * 3.5));
    float jitter = (hash21(float2(floor(uv.y * 120.0), floor(u_time * 24.0))) - 0.5) * 0.025 * amt * (0.3 + band * 2.5);
    float2 j = float2(jitter, 0.0);
    half r = sampleUv(uv + j + float2(0.008 * amt, 0.0)).r;
    half4 g = sampleUv(uv + j);
    half b = sampleUv(uv + j - float2(0.008 * amt, 0.0)).b;
    float scan = 1.0 - 0.14 * amt * step(0.5, fract(coord.y * 0.5));
    float snow = (hash21(coord + u_time * 60.0) - 0.5) * 0.16 * amt;
    return half4(clamp(half3(r, g.g, b) * half(scan) + half3(snow), half3(0.0), half3(1.0)), g.a);
}",
        EffectType.BadTv => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float amt = clamp(u_p1, 0.0, 1.0);
    float wave = sin(uv.y * 35.0 + u_time * 18.0) * 0.015 * amt;
    float roll = fract(uv.y + u_time * 0.12 * amt);
    float2 ruv = float2(uv.x + wave, mix(uv.y, roll, amt * 0.18));
    half4 c = sampleUv(ruv);
    float staticNoise = hash21(float2(coord.x, coord.y + u_time * 100.0));
    float tear = step(0.94, hash21(float2(floor(uv.y * 28.0), floor(u_time * 15.0))));
    half3 col = mix(c.rgb, half3(staticNoise), half(amt * (0.18 + tear * 0.65)));
    return half4(col, c.a);
}",
        EffectType.CrtScanlines => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float amt = clamp(u_p1, 0.0, 1.0);
    float2 dc = (uv - 0.5) * 2.0;
    float2 curv = uv + dc * dot(dc, dc) * 0.04 * amt;
    half4 c = sampleUv(curv);
    float scan = 1.0 - (0.35 * amt) * (0.5 + 0.5 * sin(coord.y * 3.14159));
    float mask = 0.94 + 0.06 * sin(coord.x * 2.0);
    return half4(c.rgb * half(scan * mask), c.a);
}",
        EffectType.RecFrameOverlay => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    half4 c = sampleUv(uv);
    float b = 0.06;
    float t = 0.004;
    float len = 0.07;
    float corner = 0.0;
    float2 m = min(uv, 1.0 - uv);
    if ((m.x > b && m.x < b + len && abs(m.y - b) < t) || (m.y > b && m.y < b + len && abs(m.x - b) < t))
        corner = 1.0;
    float recDot = 1.0 - smoothstep(0.011, 0.014, length((uv - float2(0.11, 0.11)) * float2(res.x / res.y, 1.0)));
    float blink = step(0.0, sin(u_time * 5.0));
    half3 col = mix(c.rgb, half3(0.95, 0.97, 1.0), half(corner * clamp(u_p1, 0.2, 1.0)));
    col = mix(col, half3(1.0, 0.14, 0.22), half(recDot * blink));
    return half4(col, c.a);
}",
        EffectType.FilmGrain8mm => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float amt = clamp(u_p1, 0.0, 1.0);
    float g = (hash21(floor(coord / max(1.0, u_p2)) + fract(u_time * 24.0) * 100.0) - 0.5) * 0.36 * amt;
    half3 warm = c.rgb * half3(1.04, 0.99, 0.91) + half3(g);
    return half4(clamp(warm, half3(0.0), half3(1.0)), c.a);
}",
        EffectType.FilmGrain16mm => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float amt = clamp(u_p1, 0.0, 1.0);
    float g = (hash21(floor(coord / max(1.0, u_p2 * 0.8)) + fract(u_time * 24.0) * 100.0) - 0.5) * 0.25 * amt;
    return half4(clamp(c.rgb + half3(g), half3(0.0), half3(1.0)), c.a);
}",
        EffectType.DustAndScratches => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    half4 c = sampleUv(uv);
    float amt = clamp(u_p1, 0.0, 1.0);
    float ft = floor(u_time * 16.0);
    float scratchX = hash21(float2(ft, 1.7));
    float scratch = smoothstep(0.0022, 0.0, abs(uv.x - scratchX)) * 0.65;
    float speck = step(0.9988 - 0.002 * amt, hash21(floor(uv * 160.0) + ft));
    half3 col = clamp(c.rgb + half3(scratch + speck) * half(amt), half3(0.0), half3(1.0));
    return half4(col, c.a);
}",
        EffectType.FilmBurn => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    half4 c = sampleUv(uv);
    float amt = clamp(u_p1, 0.0, 1.0);
    float blob = exp(-pow(length(uv - float2(0.85, 0.25)) * 2.2, 2.0)) + 0.7 * exp(-pow(length(uv - float2(0.15, 0.8)) * 2.5, 2.0));
    half3 fire = half3(1.0, 0.42, 0.08) * half(blob * amt * 1.15);
    return half4(clamp(c.rgb + fire, half3(0.0), half3(1.0)), c.a);
}",
        EffectType.SepiaTone => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float y = lumaOf(c.rgb);
    half3 sep = clamp(half3(y * 1.12 + 0.04, y * 0.94 + 0.02, y * 0.72), half3(0.0), half3(1.0));
    return half4(mix(c.rgb, sep, half(clamp(u_p1, 0.0, 1.0))), c.a);
}",
        EffectType.Super8Vintage => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float amt = clamp(u_p1, 0.0, 1.0);
    half4 c = sampleUv(uv);
    float d = length((uv - 0.5) * float2(1.2, 1.0));
    float vig = 1.0 - smoothstep(0.42, 0.82, d) * 0.75 * amt;
    float grain = (hash21(floor(coord * 0.5) + floor(u_time * 18.0)) - 0.5) * 0.22 * amt;
    half3 col = c.rgb * half3(1.08, 0.98, 0.85) * half(vig) + half3(grain);
    return half4(clamp(col, half3(0.0), half3(1.0)), c.a);
}",
        EffectType.FilmFlicker => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float f = 1.0 + (hash21(float2(floor(u_time * 24.0), 3.1)) - 0.5) * 0.35 * clamp(u_p1, 0.0, 1.0);
    return half4(clamp(c.rgb * half(f), half3(0.0), half3(1.0)), c.a);
}",
        EffectType.WaveWarp => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float amp = clamp(u_p1, 0.0, 1.0) * 0.05;
    float freq = max(1.0, u_p2);
    uv.x += sin(uv.y * freq * 3.14159 + u_time * 4.0) * amp;
    return sampleUv(uv);
}",
        EffectType.RippleWater => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 d = uv - 0.5;
    float r = length(d);
    float wave = sin(r * max(2.0, u_p2) * 3.14159 - u_time * 6.0) * 0.03 * clamp(u_p1, 0.0, 1.0);
    return sampleUv(uv + normalize(d + float2(0.0001)) * wave);
}",
        EffectType.TwirlSwirl => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 d = uv - 0.5;
    float r = length(d);
    float ang = u_p1 * 3.2 * exp(-r * 3.0);
    float ca = cos(ang); float sa = sin(ang);
    return sampleUv(float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca) + 0.5);
}",
        EffectType.BulgePinch => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 d = uv - 0.5;
    float r = length(d);
    float factor = pow(max(r, 0.0001) * 2.0, -u_p1 * 0.7);
    float2 buv = r < 0.5 ? 0.5 + d * mix(1.0, factor, 1.0 - r * 2.0) : uv;
    return sampleUv(buv);
}",
        EffectType.Kaleidoscope => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float seg = max(3.0, floor(u_p1));
    float2 d = uv - 0.5;
    float r = length(d);
    float a = atan(d.y, d.x);
    float slice = 6.2831853 / seg;
    a = abs(mod(a, slice) - slice * 0.5);
    float2 kuv = float2(cos(a), sin(a)) * r + 0.5;
    return mix(sampleUv(uv), sampleUv(kuv), half(clamp(u_p2, 0.0, 1.0)));
}",
        EffectType.Spherize => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 d = (uv - 0.5) * 2.0;
    float r2 = dot(d, d);
    float k = clamp(u_p1, 0.0, 1.0) * 0.55;
    float2 suv = r2 < 1.0 ? 0.5 + d * 0.5 * mix(1.0, sqrt(max(0.0, 1.0 - r2 * k)), 0.7) : uv;
    return sampleUv(suv);
}",
        EffectType.CameraJitter => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float amt = clamp(u_p1, 0.0, 1.0) * 0.025;
    float2 off = float2(hash21(float2(floor(u_time * 30.0), 1.0)) - 0.5, hash21(float2(floor(u_time * 30.0), 9.0)) - 0.5) * amt;
    return sampleUv(uv + off);
}",
        EffectType.SignalLoss => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float amt = clamp(u_p1, 0.0, 1.0);
    float row = floor(uv.y * 24.0);
    float drop = step(1.0 - amt * 0.55, hash21(float2(row, floor(u_time * 12.0))));
    half4 c = sampleUv(uv + float2(drop * 0.12, 0.0));
    half3 bar = half3(step(0.5, fract(uv.x * 7.0)), step(0.5, fract(uv.x * 3.5)), step(0.5, fract(uv.x * 1.75)));
    return half4(mix(c.rgb, bar, half(drop * 0.65)), c.a);
}",
        EffectType.DataMosh => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float amt = clamp(u_p1, 0.0, 1.0);
    float2 cell = floor(uv * float2(18.0, 12.0));
    float2 mv = (float2(hash21(cell + floor(u_time * 6.0)), hash21(cell + 17.3)) - 0.5) * 0.14 * amt;
    half4 a = sampleUv(uv + mv);
    half4 b = sampleUv(uv - mv * 0.5);
    return half4(a.r, b.g, a.b, a.a);
}",
        EffectType.EdgeGlow => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 px = 2.0 / res;
    half4 c = sampleUv(uv);
    float gx = lumaOf(sampleUv(uv + float2(px.x, 0.0)).rgb) - lumaOf(sampleUv(uv - float2(px.x, 0.0)).rgb);
    float gy = lumaOf(sampleUv(uv + float2(0.0, px.y)).rgb) - lumaOf(sampleUv(uv - float2(0.0, px.y)).rgb);
    float edge = clamp(sqrt(gx * gx + gy * gy) * 3.8, 0.0, 1.0);
    return half4(clamp(c.rgb + half3(edge) * half(clamp(u_p1, 0.0, 1.0) * 1.3), half3(0.0), half3(1.0)), c.a);
}",
        EffectType.NeonOutline => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 px = 2.0 / res;
    half4 c = sampleUv(uv);
    float gx = lumaOf(sampleUv(uv + float2(px.x, 0.0)).rgb) - lumaOf(sampleUv(uv - float2(px.x, 0.0)).rgb);
    float gy = lumaOf(sampleUv(uv + float2(0.0, px.y)).rgb) - lumaOf(sampleUv(uv - float2(0.0, px.y)).rgb);
    float edge = clamp(sqrt(gx * gx + gy * gy) * 5.0, 0.0, 1.0);
    half3 neon = mix(half3(1.0, 0.18, 0.35), half3(0.0, 0.88, 1.0), half(uv.x));
    half3 outCol = mix(c.rgb * half(0.28), neon, half(edge));
    return half4(mix(c.rgb, outCol, half(clamp(u_p1, 0.0, 1.0))), c.a);
}",
        EffectType.GodRays => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 lightPos = float2(0.5, 0.12);
    float2 delta = (uv - lightPos) * 0.08;
    half3 acc = half3(0.0);
    float2 cur = uv;
    for (int i = 0; i < 8; i++) {
        cur -= delta;
        half3 s = sampleUv(cur).rgb;
        float hi = smoothstep(0.65, 1.0, lumaOf(s));
        acc += s * half(hi);
    }
    half4 orig = sampleUv(uv);
    return half4(clamp(orig.rgb + (acc / half(8.0)) * half(clamp(u_p1, 0.0, 1.0) * 1.4), half3(0.0), half3(1.0)), orig.a);
}",
        EffectType.StrobeFlash => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float flash = step(0.65, fract(u_time * 6.0)) * clamp(u_p1, 0.0, 1.0) * 0.55;
    return half4(clamp(c.rgb + half3(flash), half3(0.0), half3(1.0)), c.a);
}",
        EffectType.ExposurePulse => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float gain = 1.0 + sin(u_time * 5.0) * 0.38 * clamp(u_p1, 0.0, 1.0);
    return half4(clamp(c.rgb * half(gain), half3(0.0), half3(1.0)), c.a);
}",
        EffectType.Posterize => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float lvl = max(2.0, floor(u_p1));
    half3 p = floor(c.rgb * half(lvl) + half(0.5)) / half(lvl);
    return half4(p, c.a);
}",
        EffectType.ThresholdBw => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float bw = step(clamp(u_p1, 0.05, 0.95), lumaOf(c.rgb));
    return half4(half3(bw), c.a);
}",
        EffectType.Solarize => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    half3 sol = abs(c.rgb - half3(0.5)) * half(2.0);
    return half4(mix(c.rgb, half3(1.0) - sol, half(clamp(u_p1, 0.0, 1.0))), c.a);
}",
        EffectType.Emboss => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 px = 2.0 / res;
    half3 a = sampleUv(uv - px).rgb;
    half3 b = sampleUv(uv + px).rgb;
    half3 emb = clamp(half3(0.5) + (b - a) * half(2.2), half3(0.0), half3(1.0));
    half4 orig = sampleUv(uv);
    return half4(mix(orig.rgb, emb, half(clamp(u_p1, 0.0, 1.0))), orig.a);
}",
        EffectType.OilPaint => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 px = (2.5 * clamp(u_p1, 0.1, 1.0)) / res;
    half3 acc = (sampleUv(uv).rgb + sampleUv(uv + px).rgb + sampleUv(uv - px).rgb + sampleUv(uv + float2(px.x, -px.y)).rgb + sampleUv(uv + float2(-px.x, px.y)).rgb) / half(5.0);
    half3 quant = floor(acc * half(9.0) + half(0.5)) / half(9.0);
    return half4(quant, sampleUv(uv).a);
}",
        EffectType.SketchCartoon => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 px = 1.8 / res;
    half4 c = sampleUv(uv);
    float gx = lumaOf(sampleUv(uv + float2(px.x, 0.0)).rgb) - lumaOf(sampleUv(uv - float2(px.x, 0.0)).rgb);
    float gy = lumaOf(sampleUv(uv + float2(0.0, px.y)).rgb) - lumaOf(sampleUv(uv - float2(0.0, px.y)).rgb);
    float ink = 1.0 - smoothstep(0.09, 0.25, sqrt(gx * gx + gy * gy));
    half3 toon = floor(c.rgb * half(6.0) + half(0.5)) / half(6.0) * half(ink);
    return half4(mix(c.rgb, toon, half(clamp(u_p1, 0.0, 1.0))), c.a);
}",
        EffectType.HalftoneDots => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float sz = max(2.0, u_p1);
    float2 cell = fract(coord / sz) - 0.5;
    float y = lumaOf(c.rgb);
    float dotMask = smoothstep(y * 0.55 + 0.05, y * 0.55 - 0.05, length(cell));
    half3 ht = mix(half3(0.08), c.rgb * half(1.2), half(dotMask));
    return half4(mix(c.rgb, clamp(ht, half3(0.0), half3(1.0)), half(clamp(u_p2, 0.0, 1.0))), c.a);
}",
        EffectType.ThermalVision => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float y = lumaOf(c.rgb);
    half3 th = y < 0.33 ? mix(half3(0.04, 0.0, 0.35), half3(0.75, 0.0, 0.65), half(y * 3.0))
             : y < 0.66 ? mix(half3(0.75, 0.0, 0.65), half3(1.0, 0.45, 0.0), half((y - 0.33) * 3.0))
             : mix(half3(1.0, 0.45, 0.0), half3(1.0, 1.0, 0.85), half((y - 0.66) * 3.0));
    return half4(mix(c.rgb, th, half(clamp(u_p1, 0.0, 1.0))), c.a);
}",
        EffectType.NightVision => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    half4 c = sampleUv(uv);
    float y = lumaOf(c.rgb);
    float noise = (hash21(coord + u_time * 40.0) - 0.5) * 0.16;
    float vig = 1.0 - smoothstep(0.35, 0.78, length(uv - 0.5));
    half3 nv = clamp(half3(0.08, 1.0, 0.28) * half((y * 1.45 + noise) * vig), half3(0.0), half3(1.0));
    return half4(mix(c.rgb, nv, half(clamp(u_p1, 0.0, 1.0))), c.a);
}",
        EffectType.XRayVision => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    half4 c = sampleUv(coord / res);
    float inv = 1.0 - lumaOf(c.rgb);
    half3 xr = half3(inv * 0.55, inv * 0.85, min(1.0, inv * 1.25));
    return half4(mix(c.rgb, xr, half(clamp(u_p1, 0.0, 1.0))), c.a);
}",
        _ => null
    };
}
