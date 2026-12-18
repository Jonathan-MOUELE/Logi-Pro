using System.Collections.Concurrent;
using OpenCraft.Core.Effects;
using SkiaSharp;

namespace OpenCraft.Rendering.Shaders;

public sealed record TransitionCatalogEntry(TransitionType Type, string DisplayName, string Category);
public sealed record CustomTransitionInfo(string Id, string DisplayName, string FilePath);

/// <summary>
/// 65 GPU transition shaders in SkSL (16 studio transitions + 49 ports of gl-transitions MIT) plus custom .sksl hot-loader.
/// </summary>
public static class GlTransitionsSksl
{
    private static readonly ConcurrentDictionary<TransitionType, SKRuntimeEffect> Cache = new();
    private static readonly ConcurrentDictionary<string, SKRuntimeEffect> CustomEffects = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<CustomTransitionInfo> CustomCatalogList = [];
    private static readonly object CustomLock = new();

    public static IReadOnlyList<CustomTransitionInfo> CustomCatalog
    {
        get { lock (CustomLock) return CustomCatalogList.ToList(); }
    }

    public static IReadOnlyList<TransitionCatalogEntry> Catalog { get; } =
    [
        new(TransitionType.None, "Aucune", "Basique"),
        new(TransitionType.CrossDissolve, "Fondu enchaîné", "Basique"),
        new(TransitionType.DipToBlack, "Fondu au noir", "Basique"),
        new(TransitionType.DipToWhite, "Flash blanc", "Lumière"),
        new(TransitionType.FadeGrayscale, "Fondu N&B", "Basique"),
        new(TransitionType.LumaFade, "Fondu Luminance", "Basique"),
        new(TransitionType.PushUp, "Poussée Haut", "Basique"),
        new(TransitionType.SlideLeft, "Glissement Gauche", "Basique"),
        new(TransitionType.SlideRight, "Glissement Droite", "Basique"),
        new(TransitionType.WipeLeft, "Balayage Gauche", "Basique"),
        new(TransitionType.WipeRight, "Balayage Droite", "Basique"),
        new(TransitionType.WipeUp, "Balayage Haut", "Basique"),
        new(TransitionType.WipeDown, "Balayage Bas", "Basique"),

        new(TransitionType.CrossZoom, "Cross Zoom", "Tendances"),
        new(TransitionType.DreamyZoom, "Dreamy Zoom", "Tendances"),
        new(TransitionType.LightLeakFlash, "Flash Lumière", "Tendances"),
        new(TransitionType.FilmBurn, "Brûlure Pellicule", "Tendances"),
        new(TransitionType.GlitchMemories, "Glitch Mémoires", "Tendances"),
        new(TransitionType.GlitchCut, "Coupure Glitch", "Tendances"),
        new(TransitionType.SpinBlur, "Rotation Cinétique", "Tendances"),
        new(TransitionType.DoomMelt, "Fonte Pixel", "Tendances"),

        new(TransitionType.ZoomIn, "Zoom Avant", "Caméra"),
        new(TransitionType.ZoomOut, "Zoom Arrière", "Caméra"),
        new(TransitionType.SimpleZoom, "Zoom Doux", "Caméra"),
        new(TransitionType.RotateScaleFade, "Rotation Échelle", "Caméra"),
        new(TransitionType.Doorway, "Ouverture Porte 3D", "Caméra"),
        new(TransitionType.Squeeze, "Compression", "Caméra"),
        new(TransitionType.DirectionalWarp, "Warp Directionnel", "Caméra"),
        new(TransitionType.Bounce, "Rebond", "Caméra"),

        new(TransitionType.Burn, "Brûlure Chaude", "Lumière"),
        new(TransitionType.ColourDistance, "Distance Couleur", "Lumière"),
        new(TransitionType.Dreamy, "Vague Onirique", "Lumière"),
        new(TransitionType.Radial, "Balayage Radial", "Lumière"),
        new(TransitionType.Angular, "Balayage Angulaire", "Lumière"),

        new(TransitionType.LinearBlur, "Flou Linéaire", "Flou"),
        new(TransitionType.StaticNoise, "Bruit TV", "Glitch"),
        new(TransitionType.Pixelize, "Pixellisation", "Glitch"),
        new(TransitionType.CrossHatch, "Hachures", "Glitch"),

        new(TransitionType.IrisCircle, "Ouverture Cercle", "Formes"),
        new(TransitionType.CircleCrop, "Cercle Rétréci", "Formes"),
        new(TransitionType.Heart, "Cœur", "Formes"),
        new(TransitionType.PolkaDots, "Points Polka", "Formes"),
        new(TransitionType.WindowSlice, "Lames Fenêtre", "Formes"),
        new(TransitionType.ZoomCircles, "Anneaux Zoom", "Formes"),

        new(TransitionType.Kaleidoscope, "Kaléidoscope", "Distorsion"),
        new(TransitionType.Ripple, "Onde Concentrique", "Distorsion"),
        new(TransitionType.Swirl, "Tourbillon", "Distorsion"),
        new(TransitionType.WaterDrop, "Goutte d'Eau", "Distorsion"),
        new(TransitionType.Morph, "Morphing Vecteur", "Distorsion"),
        new(TransitionType.Perlin, "Nuage Perlin", "Distorsion"),
        new(TransitionType.Wind, "Vent Balayant", "Distorsion"),
        new(TransitionType.BowTieHorizontal, "Nœud Papillon H", "Formes"),
        new(TransitionType.BowTieVertical, "Nœud Papillon V", "Formes"),
        new(TransitionType.ButterflyWave, "Onde Papillon", "Distorsion"),
        new(TransitionType.GridFlip, "Grille 3D Flip", "Caméra"),
        new(TransitionType.Hexagonalize, "Hexagones", "Formes"),
        new(TransitionType.InvertedPageCurl, "Page Tournée", "Caméra"),
        new(TransitionType.Mosaic, "Mosaïque Pavés", "Glitch"),
        new(TransitionType.MultiplyBlend, "Fusion Produit", "Lumière"),
        new(TransitionType.Pinwheel, "Moulin à Vent", "Formes"),
        new(TransitionType.PolarFunction, "Fleur Polaire", "Formes"),
        new(TransitionType.RandomSquares, "Carrés Aléatoires", "Formes"),
        new(TransitionType.SquaresWire, "Grille Élastique", "Formes"),
        new(TransitionType.StereoViewer, "Visionneuse Stéréo", "Caméra"),
        new(TransitionType.DirectionalEasing, "Glissement Fluide", "Caméra"),
        new(TransitionType.UndulatingBurnOut, "Onde Brûlante", "Lumière"),

        // V8 Extended Pro Transitions (+41 -> 106 GPU SkSL transitions)
        new(TransitionType.AdditiveDissolve, "Fondu Additif", "Lumière"),
        new(TransitionType.NonAdditiveDissolve, "Fondu Non-Additif", "Basique"),
        new(TransitionType.DipToColor, "Fondu Couleur", "Lumière"),
        new(TransitionType.FilmDissolve, "Fondu Pellicule", "Basique"),
        new(TransitionType.SmoothCut, "Coupe Douce", "Basique"),
        new(TransitionType.FlashWhite, "Flash Caméra Blanc", "Lumière"),
        new(TransitionType.FlashBlack, "Strobe Noir", "Lumière"),
        new(TransitionType.ExposureFlash, "Flash Exposition", "Lumière"),
        new(TransitionType.WhipPanLeft, "Filé Rapide Gauche", "Tendances"),
        new(TransitionType.WhipPanRight, "Filé Rapide Droite", "Tendances"),
        new(TransitionType.WhipPanUp, "Filé Rapide Haut", "Tendances"),
        new(TransitionType.WhipPanDown, "Filé Rapide Bas", "Tendances"),
        new(TransitionType.PushLeft, "Poussée Gauche", "Caméra"),
        new(TransitionType.PushRight, "Poussée Droite", "Caméra"),
        new(TransitionType.PushDown, "Poussée Bas", "Caméra"),
        new(TransitionType.SlideUp, "Glissement Haut", "Basique"),
        new(TransitionType.SlideDown, "Glissement Bas", "Basique"),
        new(TransitionType.PullIn, "Pull-In Caméra", "Caméra"),
        new(TransitionType.PullOut, "Pull-Out Caméra", "Caméra"),
        new(TransitionType.CrashZoom, "Crash Zoom Viral", "Tendances"),
        new(TransitionType.SpinClockwise, "Rotation Horaire", "Caméra"),
        new(TransitionType.SpinCounterClockwise, "Rotation Anti-Hor.", "Caméra"),
        new(TransitionType.ShakeCut, "Coupe Tremblement", "Tendances"),
        new(TransitionType.DropCut, "Chute Gravité", "Caméra"),
        new(TransitionType.RiseCut, "Montée Dynamique", "Caméra"),
        new(TransitionType.BarnDoors, "Portes de Grange", "Formes"),
        new(TransitionType.ClockWipe, "Balayage Horloge", "Formes"),
        new(TransitionType.VenetianBlinds, "Stores Vénitiens", "Formes"),
        new(TransitionType.Checkerboard, "Damier", "Formes"),
        new(TransitionType.ZigZag, "Zig-Zag", "Formes"),
        new(TransitionType.IrisBox, "Iris Carré", "Formes"),
        new(TransitionType.IrisDiamond, "Iris Losange", "Formes"),
        new(TransitionType.IrisStar, "Iris Étoile", "Formes"),
        new(TransitionType.SplitScreen, "Écran Scindé", "Formes"),
        new(TransitionType.PageTurn, "Page Tournée Pro", "Caméra"),
        new(TransitionType.RgbShiftCut, "Décalage RGB Cut", "Glitch"),
        new(TransitionType.CubeSpin3D, "Rotation Cube 3D", "Caméra"),
        new(TransitionType.Flip3D, "Retournement 3D", "Caméra"),
        new(TransitionType.Fold3D, "Pliage 3D", "Caméra"),
        new(TransitionType.InkBleed, "Tache d'Encre", "Distorsion"),
        new(TransitionType.BrushStroke, "Coup de Pinceau", "Distorsion"),
        new(TransitionType.PaperTear, "Déchirure Papier", "Tendances")
    ];

