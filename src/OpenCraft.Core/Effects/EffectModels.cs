namespace OpenCraft.Core.Effects;

public enum EffectType
{
    // Flous & Optique (13)
    GaussianBlur,
    DirectionalMotionBlur,
    RadialZoomBlur,
    LensBokeh,
    BoxBlur,
    SpinBlur,
    TiltShift,
    Pixelate,
    UnsharpMask,
    ClarityDehaze,
    PortraitGlow,
    LensDistortion,
    Vignette,

    // Rétro, VHS & Pellicule (14)
    VhsRetroTape,
    VhsTapeII,
    BadTv,
    CrtScanlines,
    RecFrameOverlay,
    FilmGrain,
    FilmGrain8mm,
    FilmGrain16mm,
    DustAndScratches,
    FilmBurn,
    LightLeak,
    SepiaTone,
    Super8Vintage,
    FilmFlicker,

    // Glitch & Distorsion (13)
    GlitchRgbSplit,
    ChromaticAberration,
    WaveWarp,
    RippleWater,
    TwirlSwirl,
    BulgePinch,
    MirrorSymmetry,
    Kaleidoscope,
    Spherize,
    CameraJitter,
    SignalLoss,
    DataMosh,
    CinematicLetterbox,

    // Lumière, Lueur & Stylisation (16)
    HalationGlow,
    EdgeGlow,
    NeonOutline,
    GodRays,
    AnamorphicFlare,
    StrobeFlash,
    ExposurePulse,
    Posterize,
    ThresholdBw,
    Solarize,
    ColorInvert,
    Emboss,
    OilPaint,
    SketchCartoon,
    HalftoneDots,
    ThermalVision,
    NightVision,
    XRayVision,
    Duotone,
    SplitToningPro,
    ChromaKey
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

    public static string GetCategory(EffectType type) => type switch
    {
        EffectType.GaussianBlur or EffectType.DirectionalMotionBlur or EffectType.RadialZoomBlur
            or EffectType.LensBokeh or EffectType.BoxBlur or EffectType.SpinBlur or EffectType.TiltShift
            or EffectType.Pixelate or EffectType.UnsharpMask or EffectType.ClarityDehaze
            or EffectType.PortraitGlow or EffectType.LensDistortion or EffectType.Vignette => "Flous & Optique",

        EffectType.VhsRetroTape or EffectType.VhsTapeII or EffectType.BadTv or EffectType.CrtScanlines
            or EffectType.RecFrameOverlay or EffectType.FilmGrain or EffectType.FilmGrain8mm
            or EffectType.FilmGrain16mm or EffectType.DustAndScratches or EffectType.FilmBurn
            or EffectType.LightLeak or EffectType.SepiaTone or EffectType.Super8Vintage
            or EffectType.FilmFlicker => "Rétro & Pellicule",

        EffectType.GlitchRgbSplit or EffectType.ChromaticAberration or EffectType.WaveWarp
            or EffectType.RippleWater or EffectType.TwirlSwirl or EffectType.BulgePinch
            or EffectType.MirrorSymmetry or EffectType.Kaleidoscope or EffectType.Spherize
            or EffectType.CameraJitter or EffectType.SignalLoss or EffectType.DataMosh
            or EffectType.CinematicLetterbox => "Glitch & Distorsion",

        _ => "Lumière & Art"
    };

