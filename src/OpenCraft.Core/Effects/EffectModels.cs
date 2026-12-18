namespace OpenCraft.Core.Effects;

public enum EffectType
{
    GaussianBlur,
    ChromaticAberration,
    HalationGlow,
    FilmGrain,
    Vignette,
    UnsharpMask,
    GlitchRgbSplit,
    LensDistortion,
    TiltShift,
    Pixelate,
    ColorInvert,
    Duotone,
    ChromaKey,
    ClarityDehaze,
    PortraitGlow,
    LightLeak,
    RadialZoomBlur,
    VhsRetroTape,
    AnamorphicFlare,
    CinematicLetterbox,
    DirectionalMotionBlur,
    MirrorSymmetry,
    SplitToningPro
}

public enum KeyframeEasing
{
    Linear,
    EaseIn,
    EaseOut,
    EaseInOut
}

public sealed class Keyframe
{
    public double TimeSeconds { get; set; }
    public float Value { get; set; }
    public KeyframeEasing Easing { get; set; } = KeyframeEasing.Linear;

    public Keyframe() { }

    public Keyframe(double timeSeconds, float value, KeyframeEasing easing = KeyframeEasing.Linear)
    {
        TimeSeconds = timeSeconds;
        Value = value;
        Easing = easing;
    }

    public Keyframe Clone() => new(TimeSeconds, Value, Easing);
}

public sealed class KeyframeTrack
{
    public List<Keyframe> Keyframes { get; set; } = [];

    public float Evaluate(double timeSeconds, float defaultValue)
    {
        if (Keyframes.Count == 0) return defaultValue;
        if (Keyframes.Count == 1) return Keyframes[0].Value;

        var sorted = Keyframes.OrderBy(k => k.TimeSeconds).ToList();
        if (timeSeconds <= sorted[0].TimeSeconds) return sorted[0].Value;
        if (timeSeconds >= sorted[^1].TimeSeconds) return sorted[^1].Value;

        for (int i = 0; i < sorted.Count - 1; i++)
        {
            var k0 = sorted[i];
            var k1 = sorted[i + 1];
            if (timeSeconds >= k0.TimeSeconds && timeSeconds <= k1.TimeSeconds)
            {
                double span = Math.Max(1e-6, k1.TimeSeconds - k0.TimeSeconds);
                float t = (float)((timeSeconds - k0.TimeSeconds) / span);
                t = ApplyEasing(t, k0.Easing);
                return k0.Value + (k1.Value - k0.Value) * t;
            }
        }
        return sorted[^1].Value;
    }

    private static float ApplyEasing(float t, KeyframeEasing easing)
    {
        t = Math.Clamp(t, 0f, 1f);
        return easing switch
        {
            KeyframeEasing.EaseIn => t * t,
            KeyframeEasing.EaseOut => 1f - (1f - t) * (1f - t),
            KeyframeEasing.EaseInOut => t * t * (3f - 2f * t),
            _ => t
        };
    }

    public KeyframeTrack Clone() => new()
    {
        Keyframes = Keyframes.Select(k => k.Clone()).ToList()
    };
}

public sealed record EffectParamDefinition(string Key, string Label, float Min, float Max, float DefaultValue);

public sealed class EffectNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public EffectType Type { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public Dictionary<string, float> Parameters { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, KeyframeTrack> Keyframes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public float GetEvaluatedParam(string key, double timeSeconds)
    {
        float baseVal = Parameters.TryGetValue(key, out float v) ? v : 0f;
        if (Keyframes.TryGetValue(key, out var track) && track.Keyframes.Count > 0)
            return track.Evaluate(timeSeconds, baseVal);
        return baseVal;
    }

    public EffectNode Clone() => new()
    {
        Id = Id,
        Type = Type,
        Name = Name,
        Enabled = Enabled,
        Parameters = new Dictionary<string, float>(Parameters, StringComparer.OrdinalIgnoreCase),
        Keyframes = Keyframes.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.OrdinalIgnoreCase)
    };

    public static EffectNode CreateDefault(EffectType type)
    {
        var defs = GetDefinitions(type);
        var node = new EffectNode
        {
            Type = type,
            Name = GetDisplayName(type),
            Enabled = true
        };
        foreach (var d in defs)
            node.Parameters[d.Key] = d.DefaultValue;
        return node;
    }

