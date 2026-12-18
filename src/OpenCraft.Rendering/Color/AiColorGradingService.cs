using OpenCraft.Core.AI;
using OpenCraft.Core.Color;
using SkiaSharp;

namespace OpenCraft.Rendering.Color;

public sealed record AiColorAnalysisReport(
    float MeanLuma,
    float HighlightClipPercent,
    float ShadowCrushPercent,
    float ColorCastWarmth,
    float ColorCastTint,
    float AverageSaturation,
    string DiagnosticSummary,
    string RecommendedLutId,
    ColorGradeSettings SuggestedGrade);

/// <summary>
/// Built-in local AI colorimetry analyzer driven by Presets/AI/ai-color-config.json.
/// Evaluates real pixel luminance, RGB channel balance, clipping, shadow density, and saturation
/// to synthesize studio-grade Lift/Gamma/Gain/Exposure/WB/Vibrance/LUT recommendations completely offline.
/// </summary>
public static class AiColorGradingService
{
    public static AiColorAnalysisReport AnalyzeFrame(SKImage frame, AiColorConfig config, string? styleOverride = null)
    {
        int sw = Math.Min(160, frame.Width);
        int sh = Math.Min(90, frame.Height);
        var info = new SKImageInfo(sw, sh, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bmp = new SKBitmap(info);
        frame.ScalePixels(bmp.PeekPixels(), new SKSamplingOptions(SKFilterMode.Linear));
        var pixels = bmp.Bytes;

        double sumR = 0, sumG = 0, sumB = 0, sumLuma = 0, sumSat = 0;
        double sumLumaSq = 0;
        int clipHi = 0, crushLo = 0;
        int count = sw * sh;

        for (int i = 0; i < pixels.Length; i += 4)
        {
            float r = pixels[i] / 255f;
            float g = pixels[i + 1] / 255f;
            float b = pixels[i + 2] / 255f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float maxC = MathF.Max(r, MathF.Max(g, b));
            float minC = MathF.Min(r, MathF.Min(g, b));
            float sat = maxC > 0.001f ? (maxC - minC) / maxC : 0f;

            sumR += r; sumG += g; sumB += b;
            sumLuma += y; sumLumaSq += y * y;
            sumSat += sat;

            if (y > 0.96f) clipHi++;
            if (y < 0.035f) crushLo++;
        }

        float meanR = (float)(sumR / Math.Max(1, count));
        float meanG = (float)(sumG / Math.Max(1, count));
        float meanB = (float)(sumB / Math.Max(1, count));
        float meanY = (float)(sumLuma / Math.Max(1, count));
        float stdY = MathF.Sqrt(MathF.Max(0f, (float)(sumLumaSq / Math.Max(1, count)) - meanY * meanY));
        float avgSat = (float)(sumSat / Math.Max(1, count));
        float hiPct = 100f * clipHi / Math.Max(1, count);
        float loPct = 100f * crushLo / Math.Max(1, count);

        string wantedStyle = !string.IsNullOrWhiteSpace(styleOverride) ? styleOverride : config.TargetStyle;
        var preset = config.StylePresets.FirstOrDefault(p => p.Id.Equals(wantedStyle, StringComparison.OrdinalIgnoreCase))
                     ?? config.StylePresets.FirstOrDefault()
                     ?? new AiGradingStylePreset("BalancedCinema", "Cinéma Équilibré", 0.46f, 0.14f, 1.06f, 0.12f, BuiltInLuts.Kodak2383Id);

        // Compute targeted exposure, white balance, contrast, and highlight/shadow recovery
        float exposureDelta = Math.Clamp((preset.TargetMidtone - meanY) * 2.1f, -1.35f, 1.35f);
        float warmthCast = meanR - meanB; // positive = too warm, negative = too cold
        float tintCast = meanG - (meanR + meanB) * 0.5f; // positive = green cast
        float tempFix = Math.Clamp(-warmthCast * 95f, -36f, 36f);
        float tintFix = Math.Clamp(-tintCast * 85f, -28f, 28f);

        float contrastFix = stdY < 0.16f
            ? Math.Clamp(0.26f - stdY + preset.ContrastBoost, 0.05f, 0.45f)
            : Math.Clamp(preset.ContrastBoost - (stdY - 0.24f) * 0.6f, -0.15f, 0.35f);

        float hiRecovery = hiPct > config.MaxHighlightClipPercent ? -Math.Clamp(hiPct * 0.04f, 0.12f, 0.55f) : 0.04f;
        float shRecovery = loPct > config.MaxShadowCrushPercent ? Math.Clamp(loPct * 0.025f, 0.08f, 0.42f) : -0.04f;

        float satFix = avgSat < 0.18f
            ? Math.Clamp(preset.TargetSaturation + 0.16f, 0.9f, 1.38f)
            : avgSat > 0.52f ? 0.94f : preset.TargetSaturation;

        bool looksLogFlat = stdY < 0.13f && avgSat < 0.20f && loPct < 0.5f && hiPct < 0.5f;
        string lutId = config.AutoRecommendLut
            ? (looksLogFlat ? BuiltInLuts.NikonNLogId : preset.RecommendedLutId)
            : string.Empty;

        var suggested = new ColorGradeSettings
        {
            Enabled = true,
            Exposure = MathF.Round(exposureDelta, 2),
            Contrast = MathF.Round(contrastFix, 2),
            Temperature = MathF.Round(tempFix, 0),
            Tint = MathF.Round(tintFix, 0),
            Highlights = MathF.Round(hiRecovery, 2),
            Shadows = MathF.Round(shRecovery, 2),
            Saturation = MathF.Round(satFix, 2),
            Vibrance = preset.TargetVibrance,
            LutId = lutId,
            LutIntensity = looksLogFlat ? 0.85f : 0.45f
        };

        string toneNote = looksLogFlat ? "Profil plat/Log détecté"
            : meanY < 0.30f ? "Image sous-exposée"
            : meanY > 0.68f ? "Image surexposée"
            : "Exposition équilibrée";
        string castNote = warmthCast > 0.07f ? "Dominante chaude"
            : warmthCast < -0.07f ? "Dominante froide"
            : "Balance neutre";

        string summary = $"IA Couleur ({preset.DisplayName}) : {toneNote} (Luma {meanY:P0}, HiClip {hiPct:F1}%, Ombres {loPct:F1}%) • {castNote} • Expo {suggested.Exposure:+0.00;-0.00} EV, Temp {suggested.Temperature:+0;-0}, Contraste {suggested.Contrast:+0.00;-0.00}.";

        return new AiColorAnalysisReport(
            meanY, hiPct, loPct, warmthCast, tintCast, avgSat,
            summary, lutId, suggested);
    }
}