    public static string GetDisplayName(EffectType type) => type switch
    {
        EffectType.GaussianBlur => "Flou Gaussien",
        EffectType.DirectionalMotionBlur => "Flou Directionnel",
        EffectType.RadialZoomBlur => "Flou Zoom Cinétique",
        EffectType.LensBokeh => "Bokeh Objectif",
        EffectType.BoxBlur => "Flou Boîte",
        EffectType.SpinBlur => "Flou Rotation (Spin)",
        EffectType.TiltShift => "Tilt-Shift Maquette",
        EffectType.Pixelate => "Mosaïque / Pixel",
        EffectType.UnsharpMask => "Netteté Pro",
        EffectType.ClarityDehaze => "Clarté & Anti-Brume",
        EffectType.PortraitGlow => "Éclat Portrait",
        EffectType.LensDistortion => "Fisheye / Optique",
        EffectType.Vignette => "Vignette Optique",

        EffectType.VhsRetroTape => "VHS Rétro",
        EffectType.VhsTapeII => "VHS II Bande Usée",
        EffectType.BadTv => "Bad TV Parasites",
        EffectType.CrtScanlines => "CRT Scanlines",
        EffectType.RecFrameOverlay => "Cadre REC Caméra",
        EffectType.FilmGrain => "Grain 35mm",
        EffectType.FilmGrain8mm => "Grain 8mm",
        EffectType.FilmGrain16mm => "Grain 16mm",
        EffectType.DustAndScratches => "Poussières & Rayures",
        EffectType.FilmBurn => "Brûlure Pellicule",
        EffectType.LightLeak => "Fuite Lumière",
        EffectType.SepiaTone => "Sépia Vintage",
        EffectType.Super8Vintage => "Super 8 Vintage",
        EffectType.FilmFlicker => "Scintillement Film",

        EffectType.GlitchRgbSplit => "Glitch RGB Split",
        EffectType.ChromaticAberration => "Aberration Chroma",
        EffectType.WaveWarp => "Ondulation (Wave)",
        EffectType.RippleWater => "Vague Eau (Ripple)",
        EffectType.TwirlSwirl => "Tourbillon (Twirl)",
        EffectType.BulgePinch => "Loupe / Pincement",
        EffectType.MirrorSymmetry => "Symétrie Miroir",
        EffectType.Kaleidoscope => "Kaléidoscope",
        EffectType.Spherize => "Sphérisation 3D",
        EffectType.CameraJitter => "Jitter Vibration",
        EffectType.SignalLoss => "Perte de Signal",
        EffectType.DataMosh => "Data Mosh",
        EffectType.CinematicLetterbox => "Bandes Cinéma",

        EffectType.HalationGlow => "Halation / Bloom",
        EffectType.EdgeGlow => "Lueur Contours",
        EffectType.NeonOutline => "Contours Néon",
        EffectType.GodRays => "Rayons Divins",
        EffectType.AnamorphicFlare => "Flare Anamorphique",
        EffectType.StrobeFlash => "Stroboscope",
        EffectType.ExposurePulse => "Pulse Exposition",
        EffectType.Posterize => "Postérisation",
        EffectType.ThresholdBw => "Seuil Noir & Blanc",
        EffectType.Solarize => "Solarisation",
        EffectType.ColorInvert => "Négatif Couleurs",
        EffectType.Emboss => "Relief / Emboss",
        EffectType.OilPaint => "Peinture à l'Huile",
        EffectType.SketchCartoon => "Dessin / Cartoon",
        EffectType.HalftoneDots => "Trame Halftone",
        EffectType.ThermalVision => "Vision Thermique",
        EffectType.NightVision => "Vision Nocturne",
        EffectType.XRayVision => "Rayons X",
        EffectType.Duotone => "Duotone Cinéma",
        EffectType.SplitToningPro => "Split Toning Pro",
        EffectType.ChromaKey => "Fond Vert Chroma Key",
        _ => type.ToString()
    };

    public static IReadOnlyList<EffectParamDefinition> GetDefinitions(EffectType type) => type switch
    {
        EffectType.GaussianBlur => [new("radius", "Rayon (px)", 0f, 40f, 6f)],
        EffectType.ChromaticAberration => [new("amount", "Dispersion (px)", 0f, 24f, 4.5f), new("radial", "Effet Radial", 0f, 1f, 0.8f)],
        EffectType.HalationGlow => [new("threshold", "Seuil Luminance", 0.1f, 0.98f, 0.68f), new("intensity", "Intensité", 0f, 2f, 0.85f), new("radius", "Rayon Bloom", 1f, 30f, 12f)],
        EffectType.FilmGrain => [new("amount", "Quantité", 0f, 1f, 0.25f), new("size", "Taille Grain", 0.5f, 3f, 1.2f)],
        EffectType.FilmGrain8mm => [new("amount", "Quantité 8mm", 0f, 1f, 0.42f), new("size", "Gros Grain", 1f, 4f, 2.2f)],
        EffectType.FilmGrain16mm => [new("amount", "Quantité 16mm", 0f, 1f, 0.32f), new("size", "Taille Grain", 0.8f, 3.2f, 1.6f)],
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
        EffectType.Posterize => [new("levels", "Niveaux", 2f, 16f, 5f)],
        EffectType.ThresholdBw => [new("threshold", "Seuil", 0.05f, 0.95f, 0.5f)],
        EffectType.Kaleidoscope => [new("segments", "Segments", 3f, 16f, 6f), new("intensity", "Mix", 0f, 1f, 1f)],
        EffectType.WaveWarp => [new("intensity", "Amplitude", 0f, 1f, 0.45f), new("frequency", "Fréquence", 1f, 20f, 7f)],
        EffectType.RippleWater => [new("intensity", "Amplitude", 0f, 1f, 0.5f), new("frequency", "Ondes", 2f, 24f, 10f)],
        EffectType.TwirlSwirl => [new("intensity", "Torsion", -1f, 1f, 0.55f)],
        EffectType.BulgePinch => [new("intensity", "Force (+Loupe/-Pince)", -1f, 1f, 0.45f)],
        EffectType.HalftoneDots => [new("size", "Taille Points", 2f, 24f, 8f), new("intensity", "Mélange", 0f, 1f, 0.9f)],
        _ => [new("intensity", "Intensité", 0f, 1f, 0.6f)]
    };
}

