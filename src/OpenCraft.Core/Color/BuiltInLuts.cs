using System.Collections.Concurrent;

namespace OpenCraft.Core.Color;

public sealed record BuiltInLutInfo(string Id, string Name, string Category, string Description);

/// <summary>
/// Provides 6 built-in 17x17x17 procedural 3D cinema LUTs plus cached .cube file loading.
/// </summary>
public static class BuiltInLuts
{
    public const string TealOrangeId = "builtin:teal_orange";
    public const string Kodak2383Id = "builtin:kodak_2383";
    public const string FujiEternaId = "builtin:fuji_eterna";
    public const string NoirBwId = "builtin:noir_bw";
    public const string BleachBypassId = "builtin:bleach_bypass";
    public const string NeonCyberId = "builtin:neon_cyber";
    public const string PortraWarmId = "builtin:portra_warm";
    public const string NordicColdId = "builtin:nordic_cold";
    public const string VividPopId = "builtin:vivid_pop";
    public const string MatteFadeId = "builtin:matte_fade";
    public const string SepiaClassicId = "builtin:sepia_classic";
    public const string MoodyForestId = "builtin:moody_forest";

    private static readonly ConcurrentDictionary<string, CubeLut3D> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<BuiltInLutInfo> Catalog { get; } =
    [
        new(TealOrangeId, "Teal & Orange Cinema", "Blockbuster", "Ombres sarcelle riches et tons chair chauds façon cinéma."),
        new(Kodak2383Id, "Kodak 2383 Film Print", "Pellicule", "Contraste S-curve argentique, noirs profonds et blancs crémeux."),
        new(FujiEternaId, "Fuji Eterna Soft", "Pellicule", "Rendu doux faible contraste avec verts émeraude subtils."),
        new(NoirBwId, "Noir High-Contrast B&W", "Monochrome", "Noir et blanc dramatique haute densité avec micro-contraste."),
        new(BleachBypassId, "Bleach Bypass", "Stylisé", "Traitement sans blanchiment : désaturation argentée et contraste dur."),
        new(NeonCyberId, "Neon Cyberpunk", "Stylisé", "Séparation magenta/cyan électrique pour scènes nocturnes."),
        new(PortraWarmId, "Portra Chaud", "Pellicule", "Tons chair doux, hautes lumières pêche."),
        new(NordicColdId, "Nordique Froid", "Paysage", "Bleus désaturés, ambiance hivernale."),
        new(VividPopId, "Vif Pop", "Vie", "Couleurs franches et contrastées."),
        new(MatteFadeId, "Mat Délavé", "Rétro", "Noirs relevés, contraste doux."),
        new(SepiaClassicId, "Sépia Classique", "Rétro", "Monochrome chaud ancien."),
        new(MoodyForestId, "Forêt Sombre", "Paysage", "Verts profonds, ombres froides.")
    ];