    public static SKRuntimeEffect? GetCustomEffect(string id) =>
        CustomEffects.TryGetValue(id, out var eff) ? eff : null;

    public static int LoadCustomTransitionsFromDirectory(string directory)
    {
        if (!Directory.Exists(directory)) return 0;
        int loaded = 0;
        lock (CustomLock)
        {
            CustomCatalogList.Clear();
            foreach (string file in Directory.EnumerateFiles(directory, "*.sksl", SearchOption.AllDirectories))
            {
                try
                {
                    string body = File.ReadAllText(file);
                    if (!body.Contains("main(")) continue;
                    string full = body.Contains("uniform shader u_from") ? body : Header + "\n" + body;
                    var effect = SKRuntimeEffect.CreateShader(full, out _);
                    if (effect == null) continue;
                    string id = "custom:" + Path.GetFileNameWithoutExtension(file);
                    string name = Path.GetFileNameWithoutExtension(file).Replace('_', ' ').Replace('-', ' ');
                    CustomEffects[id] = effect;
                    CustomCatalogList.Add(new CustomTransitionInfo(id, name, file));
                    loaded++;
                }
                catch { }
            }
        }
        return loaded;
    }

    public static void ExportStarterCustomShaders(string directory)
    {
        Directory.CreateDirectory(directory);
        string licensePath = Path.Combine(directory, "LICENSE-MIT.txt");
        if (!File.Exists(licensePath))
        {
            File.WriteAllText(licensePath,
                "OpenCraft Studio Transitions & gl-transitions ports (MIT License)\n" +
                "Custom .sksl shaders placed in this folder are auto-loaded at startup.\n" +
                "Uniforms available: uniform shader u_from; uniform shader u_to; uniform float2 u_resolution; uniform float u_progress;\n");
        }
        string samplePath = Path.Combine(directory, "cyan_prism_wipe.sksl");
        if (!File.Exists(samplePath))
        {
            File.WriteAllText(samplePath, @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float band = smoothstep(p - 0.12, p + 0.12, uv.x);
    half4 a = getFrom(uv + float2((1.0 - band) * 0.04, 0.0), res);
    half4 b = getTo(uv - float2(band * 0.04, 0.0), res);
    float edge = exp(-pow((uv.x - p) * 14.0, 2.0));
    half3 col = mix(b.rgb, a.rgb, half(band)) + half3(0.0, 0.78, 0.85) * half(edge * 0.45);
    return half4(clamp(col, half3(0.0), half3(1.0)), half(1.0));
}
".TrimStart());
        }
        string filmSamplePath = Path.Combine(directory, "anamorphic_flare_wipe.sksl");
        if (!File.Exists(filmSamplePath))
        {
            File.WriteAllText(filmSamplePath, @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float sweep = smoothstep(p - 0.15, p + 0.15, uv.x);
    float streak = exp(-abs(uv.x - p) * 18.0) * exp(-abs(uv.y - 0.5) * 4.5);
    half4 col = mix(getTo(uv, res), getFrom(uv, res), half(sweep));
    col.rgb += half3(0.25, 0.85, 1.0) * half(streak * 0.9);
    return half4(clamp(col.rgb, half3(0.0), half3(1.0)), half(1.0));
}
".TrimStart());
        }
    }