    public static string GetDisplayName(EffectType type) => type switch
    {
        EffectType.GaussianBlur => "Flou Gaussien",
        EffectType.ChromaticAberration => "Aberration Chromatique",
        EffectType.HalationGlow => "Halation / Bloom",
        EffectType.FilmGrain => "Grain Cinéma 35mm",
        EffectType.Vignette => "Vignette Optique",
        EffectType.UnsharpMask => "Netteté (Unsharp Mask)",
        EffectType.GlitchRgbSplit => "Glitch RGB Split",
        EffectType.LensDistortion => "Distorsion Optique",
        EffectType.TiltShift => "Tilt-Shift Miniature",
        EffectType.Pixelate => "Pixellisation Mosaïque",
        EffectType.ColorInvert => "Inversion Couleurs",
        EffectType.Duotone => "Duotone Cinéma",
        EffectType.ChromaKey => "Fond Vert (Chroma Key)",
        EffectType.ClarityDehaze => "Clarté & Anti-Brume",
        EffectType.PortraitGlow => "Lissage & Éclat Portrait",
        EffectType.LightLeak => "Fuite de Lumière (Light Leak)",
        EffectType.RadialZoomBlur => "Flou Zoom Cinétique",
        EffectType.VhsRetroTape => "VHS / CRT Rétro",
        EffectType.AnamorphicFlare => "Flare Anamorphique",
        EffectType.CinematicLetterbox => "Bandes Cinéma (Letterbox)",
        EffectType.DirectionalMotionBlur => "Flou Directionnel",
        EffectType.MirrorSymmetry => "Symétrie Miroir",
        EffectType.SplitToningPro => "Split Toning Cinéma",
        _ => type.ToString()
    };

    public static IReadOnlyList<EffectParamDefinition> GetDefinitions(EffectType type) => type switch
    {
        EffectType.GaussianBlur => [new("radius", "Rayon (px)", 0f, 40f, 6f)],
        EffectType.ChromaticAberration => [new("amount", "Dispersion (px)", 0f, 24f, 4.5f), new("radial", "Effet Radial", 0f, 1f, 0.8f)],
        EffectType.HalationGlow => [new("threshold", "Seuil Luminance", 0.1f, 0.98f, 0.68f), new("intensity", "Intensité", 0f, 2f, 0.85f), new("radius", "Rayon Bloom", 1f, 30f, 12f)],
        EffectType.FilmGrain => [new("amount", "Quantité", 0f, 1f, 0.25f), new("size", "Taille Grain", 0.5f, 3f, 1.2f)],
        EffectType.Vignette => [new("amount", "Assombrissement", -1f, 1f, 0.45f), new("feather", "Douceur", 0.1f, 1f, 0.55f)],
        EffectType.UnsharpMask => [new("amount", "Force", 0f, 3f, 1.0f), new("radius", "Rayon", 0.5f, 6f, 1.5f)],
        EffectType.GlitchRgbSplit => [new("intensity", "Intensité", 0f, 1f, 0.45f), new("slices", "Bandes", 2f, 40f, 14f)],
        EffectType.LensDistortion => [new("strength", "Courbure", -0.8f, 0.8f, -0.25f)],
        EffectType.TiltShift => [new("focusY", "Position Y", 0f, 1f, 0.5f), new("bandWidth", "Zone Nette", 0.05f, 0.6f, 0.22f), new("blur", "Flou", 0f, 25f, 10f)],
        EffectType.Pixelate => [new("blockSize", "Taille Bloc (px)", 2f, 64f, 12f)],
        EffectType.ColorInvert => [new("mix", "Mélange", 0f, 1f, 1f)],
        EffectType.Duotone => [new("warmth", "Contraste Teintes", 0f, 1f, 0.75f), new("mix", "Mélange", 0f, 1f, 0.85f)],
        EffectType.ChromaKey => [new("hueTarget", "Teinte Cible (0.33=Vert)", 0f, 1f, 0.33f), new("similarity", "Tolérance", 0.02f, 0.65f, 0.28f), new("smoothness", "Douceur Bords", 0.01f, 0.35f, 0.10f), new("spill", "Anti-Reflet Vert", 0f, 1f, 0.65f)],
        EffectType.ClarityDehaze => [new("clarity", "Clarté Micro-Contraste", -1f, 1.5f, 0.45f), new("dehaze", "Anti-Brume", 0f, 1f, 0.28f)],
        EffectType.PortraitGlow => [new("smooth", "Lissage Peau", 0f, 1f, 0.5f), new("glow", "Éclat Doux", 0f, 1f, 0.35f)],
        EffectType.LightLeak => [new("intensity", "Intensité", 0f, 1.5f, 0.6f), new("warmth", "Chaleur", 0f, 1f, 0.75f)],
        EffectType.RadialZoomBlur => [new("strength", "Force Zoom", 0f, 1f, 0.35f)],
        EffectType.VhsRetroTape => [new("scanlines", "Lignes CRT", 0f, 1f, 0.45f), new("bleed", "Bavure Chroma", 0f, 1f, 0.55f), new("noise", "Bruit Bande", 0f, 1f, 0.35f)],
        EffectType.AnamorphicFlare => [new("threshold", "Seuil Lumière", 0.3f, 0.98f, 0.72f), new("intensity", "Intensité Flare", 0f, 2f, 0.9f), new("warmth", "Teinte (0=Cyan, 1=Ambre)", 0f, 1f, 0.15f)],
        EffectType.CinematicLetterbox => [new("barHeight", "Hauteur Bandes", 0f, 0.25f, 0.12f)],
        EffectType.DirectionalMotionBlur => [new("angle", "Angle (rad)", 0f, 6.28f, 0.0f), new("strength", "Force Flou", 0f, 40f, 14f)],
        EffectType.MirrorSymmetry => [new("mode", "Mode (0=H, 1=V, 2=Quad)", 0f, 2f, 0f)],
        EffectType.SplitToningPro => [new("shadowHue", "Teinte Ombres", 0f, 1f, 0.56f), new("highlightHue", "Teinte Hautes Lum.", 0f, 1f, 0.10f), new("strength", "Intensité", 0f, 1f, 0.45f)],
        _ => []
    };
}

