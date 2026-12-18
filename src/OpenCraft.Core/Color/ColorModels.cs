namespace OpenCraft.Core.Color;

public sealed class ColorWheelValue
{
    public float R { get; set; }
    public float G { get; set; }
    public float B { get; set; }
    public float Master { get; set; }

    public ColorWheelValue() { }

    public ColorWheelValue(float r, float g, float b, float master)
    {
        R = r;
        G = g;
        B = b;
        Master = master;
    }

    public static ColorWheelValue CreateDefaultLift() => new(0f, 0f, 0f, 0f);
    public static ColorWheelValue CreateDefaultGamma() => new(0f, 0f, 0f, 0f);
    public static ColorWheelValue CreateDefaultGain() => new(1f, 1f, 1f, 1f);
    public static ColorWheelValue CreateDefaultOffset() => new(0f, 0f, 0f, 0f);

    public ColorWheelValue Clone() => new(R, G, B, Master);
}

public sealed class CurvePoint
{
    public float X { get; set; }
    public float Y { get; set; }

    public CurvePoint() { }

    public CurvePoint(float x, float y)
    {
        X = Math.Clamp(x, 0f, 1f);
        Y = Math.Clamp(y, 0f, 1f);
    }
}

public sealed class ToneCurveChannel
{
    public List<CurvePoint> Points { get; set; } =
    [
        new CurvePoint(0f, 0f),
        new CurvePoint(1f, 1f)
    ];

    public bool IsIdentity =>
        Points.Count == 2 &&
        Math.Abs(Points[0].X) < 1e-4f && Math.Abs(Points[0].Y) < 1e-4f &&
        Math.Abs(Points[1].X - 1f) < 1e-4f && Math.Abs(Points[1].Y - 1f) < 1e-4f;

    /// <summary>
    /// Samples the curve across 256 uniformly spaced positions [0..1] using monotone Fritsch-Carlson cubic Hermite interpolation.
    /// </summary>
    public float[] SampleLut256()
    {
        var result = new float[256];
        var pts = Points
            .Select(p => new CurvePoint(p.X, p.Y))
            .OrderBy(p => p.X)
            .ToList();

        if (pts.Count == 0)
        {
            for (int i = 0; i < 256; i++) result[i] = i / 255f;
            return result;
        }

        if (pts.Count == 1)
        {
            float y = Math.Clamp(pts[0].Y, 0f, 1f);
            Array.Fill(result, y);
            return result;
        }

        // Deduplicate very close X values to keep tangents well-defined
        var clean = new List<CurvePoint> { pts[0] };
        for (int i = 1; i < pts.Count; i++)
        {
            if (pts[i].X - clean[^1].X > 0.001f)
                clean.Add(pts[i]);
            else
                clean[^1] = pts[i];
        }

        int n = clean.Count;
        if (n == 1)
        {
            Array.Fill(result, clean[0].Y);
            return result;
        }

        var d = new float[n - 1];
        var m = new float[n];
        for (int i = 0; i < n - 1; i++)
        {
            float dx = Math.Max(1e-5f, clean[i + 1].X - clean[i].X);
            d[i] = (clean[i + 1].Y - clean[i].Y) / dx;
        }

        m[0] = d[0];
        m[n - 1] = d[n - 2];
        for (int i = 1; i < n - 1; i++)
        {
            if (d[i - 1] * d[i] <= 0f)
            {
                m[i] = 0f;
            }
            else
            {
                m[i] = (d[i - 1] + d[i]) * 0.5f;
            }
        }

        // Fritsch-Carlson monotonicity constraint
        for (int i = 0; i < n - 1; i++)
        {
            if (Math.Abs(d[i]) < 1e-6f)
            {
                m[i] = 0f;
                m[i + 1] = 0f;
            }
            else
            {
                float alpha = m[i] / d[i];
                float beta = m[i + 1] / d[i];
                float s = alpha * alpha + beta * beta;
                if (s > 9f)
                {
                    float tau = 3f / MathF.Sqrt(s);
                    m[i] = tau * alpha * d[i];
                    m[i + 1] = tau * beta * d[i];
                }
            }
        }

        for (int i = 0; i < 256; i++)
        {
            float x = i / 255f;
            if (x <= clean[0].X)
            {
                result[i] = clean[0].Y;
                continue;
            }
            if (x >= clean[n - 1].X)
            {
                result[i] = clean[n - 1].Y;
                continue;
            }

            int seg = 0;
            while (seg < n - 2 && x > clean[seg + 1].X) seg++;

            float x0 = clean[seg].X;
            float x1 = clean[seg + 1].X;
            float h = Math.Max(1e-5f, x1 - x0);
            float t = (x - x0) / h;
            float t2 = t * t;
            float t3 = t2 * t;

            float h00 = 2f * t3 - 3f * t2 + 1f;
            float h10 = t3 - 2f * t2 + t;
            float h01 = -2f * t3 + 3f * t2;
            float h11 = t3 - t2;

            float y = h00 * clean[seg].Y + h10 * h * m[seg] + h01 * clean[seg + 1].Y + h11 * h * m[seg + 1];
            result[i] = Math.Clamp(y, 0f, 1f);
        }

        return result;
    }