    public static CubeLut3D? Resolve(string? lutIdOrPath)
    {
        if (string.IsNullOrWhiteSpace(lutIdOrPath))
            return null;

        return Cache.GetOrAdd(lutIdOrPath, key =>
        {
            if (key.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase))
            {
                return BuildProceduralLut(key);
            }
            if (File.Exists(key))
            {
                return CubeLut3D.ParseFile(key);
            }
            throw new FileNotFoundException($"LUT '{key}' introuvable.");
        });
    }

    public static CubeLut3D BuildProceduralLut(string id)
    {
        const int size = 17;
        var data = new float[size * size * size * 3];

        for (int b = 0; b < size; b++)
        {
            float fb = b / (float)(size - 1);
            for (int g = 0; g < size; g++)
            {
                float fg = g / (float)(size - 1);
                for (int r = 0; r < size; r++)
                {
                    float fr = r / (float)(size - 1);
                    var (or, og, ob) = TransformSample(id, fr, fg, fb);
                    int idx = ((b * size + g) * size + r) * 3;
                    data[idx] = Math.Clamp(or, 0f, 1f);
                    data[idx + 1] = Math.Clamp(og, 0f, 1f);
                    data[idx + 2] = Math.Clamp(ob, 0f, 1f);
                }
            }
        }

        string title = Catalog.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase))?.Name ?? id;
        return new CubeLut3D(title, size, data);
    }

    private static (float R, float G, float B) TransformSample(string id, float r, float g, float b)
    {
        float luma = 0.2126f * r + 0.7152f * g + 0.0722f * b;

        switch (id.ToLowerInvariant())
        {
            case TealOrangeId:
            {
                float shadowW = MathF.Pow(1f - luma, 1.5f);
                float highW = MathF.Pow(luma, 1.2f);
                float cr = SCurve(r, 0.18f) - 0.10f * shadowW + 0.14f * highW;
                float cg = SCurve(g, 0.15f) + 0.04f * shadowW + 0.02f * highW;
                float cb = SCurve(b, 0.18f) + 0.13f * shadowW - 0.14f * highW;
                return (cr, cg, cb);
            }
            case Kodak2383Id:
            {
                float cr = SCurve(r, 0.34f) * 1.02f;
                float cg = SCurve(g, 0.30f) * 0.99f;
                float cb = SCurve(b, 0.32f) * 0.95f + 0.015f * (1f - luma);
                // Mild warm highlight roll-off
                cr = 0.02f + cr * 0.95f;
                cg = 0.015f + cg * 0.95f;
                cb = 0.015f + cb * 0.93f;
                return (cr, cg, cb);
            }
            case FujiEternaId:
            {
                float lift = 0.04f;
                float cr = lift + r * 0.90f - 0.02f * (1f - luma);
                float cg = lift + g * 0.92f + 0.02f * luma;
                float cb = lift + b * 0.91f + 0.015f * (1f - luma);
                return (cr, cg, cb);
            }
            case NoirBwId:
            {
                float bw = 0.25f * r + 0.62f * g + 0.13f * b;
                float s = SCurve(bw, 0.55f);
                return (s, s, s);
            }
            case BleachBypassId:
            {
                float s = SCurve(luma, 0.62f);
                float cr = Lerp(r, s, 0.58f);
                float cg = Lerp(g, s, 0.58f);
                float cb = Lerp(b, s, 0.58f);
                return (SCurve(cr, 0.25f), SCurve(cg, 0.25f), SCurve(cb, 0.25f));
            }
            case NeonCyberId:
            {
                float shadowW = 1f - luma;
                float cr = SCurve(r, 0.28f) + 0.14f * (r - b) * 0.3f + 0.09f * (1f - g) * luma;
                float cg = SCurve(g, 0.22f) * 0.92f + 0.06f * shadowW;
                float cb = SCurve(b, 0.30f) + 0.18f * shadowW + 0.10f * luma;
                return (cr, cg, cb);
            }
            case PortraWarmId:
                return (0.03f + SCurve(r, 0.12f) * 0.97f + 0.03f * luma, 0.02f + SCurve(g, 0.10f) * 0.95f, 0.04f + SCurve(b, 0.08f) * 0.88f);
            case NordicColdId:
            {
                float cr = Lerp(r, luma, 0.35f) * 0.92f;
                float cg = Lerp(g, luma, 0.30f) * 0.98f;
                float cb = Lerp(b, luma, 0.20f) * 1.06f + 0.03f;
                return (SCurve(cr, 0.18f), SCurve(cg, 0.18f), SCurve(cb, 0.15f));
            }
            case VividPopId:
            {
                float cr = luma + (r - luma) * 1.35f;
                float cg = luma + (g - luma) * 1.35f;
                float cb = luma + (b - luma) * 1.35f;
                return (SCurve(cr, 0.3f), SCurve(cg, 0.3f), SCurve(cb, 0.3f));
            }
            case MatteFadeId:
                return (0.08f + r * 0.84f, 0.08f + g * 0.83f, 0.10f + b * 0.80f);
            case SepiaClassicId:
            {
                float s = SCurve(luma, 0.2f);
                return (s * 1.07f + 0.04f, s * 0.92f + 0.02f, s * 0.72f);
            }
            case MoodyForestId:
            {
                float shadowW = 1f - luma;
                return (SCurve(r, 0.3f) * 0.9f, SCurve(g, 0.25f) * 1.02f, SCurve(b, 0.3f) * 0.95f + 0.04f * shadowW);
            }
            default:
                return (r, g, b);
        }
    }

    private static float SCurve(float x, float amount)
    {
        float clamped = Math.Clamp(x, 0f, 1f);
        float s = clamped * clamped * (3f - 2f * clamped);
        return clamped + (s - clamped) * amount;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>
    /// Writes all built-in procedural 3D LUTs as standard .cube files if missing, so Presets\LUTs is immediately populated and editable.
    /// </summary>
    public static int ExportBuiltInLutsToDirectory(string directory)
    {
        Directory.CreateDirectory(directory);
        int written = 0;
        foreach (var info in Catalog)
        {
            string safeName = info.Id.Replace("builtin:", "", StringComparison.OrdinalIgnoreCase);
            string path = Path.Combine(directory, $"{safeName}.cube");
            if (File.Exists(path)) continue;
            var lut = Resolve(info.Id);
            if (lut != null)
            {
                File.WriteAllText(path, lut.ToCubeString());
                written++;
            }
        }
        return written;
    }

    /// <summary>
    /// Discovers external .cube LUT files inside Presets\LUTs (excluding duplicates of already-exported built-ins unless custom).
    /// </summary>
    public static List<BuiltInLutInfo> DiscoverExternalLuts(string directory)
    {
        var list = new List<BuiltInLutInfo>();
        if (!Directory.Exists(directory)) return list;

        var builtInSlugs = Catalog
            .Select(c => c.Id.Replace("builtin:", "", StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (string file in Directory.EnumerateFiles(directory, "*.cube", SearchOption.AllDirectories))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            if (builtInSlugs.Contains(stem)) continue;
            string name = stem.Replace('_', ' ').Replace('-', ' ');
            list.Add(new BuiltInLutInfo(file, name, "Externe .cube", $"LUT externe ({Path.GetFileName(file)})"));
        }
        return list;
    }
}