public enum TransitionType
{
    None,
    // Fondu & Lumière (14)
    CrossDissolve,
    AdditiveDissolve,
    NonAdditiveDissolve,
    DipToBlack,
    DipToWhite,
    DipToColor,
    FilmDissolve,
    SmoothCut,
    FlashWhite,
    FlashBlack,
    LightLeakFlash,
    FilmBurn,
    ExposureFlash,
    LumaFade,

    // Mouvement & Caméra (22)
    WhipPanLeft,
    WhipPanRight,
    WhipPanUp,
    WhipPanDown,
    PushLeft,
    PushRight,
    PushUp,
    PushDown,
    SlideLeft,
    SlideRight,
    SlideUp,
    SlideDown,
    PullIn,
    PullOut,
    ZoomIn,
    ZoomOut,
    CrashZoom,
    SpinBlur,
    SpinClockwise,
    SpinCounterClockwise,
    ShakeCut,
    Bounce,

    // Balayages & Formes (20)
    WipeLeft,
    WipeRight,
    WipeUp,
    WipeDown,
    BarnDoors,
    ClockWipe,
    Radial,
    VenetianBlinds,
    Checkerboard,
    ZigZag,
    IrisBox,
    IrisCircle,
    IrisDiamond,
    IrisStar,
    Heart,
    SplitScreen,
    PageTurn,
    InvertedPageCurl,
    CircleCrop,
    BowTieHorizontal,

    // Effets, Glitch & 3D (49 gl-transitions MIT & Pro Shaders)
    GlitchCut,
    GlitchMemories,
    RgbShiftCut,
    Pixelize,
    CubeSpin3D,
    Flip3D,
    Fold3D,
    Doorway,
    WindowSlice,
    Dreamy,
    DreamyZoom,
    Ripple,
    WaterDrop,
    InkBleed,
    BrushStroke,
    PaperTear,
    CrossZoom,
    Burn,
    ColourDistance,
    Kaleidoscope,
    LinearBlur,
    PolkaDots,
    Swirl,
    Morph,
    Perlin,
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
    BowTieVertical,
    ButterflyWave,
    GridFlip,
    Hexagonalize,
    Mosaic,
    MultiplyBlend,
    Pinwheel,
    PolarFunction,
    RandomSquares,
    SquaresWire,
    StereoViewer,
    DirectionalEasing,
    UndulatingBurnOut,
    DropCut,
    RiseCut
}

public enum MotionPreset
{
    None,
    // Entrée / Sortie (24)
    FadeInOut,
    PopUp,
    PopDown,
    KenBurnsZoomIn,
    KenBurnsZoomOut,
    MiniZoom,
    SlideInLeft,
    SlideInRight,
    SlideInUp,
    SlideInDown,
    PanLeft,
    PanRight,
    SpinIn,
    SpinOut,
    FlipHorizontal,
    FlipVertical,
    SwingTop,
    SwingBottom,
    DropIn,
    BounceIn,
    ElasticIn,
    FoldIn,
    ExpandIn,
    RollIn,
    // Boucle / Combo (17)
    PulseBeat,
    Heartbeat,
    HandheldShake,
    Earthquake,
    Wiggle,
    FloatSmooth,
    Levitate,
    Pendulum,
    SwingLoop,
    SpinLoop,
    WaveMotion,
    JellySquash,
    BounceLoop,
    BlinkPulse,
    FlashPop,
    JitterMicro,
    RockSway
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