    public ToneCurveChannel Clone() => new()
    {
        Points = Points.Select(p => new CurvePoint(p.X, p.Y)).ToList()
    };
}

public sealed class ToneCurves
{
    public ToneCurveChannel Luma { get; set; } = new();
    public ToneCurveChannel Red { get; set; } = new();
    public ToneCurveChannel Green { get; set; } = new();
    public ToneCurveChannel Blue { get; set; } = new();

    public bool IsIdentity => Luma.IsIdentity && Red.IsIdentity && Green.IsIdentity && Blue.IsIdentity;

    public ToneCurves Clone() => new()
    {
        Luma = Luma.Clone(),
        Red = Red.Clone(),
        Green = Green.Clone(),
        Blue = Blue.Clone()
    };
}

public enum HslColorBand
{
    Reds = 0,
    Yellows = 1,
    Greens = 2,
    Cyans = 3,
    Blues = 4,
    Magentas = 5
}

public sealed class HslBandAdjustment
{
    public float HueShiftDeg { get; set; }
    public float Saturation { get; set; }
    public float Luminance { get; set; }

    public HslBandAdjustment Clone() => new()
    {
        HueShiftDeg = HueShiftDeg,
        Saturation = Saturation,
        Luminance = Luminance
    };
}

public sealed class HslQualifier
{
    public bool Enabled { get; set; }
    public float HueCenterDeg { get; set; } = 30f;
    public float HueWidthDeg { get; set; } = 30f;
    public float SatMin { get; set; } = 0.1f;
    public float SatMax { get; set; } = 1.0f;
    public float LumMin { get; set; } = 0.0f;
    public float LumMax { get; set; } = 1.0f;
    public float Softness { get; set; } = 0.15f;
    public float SpillSuppression { get; set; }

    public HslQualifier Clone() => new()
    {
        Enabled = Enabled,
        HueCenterDeg = HueCenterDeg,
        HueWidthDeg = HueWidthDeg,
        SatMin = SatMin,
        SatMax = SatMax,
        LumMin = LumMin,
        LumMax = LumMax,
        Softness = Softness,
        SpillSuppression = SpillSuppression
    };
}

public sealed class ColorGradeSettings
{
    public bool Enabled { get; set; } = true;

    // Primary Adjustments
    public float Exposure { get; set; }
    public float Contrast { get; set; }
    public float Pivot { get; set; } = 0.435f;
    public float Temperature { get; set; }
    public float Tint { get; set; }
    public float Highlights { get; set; }
    public float Shadows { get; set; }
    public float Whites { get; set; }
    public float Blacks { get; set; }
    public float Saturation { get; set; } = 1.0f;
    public float Vibrance { get; set; }

    // DaVinci 4-Way Color Wheels
    public ColorWheelValue Lift { get; set; } = ColorWheelValue.CreateDefaultLift();
    public ColorWheelValue Gamma { get; set; } = ColorWheelValue.CreateDefaultGamma();
    public ColorWheelValue Gain { get; set; } = ColorWheelValue.CreateDefaultGain();
    public ColorWheelValue Offset { get; set; } = ColorWheelValue.CreateDefaultOffset();

    // Tone Curves (Y / R / G / B)
    public ToneCurves ToneCurves { get; set; } = new();

    // 6-Band HSL + Secondary Qualifier
    public HslBandAdjustment[] HslBands { get; set; } =
    [
        new(), new(), new(), new(), new(), new()
    ];
    public HslQualifier Qualifier { get; set; } = new();