public enum TransitionType
{
    None,
    CrossDissolve,
    DipToBlack,
    DipToWhite,
    WipeLeft,
    WipeRight,
    WipeUp,
    WipeDown,
    ZoomIn,
    ZoomOut,
    SpinBlur,
    SlideLeft,
    SlideRight,
    GlitchCut,
    LightLeakFlash,
    IrisCircle,
    LumaFade,
    // gl-transitions (MIT) ports
    PushUp,
    CrossZoom,
    Dreamy,
    DreamyZoom,
    Burn,
    ColourDistance,
    Doorway,
    GlitchMemories,
    Kaleidoscope,
    LinearBlur,
    PolkaDots,
    Radial,
    Ripple,
    Swirl,
    WaterDrop,
    WindowSlice,
    Pixelize,
    Bounce,
    Heart,
    Morph,
    Perlin,
    CircleCrop,
    Squeeze,
    Angular,
    DirectionalWarp,
    FadeGrayscale,
    RotateScaleFade,
    SimpleZoom,
    Wind,
    ZoomCircles,
    StaticNoise,
    CrossHatch,
    DoomMelt,
    FilmBurn,
    // Extended gl-transitions (MIT) ports
    BowTieHorizontal,
    BowTieVertical,
    ButterflyWave,
    GridFlip,
    Hexagonalize,
    InvertedPageCurl,
    Mosaic,
    MultiplyBlend,
    Pinwheel,
    PolarFunction,
    RandomSquares,
    SquaresWire,
    StereoViewer,
    DirectionalEasing,
    UndulatingBurnOut
}

public enum MotionPreset
{
    None,
    KenBurnsZoomIn,
    KenBurnsZoomOut,
    PanLeft,
    PanRight,
    FadeInOut,
    HandheldShake,
    PulseBeat
}

public sealed class ClipTransition
{
    public TransitionType Type { get; set; } = TransitionType.None;
    public double DurationSeconds { get; set; } = 0.5;

    public ClipTransition() { }

    public ClipTransition(TransitionType type, double durationSeconds = 0.5)
    {
        Type = type;
        DurationSeconds = Math.Clamp(durationSeconds, 0.05, 10.0);
    }

    public ClipTransition Clone() => new(Type, DurationSeconds);
}