    public static SKRuntimeEffect GetEffect(TransitionType type)
    {
        if (type == TransitionType.None) type = TransitionType.CrossDissolve;
        return Cache.GetOrAdd(type, t =>
        {
            string body = GetTransitionBody(t);
            string full = Header + body;
            var effect = SKRuntimeEffect.CreateShader(full, out string? error);
            if (effect == null)
                throw new InvalidOperationException($"SkSL transition '{t}' failed: {error}");
            return effect;
        });
    }

    private const string Header = @"
uniform shader u_from;
uniform shader u_to;
uniform float2 u_resolution;
uniform float u_progress;

half4 getFrom(float2 uv, float2 res) {
    return u_from.eval(clamp(uv, float2(0.0), float2(1.0)) * res);
}

half4 getTo(float2 uv, float2 res) {
    return u_to.eval(clamp(uv, float2(0.0), float2(1.0)) * res);
}

float hash12(float2 p) {
    float3 p3 = fract(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

float noise2(float2 p) {
    float2 i = floor(p);
    float2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash12(i);
    float b = hash12(i + float2(1.0, 0.0));
    float c = hash12(i + float2(0.0, 1.0));
    float d = hash12(i + float2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}
";

    private static string GetTransitionBody(TransitionType t) => t switch
    {
        TransitionType.DipToBlack => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    return p < 0.5 ? getFrom(uv, res) * half(1.0 - p * 2.0) : getTo(uv, res) * half((p - 0.5) * 2.0);
}",
        TransitionType.DipToWhite => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float flash = 1.0 - abs(p - 0.5) * 2.0;
    half4 baseCol = p < 0.5 ? getFrom(uv, res) : getTo(uv, res);
    return half4(mix(baseCol.rgb, half3(1.0), half(flash)), max(baseCol.a, half(1.0)));
}",
        TransitionType.WipeLeft => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float m = 1.0 - smoothstep(u_progress - 0.02, u_progress + 0.02, uv.x);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.WipeRight => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float m = smoothstep(1.0 - u_progress - 0.02, 1.0 - u_progress + 0.02, uv.x);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.WipeUp => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float m = 1.0 - smoothstep(u_progress - 0.02, u_progress + 0.02, uv.y);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.WipeDown => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float m = smoothstep(1.0 - u_progress - 0.02, 1.0 - u_progress + 0.02, uv.y);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.ZoomIn => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half4 a = getFrom((uv - 0.5) * (1.0 - 0.38 * p) + 0.5, res);
    half4 b = getTo((uv - 0.5) / (0.62 + 0.38 * p) + 0.5, res);
    return mix(a, b, half(p));
}",
        TransitionType.ZoomOut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half4 a = getFrom(uv, res);
    half4 b = getTo((uv - 0.5) * (1.45 - 0.45 * p) + 0.5, res);
    return mix(a, b, half(p));
}",
        TransitionType.SpinBlur => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float ang = (1.0 - p) * 1.6;
    float ca = cos(ang); float sa = sin(ang);
    float2 d = uv - 0.5;
    float2 ruv = float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca) + 0.5;
    return mix(getFrom(uv, res), getTo(ruv, res), half(p));
}",
        TransitionType.SlideLeft => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    return uv.x > 1.0 - p ? getTo(uv - float2(1.0 - p, 0.0), res) : getFrom(uv + float2(p, 0.0), res);
}",
        TransitionType.SlideRight => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    return uv.x < p ? getTo(uv + float2(1.0 - p, 0.0), res) : getFrom(uv - float2(p, 0.0), res);
}",
        TransitionType.PushUp => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    return uv.y > 1.0 - p ? getTo(uv - float2(0.0, 1.0 - p), res) : getFrom(uv + float2(0.0, p), res);
}",
        TransitionType.GlitchCut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float band = floor(uv.y * 16.0);
    float off = sin(band * 19.3 + p * 25.0) * 0.04 * (1.0 - abs(p - 0.5) * 2.0);
    half4 a = getFrom(uv, res);
    half r = getTo(uv + float2(off + 0.012, 0.0), res).r;
    half4 g = getTo(uv + float2(off, 0.0), res);
    half b = getTo(uv + float2(off - 0.012, 0.0), res).b;
    return mix(a, half4(r, g.g, b, g.a), half(p));
}",
        TransitionType.LightLeakFlash => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float flash = exp(-pow((p - 0.5) * 4.0, 2.0));
    half4 baseCol = mix(getFrom(uv, res), getTo(uv, res), half(p));
    half3 warm = half3(1.0, 0.72, 0.32) * half(flash * 0.9);
    return half4(clamp(baseCol.rgb + warm, half3(0.0), half3(1.0)), max(baseCol.a, half(1.0)));
}",
        TransitionType.IrisCircle => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float dist = length((uv - 0.5) * float2(res.x / res.y, 1.0));
    float rad = u_progress * 1.15;
    float m = 1.0 - smoothstep(rad - 0.03, rad + 0.03, dist);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.LumaFade => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    half4 a = getFrom(uv, res);
    half4 b = getTo(uv, res);
    float lum = dot(float3(b.rgb), float3(0.2126, 0.7152, 0.0722));
    float m = smoothstep(1.0 - u_progress - 0.15, 1.0 - u_progress + 0.15, lum);
    return mix(a, b, half(m));
}",
        TransitionType.CrossZoom => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float strength = 0.35;
    float dissolve = 0.5 - abs(p - 0.5);
    float2 dir = float2(0.5) - uv;
    half4 acc = half4(0.0);
    for (int i = 0; i < 8; i++) {
        float pct = float(i) / 7.0;
        float2 tuv = uv + dir * (pct * strength * dissolve * 2.0);
        acc += mix(getFrom(tuv, res), getTo(tuv, res), half(p));
    }
    return acc / 8.0;
}",
        TransitionType.Dreamy => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float sh = sin(p * 3.14159) * 0.04;
    float2 off = float2(sin(uv.y * 12.0 + p * 6.0) * sh, cos(uv.x * 12.0 + p * 6.0) * sh);
    return mix(getFrom(uv + off, res), getTo(uv - off, res), half(p));
}",
        TransitionType.DreamyZoom => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float ang = sin(p * 3.14159) * 0.14;
    float ca = cos(ang); float sa = sin(ang);
    float2 d = (uv - 0.5) * (1.0 - sin(p * 3.14159) * 0.2);
    float2 zuv = float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca) + 0.5;
    return mix(getFrom(zuv, res), getTo(zuv, res), half(p));
}",
        TransitionType.Burn => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half3 a = getFrom(uv, res).rgb + half3(1.0, 0.45, 0.15) * half(p * 0.7);
    half3 b = getTo(uv, res).rgb + half3(1.0, 0.45, 0.15) * half((1.0 - p) * 0.7);
    return half4(clamp(mix(a, b, half(p)), half3(0.0), half3(1.0)), half(1.0));
}",
        TransitionType.ColourDistance => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half4 a = getFrom(uv, res);
    half4 b = getTo(uv, res);
    float m = smoothstep(0.0, 1.0, p * 2.0 + float(distance(a.rgb, b.rgb)) * 0.5 - 0.75);
    return mix(a, b, half(m));
}",
        TransitionType.Doorway => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float halfW = abs(uv.x - 0.5);
    if (halfW < p * 0.5) {
        float2 puv = (uv - 0.5) / max(0.35, 0.5 + p * 0.5) + 0.5;
        return getTo(puv, res);
    }
    float shift = (uv.x < 0.5 ? p : -p) * 0.5;
    return getFrom(float2(uv.x + shift, uv.y), res);
}",
        TransitionType.GlitchMemories => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float block = floor(uv.y * 10.0) * 0.1;
    float disp = (hash12(float2(block, floor(p * 12.0))) - 0.5) * 0.15 * sin(p * 3.14159);
    float2 ruv = uv + float2(disp, 0.0);
    half4 a = half4(getFrom(ruv + float2(0.015, 0.0), res).r, getFrom(ruv, res).g, getFrom(ruv - float2(0.015, 0.0), res).b, half(1.0));
    half4 b = half4(getTo(ruv + float2(0.015, 0.0), res).r, getTo(ruv, res).g, getTo(ruv - float2(0.015, 0.0), res).b, half(1.0));
    return mix(a, b, half(p));
}",
        TransitionType.Kaleidoscope => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float power = sin(p * 3.14159);
    float2 c = uv - 0.5;
    float r = length(c);
    float a = atan(c.y, c.x);
    float seg = 3.14159 / 3.0;
    a = mod(a, seg * 2.0);
    a = abs(a - seg);
    float2 kuv = mix(uv, 0.5 + float2(cos(a), sin(a)) * r, power * 0.85);
    return mix(getFrom(kuv, res), getTo(kuv, res), half(p));
}",
        TransitionType.LinearBlur => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float disp = 0.03 * sin(p * 3.14159);
    half4 accA = half4(0.0);
    half4 accB = half4(0.0);
    for (int i = -2; i <= 2; i++) {
        float2 off = float2(float(i) * disp, 0.0);
        accA += getFrom(uv + off, res);
        accB += getTo(uv + off, res);
    }
    return mix(accA / 5.0, accB / 5.0, half(p));
}",
        TransitionType.PolkaDots => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 cell = fract(uv * float2(16.0, 9.0)) - 0.5;
    float m = step(length(cell), p * 0.78);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.Radial => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 d = uv - 0.5;
    float a = (atan(d.y, d.x) + 3.1415926) / 6.2831853;
    float m = smoothstep(u_progress - 0.02, u_progress + 0.02, a);
    return mix(getTo(uv, res), getFrom(uv, res), half(m));
}",
        TransitionType.Ripple => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = uv - 0.5;
    float dist = length(d);
    float2 offset = d * (sin(dist * 32.0 - p * 12.0) / 30.0) * sin(p * 3.14159);
    return mix(getFrom(uv + offset, res), getTo(uv, res), half(smoothstep(0.2, 1.0, p)));
}",
        TransitionType.Swirl => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = uv - 0.5;
    float dist = length(d);
    float amt = sin(p * 3.14159) * max(0.0, 0.65 - dist) * 8.0;
    float ca = cos(amt); float sa = sin(amt);
    float2 suv = float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca) + 0.5;
    return mix(getFrom(suv, res), getTo(suv, res), half(p));
}",
        TransitionType.WaterDrop => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = uv - 0.5;
    float dist = length(d);
    float2 wuv = dist < p * 1.1 ? uv + d * sin(dist * 40.0 - p * 14.0) * 0.03 * (1.0 - p) : uv;
    return mix(getFrom(wuv, res), getTo(uv, res), half(smoothstep(0.15, 0.95, p)));
}",
        TransitionType.WindowSlice => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float slice = fract(uv.x * 10.0);
    float m = step(slice, p * 1.05);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.Pixelize => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float d = 1.0 - abs(p - 0.5) * 2.0;
    float sq = mix(1.0, 36.0, d);
    float2 puv = (floor(uv * float2(192.0, 108.0) / sq) + 0.5) * sq / float2(192.0, 108.0);
    return mix(getFrom(puv, res), getTo(puv, res), half(p));
}",
        TransitionType.Bounce => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float b = abs(sin(p * 3.14159 * 2.5)) * (1.0 - p) * 0.45;
    float y = uv.y + b;
    return y > 1.0 ? getTo(uv, res) : mix(getFrom(float2(uv.x, y), res), getTo(uv, res), half(smoothstep(0.4, 1.0, p)));
}",
        TransitionType.Heart => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 q = (uv - 0.5) * float2(res.x / res.y, -1.0) * 2.2 / max(0.05, p * 2.4);
    float a = atan(q.x, q.y) / 3.14159;
    float r = length(q);
    float h = abs(a);
    float d = (13.0 * h - 22.0 * h * h + 10.0 * h * h * h) / max(0.1, 6.0 - 5.0 * h);
    float m = step(r, d);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.Morph => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half4 a = getFrom(uv, res);
    half4 b = getTo(uv, res);
    float2 flow = float2(float(a.r - b.r), float(a.g - b.g)) * 0.08;
    return mix(getFrom(uv + flow * p, res), getTo(uv - flow * (1.0 - p), res), half(p));
}",
        TransitionType.Perlin => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float n = noise2(uv * 8.0);
    float m = smoothstep(u_progress - 0.12, u_progress + 0.12, n + (u_progress - 0.5));
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.CircleCrop => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float dist = length((uv - 0.5) * float2(res.x / res.y, 1.0));
    float rad = abs(p - 0.5) * 1.8;
    if (dist > rad) return half4(0.05, 0.06, 0.08, 1.0);
    return p < 0.5 ? getFrom(uv, res) : getTo(uv, res);
}",
        TransitionType.Squeeze => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float fp = 0.5 * p;
    if (uv.y < fp) return getFrom(float2(uv.x, uv.y / max(0.01, fp)), res);
    if (uv.y > 1.0 - fp) return getFrom(float2(uv.x, (uv.y - (1.0 - fp)) / max(0.01, fp)), res);
    return getTo(float2(uv.x, (uv.y - fp) / max(0.01, 1.0 - p)), res);
}",
        TransitionType.Angular => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float2 d = uv - 0.5;
    float a = fract((atan(d.y, d.x) / 6.2831853) + 0.25);
    float m = smoothstep(u_progress - 0.01, u_progress + 0.01, a);
    return mix(getTo(uv, res), getFrom(uv, res), half(m));
}",
        TransitionType.DirectionalWarp => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float m = smoothstep(-0.3, 0.0, (uv.x - 0.5) + (uv.y - 0.5) - (p - 0.5) * 2.3);
    float2 warp = float2(0.18, 0.12) * sin(p * 3.14159);
    return mix(getTo(uv - warp * (1.0 - p), res), getFrom(uv + warp * p, res), half(m));
}",
        TransitionType.FadeGrayscale => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half4 a = getFrom(uv, res);
    half4 b = getTo(uv, res);
    float gAmt = 1.0 - abs(p - 0.5) * 2.0;
    half3 ga = half3(dot(float3(a.rgb), float3(0.2126, 0.7152, 0.0722)));
    half3 gb = half3(dot(float3(b.rgb), float3(0.2126, 0.7152, 0.0722)));
    return half4(mix(mix(a.rgb, ga, half(gAmt)), mix(b.rgb, gb, half(gAmt)), half(p)), half(1.0));
}",
        TransitionType.RotateScaleFade => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float ang = p * 3.14159 * 0.65;
    float ca = cos(ang); float sa = sin(ang);
    float2 d = (uv - 0.5) / max(0.25, 1.0 - p * 0.5);
    float2 ruv = float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca) + 0.5;
    return mix(getFrom(ruv, res), getTo(uv, res), half(p));
}",
        TransitionType.SimpleZoom => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float q = smoothstep(0.0, 0.8, p);
    return mix(getFrom((uv - 0.5) * (1.0 - 0.55 * q) + 0.5, res), getTo(uv, res), half(smoothstep(0.4, 1.0, p)));
}",
        TransitionType.Wind => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float r = hash12(float2(0.0, floor(uv.y * 60.0)));
    float m = smoothstep(0.0, 0.28, uv.x * 0.72 + r * 0.28 - (1.0 - u_progress) * 1.28);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.ZoomCircles => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float dist = length((uv - 0.5) * float2(res.x / res.y, 1.0));
    float ring = sin(dist * 18.0 - p * 10.0);
    float m = smoothstep(0.0, 0.4, p + ring * 0.15 * sin(p * 3.14159) - 0.25);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.StaticNoise => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float s = hash12(coord + float2(p * 173.0, p * 91.0));
    float stat = (1.0 - abs(p - 0.5) * 2.0) * 0.85;
    half4 baseCol = mix(getFrom(uv, res), getTo(uv, res), half(p));
    return half4(mix(baseCol.rgb, half3(s), half(stat)), half(1.0));
}",
        TransitionType.CrossHatch => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float h = abs(sin((uv.x + uv.y) * 45.0) * sin((uv.x - uv.y) * 45.0));
    float m = step(h, u_progress * 1.02);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.DoomMelt => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float col = floor(uv.x * 48.0);
    float drop = u_progress * 1.5 - hash12(float2(col, 1.0)) * 0.45;
    if (drop <= 0.0) return getFrom(uv, res);
    float y = uv.y - max(0.0, drop);
    return y < 0.0 ? getTo(uv, res) : getFrom(float2(uv.x, y), res);
}",
        TransitionType.FilmBurn => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float n = noise2(uv * 5.0 + float2(p * 2.0));
    float burn = exp(-pow((p - 0.5) * 3.5, 2.0)) * (0.4 + 0.9 * n);
    half4 baseCol = mix(getFrom(uv, res), getTo(uv, res), half(p));
    half3 flame = half3(1.0, 0.42, 0.08) * half(burn);
    return half4(clamp(baseCol.rgb + flame, half3(0.0), half3(1.0)), half(1.0));
}",
        TransitionType.BowTieHorizontal => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float d = abs(uv.y - 0.5) * 2.0;
    float span = clamp((uv.x - (0.5 - p * 0.6)) / 0.25, 0.0, 1.0);
    float inTri = uv.x < p ? 1.0 : 0.0;
    float wing = step(abs(uv.y - 0.5), abs(uv.x - p) * 1.15);
    float m = smoothstep(p - 0.05, p + 0.05, 1.0 - abs(uv.x - 0.5) * 2.0 + d * 0.35);
    return mix(getFrom(uv, res), getTo(uv, res), half(clamp(m * (1.0 - wing * 0.3) + inTri * 0.4 * p, 0.0, 1.0)));
}",
        TransitionType.BowTieVertical => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float d = abs(uv.x - 0.5) * 2.0;
    float m = smoothstep(p - 0.06, p + 0.06, 1.0 - abs(uv.y - 0.5) * 2.0 + d * 0.35);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.ButterflyWave => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float y = 0.5 - uv.y;
    float wave = sin((abs(uv.x - 0.5) + abs(y)) * 18.0 + p * 6.0) * 0.04 * sin(p * 3.14159);
    float dist = abs(uv.x - 0.5) * 1.35 + abs(y) * 0.85;
    float m = smoothstep(p * 1.6 - 0.2, p * 1.6 + 0.05, dist);
    return mix(getTo(uv + float2(wave), res), getFrom(uv - float2(wave), res), half(m));
}",
        TransitionType.GridFlip => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 grid = float2(4.0, 3.0);
    float2 cell = floor(uv * grid);
    float2 f = fract(uv * grid);
    float delay = (cell.x + cell.y) / (grid.x + grid.y);
    float lp = clamp((p - delay * 0.4) / 0.6, 0.0, 1.0);
    float flip = abs(lp * 2.0 - 1.0);
    float2 cellUv = (cell + float2((f.x - 0.5) / max(0.05, flip) + 0.5, f.y)) / grid;
    if (abs(f.x - 0.5) > 0.5 * flip) return half4(half3(0.06), half(1.0));
    return lp < 0.5 ? getFrom(cellUv, res) : getTo(cellUv, res);
}",
        TransitionType.Hexagonalize => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float steps = 26.0 * (1.0 - abs(p - 0.5) * 1.8) + 4.0;
    float2 hexUv = floor(uv * float2(steps, steps * 0.866)) / float2(steps, steps * 0.866);
    float2 sampleUv = mix(uv, hexUv, sin(p * 3.14159) * 0.85);
    return mix(getFrom(sampleUv, res), getTo(sampleUv, res), half(p));
}",
        TransitionType.InvertedPageCurl => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float fold = 1.0 - p * 1.35 + (1.0 - uv.y) * 0.35;
    if (uv.x < fold) {
        float dist = fold - uv.x;
        if (dist < 0.14) {
            float curl = 1.0 - dist / 0.14;
            half4 back = getFrom(float2(clamp(fold + dist, 0.0, 1.0), uv.y), res);
            return half4(back.rgb * half(0.45 + 0.45 * curl), half(1.0));
        }
        return getFrom(uv, res);
    }
    return getTo(uv, res);
}",
        TransitionType.Mosaic => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 tiles = float2(10.0, 6.0);
    float2 cell = floor(uv * tiles);
    float th = hash12(cell * 1.37);
    float m = smoothstep(th * 0.7, th * 0.7 + 0.3, p);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.MultiplyBlend => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half4 a = getFrom(uv, res);
    half4 b = getTo(uv, res);
    half4 blended = half4(a.rgb * b.rgb * half(1.6), half(1.0));
    return p < 0.5 ? mix(a, blended, half(p * 2.0)) : mix(blended, b, half((p - 0.5) * 2.0));
}",
        TransitionType.Pinwheel => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = uv - 0.5;
    float a = atan(d.y, d.x) + p * 3.14159;
    float blade = fract((a / 3.14159) * 3.0);
    float m = step(blade, p);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.PolarFunction => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = uv - 0.5;
    float r = length(d) * 2.0;
    float theta = atan(d.y, d.x);
    float petal = cos(5.0 * theta) * 0.25 + 0.75;
    float m = smoothstep(p * 1.4 - 0.08, p * 1.4, r / max(0.2, petal));
    return mix(getTo(uv, res), getFrom(uv, res), half(m));
}",
        TransitionType.RandomSquares => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 cell = floor(uv * float2(12.0, 8.0));
    float r = hash12(cell + float2(7.0, 13.0));
    float m = smoothstep(0.0, 0.22, p - r * 0.78);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.SquaresWire => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 grid = float2(8.0, 6.0);
    float2 f = fract(uv * grid);
    float2 d = abs(f - 0.5);
    float dist = max(d.x, d.y) * 2.0;
    float m = step(dist, p);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.StereoViewer => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float zoom = 1.0 + sin(p * 3.14159) * 0.35;
    float2 zuv = (uv - 0.5) * zoom + 0.5;
    float d = length((uv - 0.5) * float2(res.x / res.y, 1.0));
    float mask = smoothstep(0.75 - sin(p * 3.14159) * 0.35, 0.72 - sin(p * 3.14159) * 0.35, d);
    half4 img = p < 0.5 ? getFrom(zuv, res) : getTo(zuv, res);
    return half4(img.rgb * half(mask), half(1.0));
}",
        TransitionType.DirectionalEasing => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float ep = p * p * (3.0 - 2.0 * p);
    float2 d = float2(1.0, 0.25) * ep;
    float2 fuv = fract(uv + d);
    return uv.x + d.x < 1.0 ? getFrom(uv + d, res) : getTo(fuv, res);
}",
        TransitionType.UndulatingBurnOut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = uv - 0.5;
    float dist = length(d) * 1.45 + 0.05 * sin(atan(d.y, d.x) * 8.0 + p * 6.0);
    float ring = exp(-pow((dist - p * 1.45) * 16.0, 2.0));
    float m = smoothstep(dist - 0.03, dist + 0.03, p * 1.45);
    half4 baseCol = mix(getFrom(uv, res), getTo(uv, res), half(m));
    return half4(clamp(baseCol.rgb + half3(1.0, 0.55, 0.15) * half(ring * 0.8), half3(0.0), half3(1.0)), half(1.0));
}",
        TransitionType.AdditiveDissolve => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half4 a = getFrom(uv, res);
    half4 b = getTo(uv, res);
    half3 addCol = clamp(a.rgb * half(1.0 - p * 0.5) + b.rgb * half(p * 1.25), half3(0.0), half3(1.0));
    return half4(mix(mix(a.rgb, b.rgb, half(p)), addCol, half(sin(p * 3.14159))), half(1.0));
}",
        TransitionType.NonAdditiveDissolve => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    half4 a = getFrom(uv, res);
    half4 b = getTo(uv, res);
    return half4(max(a.rgb * half(1.0 - p), b.rgb * half(p)), half(1.0));
}",
        TransitionType.DipToColor => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float f = 1.0 - abs(p - 0.5) * 2.0;
    half4 c = p < 0.5 ? getFrom(uv, res) : getTo(uv, res);
    return half4(mix(c.rgb, half3(0.95, 0.14, 0.25), half(f)), half(1.0));
}",
        TransitionType.FilmDissolve => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = smoothstep(0.0, 1.0, clamp(u_progress, 0.0, 1.0));
    half3 a = pow(max(getFrom(uv, res).rgb, half3(0.001)), half3(2.2));
    half3 b = pow(max(getTo(uv, res).rgb, half3(0.001)), half3(2.2));
    return half4(pow(mix(a, b, half(p)), half3(1.0 / 2.2)), half(1.0));
}",
        TransitionType.SmoothCut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float e = p * p * (3.0 - 2.0 * p);
    float2 off = (uv - 0.5) * sin(p * 3.14159) * 0.04;
    return mix(getFrom(uv + off, res), getTo(uv - off, res), half(e));
}",
        TransitionType.FlashWhite or TransitionType.ExposureFlash => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float peak = exp(-pow((p - 0.5) * 6.0, 2.0));
    half4 c = p < 0.5 ? getFrom(uv, res) : getTo(uv, res);
    return half4(clamp(c.rgb * half(1.0 + peak * 2.2) + half3(peak * 0.6), half3(0.0), half3(1.0)), half(1.0));
}",
        TransitionType.FlashBlack => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float dark = 1.0 - exp(-pow((p - 0.5) * 6.5, 2.0));
    half4 c = p < 0.5 ? getFrom(uv, res) : getTo(uv, res);
    return half4(c.rgb * half(dark), half(1.0));
}",
        TransitionType.WhipPanLeft => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float blur = sin(p * 3.14159) * 0.06;
    half4 acc = half4(0.0);
    for (int i = -2; i <= 2; i++) {
        float x = uv.x + p + float(i) * blur * 0.5;
        acc += x < 1.0 ? getFrom(float2(x, uv.y), res) : getTo(float2(x - 1.0, uv.y), res);
    }
    return acc / half(5.0);
}",
        TransitionType.WhipPanRight => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float blur = sin(p * 3.14159) * 0.06;
    half4 acc = half4(0.0);
    for (int i = -2; i <= 2; i++) {
        float x = uv.x - p + float(i) * blur * 0.5;
        acc += x >= 0.0 ? getFrom(float2(x, uv.y), res) : getTo(float2(x + 1.0, uv.y), res);
    }
    return acc / half(5.0);
}",
        TransitionType.WhipPanUp => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float blur = sin(p * 3.14159) * 0.06;
    half4 acc = half4(0.0);
    for (int i = -2; i <= 2; i++) {
        float y = uv.y + p + float(i) * blur * 0.5;
        acc += y < 1.0 ? getFrom(float2(uv.x, y), res) : getTo(float2(uv.x, y - 1.0), res);
    }
    return acc / half(5.0);
}",
        TransitionType.WhipPanDown => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float blur = sin(p * 3.14159) * 0.06;
    half4 acc = half4(0.0);
    for (int i = -2; i <= 2; i++) {
        float y = uv.y - p + float(i) * blur * 0.5;
        acc += y >= 0.0 ? getFrom(float2(uv.x, y), res) : getTo(float2(uv.x, y + 1.0), res);
    }
    return acc / half(5.0);
}",
        TransitionType.PushLeft => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = smoothstep(0.0, 1.0, clamp(u_progress, 0.0, 1.0));
    return uv.x + p < 1.0 ? getFrom(uv + float2(p, 0.0), res) : getTo(uv + float2(p - 1.0, 0.0), res);
}",
        TransitionType.PushRight => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = smoothstep(0.0, 1.0, clamp(u_progress, 0.0, 1.0));
    return uv.x - p >= 0.0 ? getFrom(uv - float2(p, 0.0), res) : getTo(uv + float2(1.0 - p, 0.0), res);
}",
        TransitionType.PushDown or TransitionType.SlideDown or TransitionType.DropCut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = smoothstep(0.0, 1.0, clamp(u_progress, 0.0, 1.0));
    return uv.y < p ? getTo(uv + float2(0.0, 1.0 - p), res) : getFrom(uv - float2(0.0, p), res);
}",
        TransitionType.SlideUp or TransitionType.RiseCut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = smoothstep(0.0, 1.0, clamp(u_progress, 0.0, 1.0));
    return uv.y > 1.0 - p ? getTo(uv - float2(0.0, 1.0 - p), res) : getFrom(uv, res);
}",
        TransitionType.PullIn or TransitionType.CrashZoom => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float s = p < 0.5 ? (1.0 - p * 1.1) : (1.7 - (p - 0.5) * 1.4);
    float2 zuv = (uv - 0.5) * max(0.18, s) + 0.5;
    return p < 0.5 ? getFrom(zuv, res) : getTo(zuv, res);
}",
        TransitionType.PullOut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float s = p < 0.5 ? (1.0 + p * 1.2) : (0.45 + (p - 0.5) * 1.1);
    float2 zuv = (uv - 0.5) * s + 0.5;
    return mix(getFrom(zuv, res), getTo(zuv, res), half(smoothstep(0.35, 0.65, p)));
}",
        TransitionType.SpinClockwise => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float ang = sin(p * 3.14159) * 2.4;
    float ca = cos(ang); float sa = sin(ang);
    float2 d = uv - 0.5;
    float2 ruv = float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca) + 0.5;
    return mix(getFrom(ruv, res), getTo(ruv, res), half(smoothstep(0.3, 0.7, p)));
}",
        TransitionType.SpinCounterClockwise => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float ang = -sin(p * 3.14159) * 2.4;
    float ca = cos(ang); float sa = sin(ang);
    float2 d = uv - 0.5;
    float2 ruv = float2(d.x * ca - d.y * sa, d.x * sa + d.y * ca) + 0.5;
    return mix(getFrom(ruv, res), getTo(ruv, res), half(smoothstep(0.3, 0.7, p)));
}",
        TransitionType.ShakeCut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float amp = sin(p * 3.14159) * 0.06;
    float2 sh = float2(sin(p * 42.0) * amp, cos(p * 37.0) * amp * 0.7);
    return p < 0.5 ? getFrom(uv + sh, res) : getTo(uv - sh, res);
}",
        TransitionType.BarnDoors => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float m = step(abs(uv.x - 0.5), p * 0.5);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.ClockWipe => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = uv - 0.5;
    float ang = fract((atan(d.y, d.x) + 1.5707963) / 6.2831853);
    float m = smoothstep(ang - 0.02, ang + 0.02, p);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.VenetianBlinds => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float m = step(fract(uv.y * 10.0), p);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.Checkerboard => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 cell = floor(uv * float2(10.0, 6.0));
    float parity = mod(cell.x + cell.y, 2.0);
    float m = smoothstep(parity * 0.4, parity * 0.4 + 0.6, p);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.ZigZag => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float zig = abs(fract(uv.y * 8.0) - 0.5) * 0.18;
    float m = smoothstep(uv.x + zig - 0.04, uv.x + zig + 0.04, p * 1.18);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.IrisBox => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = abs(uv - 0.5);
    float m = 1.0 - smoothstep(p * 0.52 - 0.02, p * 0.52 + 0.02, max(d.x, d.y));
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.IrisDiamond => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = abs(uv - 0.5);
    float m = 1.0 - smoothstep(p * 1.05 - 0.02, p * 1.05 + 0.02, d.x + d.y);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.IrisStar => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float2 d = (uv - 0.5) * float2(res.x / res.y, 1.0);
    float r = length(d);
    float star = 1.0 + 0.28 * cos(atan(d.y, d.x) * 5.0);
    float m = 1.0 - smoothstep(p * 1.2 - 0.03, p * 1.2 + 0.03, r / star);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.SplitScreen => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = smoothstep(0.0, 1.0, clamp(u_progress, 0.0, 1.0));
    float shift = uv.y < 0.5 ? p : -p;
    float nx = uv.x + shift;
    return (nx >= 0.0 && nx <= 1.0) ? getFrom(float2(nx, uv.y), res) : getTo(uv, res);
}",
        TransitionType.PageTurn => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float diag = (1.0 - uv.x) * 0.7 + uv.y * 0.3;
    float fold = p * 1.15;
    if (diag < fold - 0.08) return getTo(uv, res);
    if (diag < fold) {
        float shade = 0.72 + 0.28 * (diag - (fold - 0.08)) / 0.08;
        return half4(getFrom(float2(1.0 - uv.x, uv.y), res).rgb * half(shade), half(1.0));
    }
    return getFrom(uv, res);
}",
        TransitionType.RgbShiftCut => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float off = sin(p * 3.14159) * 0.045;
    half4 a = half4(getFrom(uv + float2(off, 0.0), res).r, getFrom(uv, res).g, getFrom(uv - float2(off, 0.0), res).b, half(1.0));
    half4 b = half4(getTo(uv - float2(off, 0.0), res).r, getTo(uv, res).g, getTo(uv + float2(off, 0.0), res).b, half(1.0));
    return mix(a, b, half(p));
}",
        TransitionType.CubeSpin3D => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = smoothstep(0.0, 1.0, clamp(u_progress, 0.0, 1.0));
    float split = 1.0 - p;
    if (uv.x < split) {
        float u = uv.x / max(0.001, split);
        float persp = 1.0 + (1.0 - u) * p * 0.25;
        float v = (uv.y - 0.5) * persp + 0.5;
        return half4(getFrom(float2(u, v), res).rgb * half(1.0 - p * 0.35), half(1.0));
    }
    float u2 = (uv.x - split) / max(0.001, p);
    float persp2 = 1.0 + u2 * (1.0 - p) * 0.25;
    float v2 = (uv.y - 0.5) * persp2 + 0.5;
    return half4(getTo(float2(u2, v2), res).rgb * half(0.65 + p * 0.35), half(1.0));
}",
        TransitionType.Flip3D => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float scaleX = abs(cos(p * 3.14159));
    float u = (uv.x - 0.5) / max(0.04, scaleX) + 0.5;
    if (u < 0.0 || u > 1.0) return half4(0.04, 0.05, 0.08, 1.0);
    return p < 0.5 ? getFrom(float2(u, uv.y), res) : getTo(float2(1.0 - u, uv.y), res);
}",
        TransitionType.Fold3D => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float split = 1.0 - p;
    if (uv.x < split) return getFrom(float2(uv.x / max(0.001, split), uv.y), res);
    return getTo(float2((uv.x - split) / max(0.001, p), uv.y), res);
}",
        TransitionType.InkBleed => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float n = noise2(uv * 7.0) * 0.55 + noise2(uv * 16.0) * 0.30 + noise2(uv * 32.0) * 0.15;
    float edge = smoothstep(n - 0.08, n + 0.08, p * 1.16 - 0.08);
    return mix(getFrom(uv, res), getTo(uv, res), half(edge));
}",
        TransitionType.BrushStroke => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float streak = noise2(float2(uv.x * 3.0, uv.y * 28.0)) * 0.35;
    float m = smoothstep(uv.x + streak - 0.06, uv.x + streak + 0.06, p * 1.35);
    return mix(getFrom(uv, res), getTo(uv, res), half(m));
}",
        TransitionType.PaperTear => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    float p = clamp(u_progress, 0.0, 1.0);
    float jag = (noise2(float2(uv.y * 26.0, 3.0)) - 0.5) * 0.08;
    float cut = p * 1.12 + jag;
    if (uv.x < cut - 0.018) return getTo(uv, res);
    if (uv.x < cut) return half4(0.95, 0.94, 0.90, 1.0);
    return getFrom(uv, res);
}",
        _ => @"
half4 main(float2 coord) {
    float2 res = max(u_resolution, float2(1.0));
    float2 uv = coord / res;
    return mix(getFrom(uv, res), getTo(uv, res), half(clamp(u_progress, 0.0, 1.0)));
}"
    };
}