    // Film / Look Finishing & Pro Grain Editor (V9, backward-compatible defaults)
    public float VignetteAmount { get; set; }
    public float VignetteFeather { get; set; } = 0.55f;
    public float VignetteRoundness { get; set; } = 0.5f;
    public string VignetteColorHex { get; set; } = "#000000";

    public float FilmGrainAmount { get; set; }
    public float FilmGrainSize { get; set; } = 1.0f;
    public float FilmGrainRoughness { get; set; } = 0.5f;
    public float FilmGrainShadowWeight { get; set; } = 1.2f;
    public float FilmGrainMidtoneWeight { get; set; } = 1.0f;
    public float FilmGrainHighlightWeight { get; set; } = 0.45f;
    public float FilmGrainChroma { get; set; } = 0.18f;
    public bool FilmGrainAnimated { get; set; } = true;
    public string? FilmGrainPreset { get; set; }

    public float SharpenAmount { get; set; }
    public float ClarityAmount { get; set; }
    public float DehazeAmount { get; set; }
    public float DenoiseAmount { get; set; }
    public float BlackFade { get; set; }
    public float HalationAmount { get; set; }
    public float HalationThreshold { get; set; } = 0.72f;
    public string HalationTintHex { get; set; } = "#FF3B1F";
    public float BloomAmount { get; set; }
    public float BloomThreshold { get; set; } = 0.75f;
    public float ChromaticAberration { get; set; }

    // Split Toning (Color Wheel driven)
    public string SplitShadowColorHex { get; set; } = "#1A3A5C";
    public string SplitHighlightColorHex { get; set; } = "#FFCC88";
    public float SplitShadowStrength { get; set; }
    public float SplitHighlightStrength { get; set; }
    public float SplitBalance { get; set; }

    // 3x3 Channel Mixer (identity = diagonal 1)
    public float ChannelRR { get; set; } = 1f;
    public float ChannelRG { get; set; }
    public float ChannelRB { get; set; }
    public float ChannelGR { get; set; }
    public float ChannelGG { get; set; } = 1f;
    public float ChannelGB { get; set; }
    public float ChannelBR { get; set; }
    public float ChannelBG { get; set; }
    public float ChannelBB { get; set; } = 1f;

    // Multi-Node Serial Corrector (optional secondary/look nodes)
    public List<ColorGradeNode> SerialNodes { get; set; } = [];

    // 3D LUT (.cube)
    public string? LutId { get; set; }
    public float LutIntensity { get; set; } = 1.0f;

    public bool HasProFinishing() =>
        Math.Abs(FilmGrainAmount) > 1e-4f ||
        Math.Abs(HalationAmount) > 1e-4f ||
        Math.Abs(BloomAmount) > 1e-4f ||
        Math.Abs(ChromaticAberration) > 1e-4f ||
        Math.Abs(ClarityAmount) > 1e-4f ||
        Math.Abs(DehazeAmount) > 1e-4f ||
        Math.Abs(BlackFade) > 1e-4f ||
        Math.Abs(SplitShadowStrength) > 1e-4f ||
        Math.Abs(SplitHighlightStrength) > 1e-4f ||
        Math.Abs(VignetteAmount) > 1e-4f && !string.Equals(VignetteColorHex, "#000000", StringComparison.OrdinalIgnoreCase) ||
        Math.Abs(ChannelRR - 1f) > 1e-4f || Math.Abs(ChannelRG) > 1e-4f || Math.Abs(ChannelRB) > 1e-4f ||
        Math.Abs(ChannelGR) > 1e-4f || Math.Abs(ChannelGG - 1f) > 1e-4f || Math.Abs(ChannelGB) > 1e-4f ||
        Math.Abs(ChannelBR) > 1e-4f || Math.Abs(ChannelBG) > 1e-4f || Math.Abs(ChannelBB - 1f) > 1e-4f ||
        SerialNodes.Any(n => n.Enabled && !n.IsNeutral());

    public bool IsNeutral()
    {
        if (!Enabled) return true;
        bool primaryNeutral =
            Math.Abs(Exposure) < 1e-4f &&
            Math.Abs(Contrast) < 1e-4f &&
            Math.Abs(Temperature) < 1e-4f &&
            Math.Abs(Tint) < 1e-4f &&
            Math.Abs(Highlights) < 1e-4f &&
            Math.Abs(Shadows) < 1e-4f &&
            Math.Abs(Whites) < 1e-4f &&
            Math.Abs(Blacks) < 1e-4f &&
            Math.Abs(Saturation - 1f) < 1e-4f &&
            Math.Abs(Vibrance) < 1e-4f &&
            Math.Abs(VignetteAmount) < 1e-4f &&
            Math.Abs(FilmGrainAmount) < 1e-4f &&
            Math.Abs(SharpenAmount) < 1e-4f &&
            Math.Abs(HalationAmount) < 1e-4f &&
            !HasProFinishing() &&
            string.IsNullOrWhiteSpace(LutId);

        bool wheelsNeutral =
            Math.Abs(Lift.R) < 1e-4f && Math.Abs(Lift.G) < 1e-4f && Math.Abs(Lift.B) < 1e-4f && Math.Abs(Lift.Master) < 1e-4f &&
            Math.Abs(Gamma.R) < 1e-4f && Math.Abs(Gamma.G) < 1e-4f && Math.Abs(Gamma.B) < 1e-4f && Math.Abs(Gamma.Master) < 1e-4f &&
            Math.Abs(Gain.R - 1f) < 1e-4f && Math.Abs(Gain.G - 1f) < 1e-4f && Math.Abs(Gain.B - 1f) < 1e-4f && Math.Abs(Gain.Master - 1f) < 1e-4f &&
            Math.Abs(Offset.R) < 1e-4f && Math.Abs(Offset.G) < 1e-4f && Math.Abs(Offset.B) < 1e-4f && Math.Abs(Offset.Master) < 1e-4f;

        bool hslNeutral = HslBands.All(b =>
            Math.Abs(b.HueShiftDeg) < 1e-4f &&
            Math.Abs(b.Saturation) < 1e-4f &&
            Math.Abs(b.Luminance) < 1e-4f);

        return primaryNeutral && wheelsNeutral && hslNeutral && ToneCurves.IsIdentity;
    }

    public ColorGradeSettings Clone() => new()
    {
        Enabled = Enabled,
        Exposure = Exposure,
        Contrast = Contrast,
        Pivot = Pivot,
        Temperature = Temperature,
        Tint = Tint,
        Highlights = Highlights,
        Shadows = Shadows,
        Whites = Whites,
        Blacks = Blacks,
        Saturation = Saturation,
        Vibrance = Vibrance,
        Lift = Lift.Clone(),
        Gamma = Gamma.Clone(),
        Gain = Gain.Clone(),
        Offset = Offset.Clone(),
        ToneCurves = ToneCurves.Clone(),
        HslBands = HslBands.Select(b => b.Clone()).ToArray(),
        Qualifier = Qualifier.Clone(),
        VignetteAmount = VignetteAmount,
        VignetteFeather = VignetteFeather,
        VignetteRoundness = VignetteRoundness,
        VignetteColorHex = VignetteColorHex,
        FilmGrainAmount = FilmGrainAmount,
        FilmGrainSize = FilmGrainSize,
        FilmGrainRoughness = FilmGrainRoughness,
        FilmGrainShadowWeight = FilmGrainShadowWeight,
        FilmGrainMidtoneWeight = FilmGrainMidtoneWeight,
        FilmGrainHighlightWeight = FilmGrainHighlightWeight,
        FilmGrainChroma = FilmGrainChroma,
        FilmGrainAnimated = FilmGrainAnimated,
        FilmGrainPreset = FilmGrainPreset,
        SharpenAmount = SharpenAmount,
        ClarityAmount = ClarityAmount,
        DehazeAmount = DehazeAmount,
        DenoiseAmount = DenoiseAmount,
        BlackFade = BlackFade,
        HalationAmount = HalationAmount,
        HalationThreshold = HalationThreshold,
        HalationTintHex = HalationTintHex,
        BloomAmount = BloomAmount,
        BloomThreshold = BloomThreshold,
        ChromaticAberration = ChromaticAberration,
        SplitShadowColorHex = SplitShadowColorHex,
        SplitHighlightColorHex = SplitHighlightColorHex,
        SplitShadowStrength = SplitShadowStrength,
        SplitHighlightStrength = SplitHighlightStrength,
        SplitBalance = SplitBalance,
        ChannelRR = ChannelRR, ChannelRG = ChannelRG, ChannelRB = ChannelRB,
        ChannelGR = ChannelGR, ChannelGG = ChannelGG, ChannelGB = ChannelGB,
        ChannelBR = ChannelBR, ChannelBG = ChannelBG, ChannelBB = ChannelBB,
        SerialNodes = SerialNodes.Select(n => n.Clone()).ToList(),
        LutId = LutId,
        LutIntensity = LutIntensity
    };

    public void Reset()
    {
        var fresh = new ColorGradeSettings();
        Enabled = fresh.Enabled;
        Exposure = fresh.Exposure;
        Contrast = fresh.Contrast;
        Pivot = fresh.Pivot;
        Temperature = fresh.Temperature;
        Tint = fresh.Tint;
        Highlights = fresh.Highlights;
        Shadows = fresh.Shadows;
        Whites = fresh.Whites;
        Blacks = fresh.Blacks;
        Saturation = fresh.Saturation;
        Vibrance = fresh.Vibrance;
        Lift = fresh.Lift;
        Gamma = fresh.Gamma;
        Gain = fresh.Gain;
        Offset = fresh.Offset;
        ToneCurves = fresh.ToneCurves;
        HslBands = fresh.HslBands;
        Qualifier = fresh.Qualifier;
        VignetteAmount = fresh.VignetteAmount;
        VignetteFeather = fresh.VignetteFeather;
        VignetteRoundness = fresh.VignetteRoundness;
        VignetteColorHex = fresh.VignetteColorHex;
        FilmGrainAmount = fresh.FilmGrainAmount;
        FilmGrainSize = fresh.FilmGrainSize;
        FilmGrainRoughness = fresh.FilmGrainRoughness;
        FilmGrainShadowWeight = fresh.FilmGrainShadowWeight;
        FilmGrainMidtoneWeight = fresh.FilmGrainMidtoneWeight;
        FilmGrainHighlightWeight = fresh.FilmGrainHighlightWeight;
        FilmGrainChroma = fresh.FilmGrainChroma;
        FilmGrainAnimated = fresh.FilmGrainAnimated;
        FilmGrainPreset = fresh.FilmGrainPreset;
        SharpenAmount = fresh.SharpenAmount;
        ClarityAmount = fresh.ClarityAmount;
        DehazeAmount = fresh.DehazeAmount;
        DenoiseAmount = fresh.DenoiseAmount;
        BlackFade = fresh.BlackFade;
        HalationAmount = fresh.HalationAmount;
        HalationThreshold = fresh.HalationThreshold;
        HalationTintHex = fresh.HalationTintHex;
        BloomAmount = fresh.BloomAmount;
        BloomThreshold = fresh.BloomThreshold;
        ChromaticAberration = fresh.ChromaticAberration;
        SplitShadowColorHex = fresh.SplitShadowColorHex;
        SplitHighlightColorHex = fresh.SplitHighlightColorHex;
        SplitShadowStrength = fresh.SplitShadowStrength;
        SplitHighlightStrength = fresh.SplitHighlightStrength;
        SplitBalance = fresh.SplitBalance;
        ChannelRR = 1f; ChannelRG = 0f; ChannelRB = 0f;
        ChannelGR = 0f; ChannelGG = 1f; ChannelGB = 0f;
        ChannelBR = 0f; ChannelBG = 0f; ChannelBB = 1f;
        SerialNodes = [];
        LutId = fresh.LutId;
        LutIntensity = fresh.LutIntensity;
    }
}

public sealed class ColorGradeNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Nœud Look";
    public bool Enabled { get; set; } = true;
    public float Mix { get; set; } = 1.0f;
    public float Exposure { get; set; }
    public float Contrast { get; set; }
    public float Saturation { get; set; } = 1.0f;
    public float Temperature { get; set; }
    public float Tint { get; set; }

    public bool IsNeutral() =>
        Math.Abs(Exposure) < 1e-4f && Math.Abs(Contrast) < 1e-4f &&
        Math.Abs(Saturation - 1f) < 1e-4f && Math.Abs(Temperature) < 1e-4f && Math.Abs(Tint) < 1e-4f;

    public ColorGradeNode Clone() => new()
    {
        Id = Id, Name = Name, Enabled = Enabled, Mix = Mix,
        Exposure = Exposure, Contrast = Contrast, Saturation = Saturation, Temperature = Temperature, Tint = Tint
    };
}

/// <summary>Stackable filter instance on a timeline clip (with On/Off toggle and Intensity).</summary>
public sealed class ClipFilterNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string FilterId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public float Intensity { get; set; } = 0.85f;

    public ClipFilterNode Clone() => new()
    {
        Id = Id, FilterId = FilterId, DisplayName = DisplayName, Enabled = Enabled, Intensity = Intensity
    };
}
