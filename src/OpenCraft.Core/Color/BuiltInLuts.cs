using System.Collections.Concurrent;

namespace OpenCraft.Core.Color;

public sealed record BuiltInLutInfo(string Id, string Name, string Category, string Description);

/// <summary>
/// Provides 32 built-in 17x17x17 3D LUTs (8 Pro Camera Log-to-Rec.709 technical LUTs + 24 Cinema/Creative LUTs)
/// plus cached external .cube file loading.
/// </summary>
public static class BuiltInLuts
{
    // Cinema & Creative LUTs (24)
    public const string TealOrangeId = "builtin:teal_orange";
    public const string Kodak2383Id = "builtin:kodak_2383";
    public const string KodakPortra400Id = "builtin:kodak_portra_400";
    public const string KodakGold200Id = "builtin:kodak_gold_200";
    public const string FujiEternaId = "builtin:fuji_eterna";
    public const string FujiVelviaId = "builtin:fuji_velvia";
    public const string Cinestill800TId = "builtin:cinestill_800t";
    public const string NoirBwId = "builtin:noir_bw";
    public const string BwHighContrastId = "builtin:bw_high_contrast";
    public const string BleachBypassId = "builtin:bleach_bypass";
    public const string NeonCyberId = "builtin:neon_cyber";
    public const string PortraWarmId = "builtin:portra_warm";
    public const string NordicColdId = "builtin:nordic_cold";
    public const string VividPopId = "builtin:vivid_pop";
    public const string MatteFadeId = "builtin:matte_fade";
    public const string SepiaClassicId = "builtin:sepia_classic";
    public const string MoodyForestId = "builtin:moody_forest";
    public const string MoodyDarkId = "builtin:moody_dark";
    public const string WarmSunsetId = "builtin:warm_sunset";
    public const string PastelDreamId = "builtin:pastel_dream";
    public const string TokyoNeonId = "builtin:tokyo_neon";
    public const string GoldenHourId = "builtin:golden_hour";
    public const string AnamorphicTealId = "builtin:anamorphic_teal";
    public const string Vintage70sId = "builtin:vintage_70s";

    // Pro Camera Technical Log-to-Rec.709 LUTs (8)
    public const string NikonNLogId = "builtin:nikon_nlog_rec709";
    public const string LeicaLLogId = "builtin:leica_llog_rec709";
    public const string SamsungLogId = "builtin:samsung_log_rec709";
    public const string SonySLog3Id = "builtin:sony_slog3_rec709";
    public const string CanonCLog3Id = "builtin:canon_clog3_rec709";
    public const string AppleLogId = "builtin:apple_log_rec709";
    public const string ArriLogC3Id = "builtin:arri_logc3_rec709";
    public const string DjiDLogMId = "builtin:dji_dlogm_rec709";

    private static readonly ConcurrentDictionary<string, CubeLut3D> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<BuiltInLutInfo> Catalog { get; } =
    [
        // Blockbuster & Cinéma
        new(TealOrangeId, "Teal & Orange Cinema", "Cinéma", "Ombres sarcelle riches et tons chair chauds façon cinéma."),
        new(Kodak2383Id, "Kodak 2383 Print", "Pellicule", "Contraste S-curve argentique, noirs profonds et blancs crémeux."),
        new(KodakPortra400Id, "Kodak Portra 400", "Pellicule", "Tons chair naturels doux, grain subtil et hautes lumières pêche."),
        new(KodakGold200Id, "Kodak Gold 200", "Pellicule", "Ambiance estivale dorée aux jaunes et rouges nostalgiques."),
        new(FujiEternaId, "Fuji Eterna Soft", "Pellicule", "Rendu doux faible contraste avec verts émeraude subtils."),
        new(FujiVelviaId, "Fujifilm Velvia 50", "Paysage", "Saturation intense des verts, bleus profonds et couchers de soleil."),
        new(Cinestill800TId, "CineStill 800T Nuit", "Pellicule", "Tungstène nocturne halation rouge et ombres bleu-cyan."),
        new(AnamorphicTealId, "Anamorphic Teal", "Cinéma", "Contraste cinéma bleu-acier avec pointes ambre anamorphiques."),
        new(BleachBypassId, "Bleach Bypass", "Stylisé", "Traitement sans blanchiment : désaturation argentée et contraste dur."),
        new(MoodyDarkId, "Moody Dark", "Cinéma", "Basses lumières denses, verts sombres et ambiance dramatique."),
        new(NoirBwId, "Noir Cinéma B&W", "Monochrome", "Noir et blanc dramatique haute densité avec micro-contraste."),
        new(BwHighContrastId, "N&B Haut Contraste", "Monochrome", "Noir et blanc street photography tranché façon Leica Monochrom."),
        new(NeonCyberId, "Neon Cyberpunk", "Stylisé", "Séparation magenta/cyan électrique pour scènes nocturnes."),
        new(TokyoNeonId, "Tokyo Neon 2099", "Stylisé", "Rouges néon profonds et ombres indigo saturées."),
        new(PortraWarmId, "Portra Chaud", "Portrait", "Tons chair doux, hautes lumières pêche."),
        new(GoldenHourId, "Golden Hour", "Portrait", "Lumière dorée de fin d'après-midi chaleureuse."),
        new(WarmSunsetId, "Warm Sunset", "Paysage", "Coucher de soleil ambre et ombres violacées."),
        new(NordicColdId, "Nordique Froid", "Paysage", "Bleus désaturés, ambiance hivernale."),
        new(MoodyForestId, "Forêt Sombre", "Paysage", "Verts profonds, ombres froides."),
        new(VividPopId, "Vif Pop", "Vie", "Couleurs franches et contrastées."),
        new(PastelDreamId, "Rêve Pastel", "Vie", "Couleurs aériennes douces, ombres relevées."),
        new(MatteFadeId, "Mat Délavé", "Rétro", "Noirs relevés, contraste doux."),
        new(Vintage70sId, "Vintage 70s", "Rétro", "Teintes chaudes pellicule années 70."),
        new(SepiaClassicId, "Sépia Classique", "Rétro", "Monochrome chaud ancien."),

        // Technical Camera Log -> Rec.709 LUTs
        new(NikonNLogId, "Nikon N-Log → Rec.709", "Caméra Log", "Conversion technique N-Log (Nikon Z8/Z9/Z6 III/Zf) vers Rec.709."),
        new(LeicaLLogId, "Leica L-Log → Rec.709", "Caméra Log", "Conversion technique L-Log (Leica SL3/SL2-S/Q3) vers Rec.709."),
        new(SamsungLogId, "Samsung Log/HLG → Rec.709", "Caméra Log", "Conversion technique Samsung Galaxy S24/S25 Ultra HDR/Log vers Rec.709."),
        new(SonySLog3Id, "Sony S-Log3 → Rec.709", "Caméra Log", "Conversion technique S-Log3 / S-Gamut3.Cine (FX3/FX6/A7S III)."),
        new(CanonCLog3Id, "Canon C-Log3 → Rec.709", "Caméra Log", "Conversion technique Canon Log 3 (EOS R5/R5C/C70)."),
        new(AppleLogId, "Apple Log → Rec.709", "Caméra Log", "Conversion technique Apple Log ProRes (iPhone 15/16 Pro)."),
        new(ArriLogC3Id, "ARRI / BMD Log → Rec.709", "Caméra Log", "Conversion technique LogC3 / Blackmagic Film Gen 5 vers Rec.709."),
        new(DjiDLogMId, "DJI D-Log M / GP-Log", "Caméra Log", "Conversion technique DJI Mavic/Osmo D-Log M et GoPro GP-Log.")
    ];

    public static CubeLut3D? Resolve(string? lutIdOrPath)
    {
        if (string.IsNullOrWhiteSpace(lutIdOrPath))
            return null;

        return Cache.GetOrAdd(lutIdOrPath, key =>
        {
            if (key.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase))
                return BuildProceduralLut(key);
            if (File.Exists(key))
                return CubeLut3D.ParseFile(key);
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
                return (SCurve(r, 0.18f) - 0.10f * shadowW + 0.14f * highW,
                        SCurve(g, 0.15f) + 0.04f * shadowW + 0.02f * highW,
                        SCurve(b, 0.18f) + 0.13f * shadowW - 0.14f * highW);
            }
            case Kodak2383Id:
            {
                float cr = 0.02f + SCurve(r, 0.34f) * 0.97f;
                float cg = 0.015f + SCurve(g, 0.30f) * 0.94f;
                float cb = 0.015f + (SCurve(b, 0.32f) * 0.95f + 0.015f * (1f - luma)) * 0.93f;
                return (cr, cg, cb);
            }
            case KodakPortra400Id:
                return (0.03f + SCurve(r, 0.16f) * 0.96f + 0.03f * luma,
                        0.025f + SCurve(g, 0.14f) * 0.94f,
                        0.035f + SCurve(b, 0.12f) * 0.90f + 0.01f * (1f - luma));
            case KodakGold200Id:
                return (0.02f + SCurve(r, 0.24f) * 1.05f,
                        0.015f + SCurve(g, 0.22f) * 0.99f,
                        0.01f + SCurve(b, 0.18f) * 0.84f);
            case FujiEternaId:
            {
                float lift = 0.04f;
                return (lift + r * 0.90f - 0.02f * (1f - luma),
                        lift + g * 0.92f + 0.02f * luma,
                        lift + b * 0.91f + 0.015f * (1f - luma));
            }
            case FujiVelviaId:
            {
                float cr = luma + (r - luma) * 1.42f;
                float cg = luma + (g - luma) * 1.48f;
                float cb = luma + (b - luma) * 1.40f;
                return (SCurve(cr, 0.36f), SCurve(cg, 0.34f) * 1.02f, SCurve(cb, 0.38f) * 1.03f);
            }
            case Cinestill800TId:
            {
                float sw = 1f - luma;
                return (SCurve(r, 0.28f) + 0.12f * luma * luma - 0.05f * sw,
                        SCurve(g, 0.24f) + 0.03f * sw,
                        SCurve(b, 0.26f) + 0.14f * sw - 0.04f * luma);
            }
            case AnamorphicTealId:
            {
                float sw = MathF.Pow(1f - luma, 1.3f);
                return (SCurve(r, 0.32f) - 0.08f * sw + 0.08f * luma * luma,
                        SCurve(g, 0.28f) + 0.03f * sw,
                        SCurve(b, 0.30f) + 0.11f * sw);
            }
            case NoirBwId:
            {
                float bw = 0.25f * r + 0.62f * g + 0.13f * b;
                float s = SCurve(bw, 0.55f);
                return (s, s, s);
            }
            case BwHighContrastId:
            {
                float bw = 0.30f * r + 0.58f * g + 0.12f * b;
                float s = SCurve(SCurve(bw, 0.65f), 0.35f);
                return (s, s, s);
            }
            case BleachBypassId:
            {
                float s = SCurve(luma, 0.62f);
                return (SCurve(Lerp(r, s, 0.58f), 0.25f),
                        SCurve(Lerp(g, s, 0.58f), 0.25f),
                        SCurve(Lerp(b, s, 0.58f), 0.25f));
            }
            case NeonCyberId:
            {
                float sw = 1f - luma;
                return (SCurve(r, 0.28f) + 0.14f * (r - b) * 0.3f + 0.09f * (1f - g) * luma,
                        SCurve(g, 0.22f) * 0.92f + 0.06f * sw,
                        SCurve(b, 0.30f) + 0.18f * sw + 0.10f * luma);
            }
            case TokyoNeonId:
            {
                float sw = 1f - luma;
                return (SCurve(r, 0.38f) * 1.12f + 0.08f * luma,
                        SCurve(g, 0.30f) * 0.86f,
                        SCurve(b, 0.36f) * 1.08f + 0.14f * sw);
            }
            case PortraWarmId:
                return (0.03f + SCurve(r, 0.12f) * 0.97f + 0.03f * luma,
                        0.02f + SCurve(g, 0.10f) * 0.95f,
                        0.04f + SCurve(b, 0.08f) * 0.88f);
            case GoldenHourId:
                return (SCurve(r, 0.20f) * 1.08f + 0.04f * luma,
                        SCurve(g, 0.18f) * 0.98f + 0.02f * luma,
                        SCurve(b, 0.16f) * 0.82f);
            case WarmSunsetId:
                return (SCurve(r, 0.26f) * 1.10f + 0.05f * (1f - luma),
                        SCurve(g, 0.22f) * 0.92f,
                        SCurve(b, 0.20f) * 0.86f + 0.06f * (1f - luma));
            case NordicColdId:
                return (SCurve(Lerp(r, luma, 0.35f) * 0.92f, 0.18f),
                        SCurve(Lerp(g, luma, 0.30f) * 0.98f, 0.18f),
                        SCurve(Lerp(b, luma, 0.20f) * 1.06f + 0.03f, 0.15f));
            case VividPopId:
                return (SCurve(luma + (r - luma) * 1.35f, 0.30f),
                        SCurve(luma + (g - luma) * 1.35f, 0.30f),
                        SCurve(luma + (b - luma) * 1.35f, 0.30f));
            case PastelDreamId:
                return (0.09f + Lerp(r, luma, 0.25f) * 0.88f + 0.03f,
                        0.09f + Lerp(g, luma, 0.25f) * 0.87f,
                        0.11f + Lerp(b, luma, 0.20f) * 0.88f);
            case MatteFadeId:
                return (0.08f + r * 0.84f, 0.08f + g * 0.83f, 0.10f + b * 0.80f);
            case Vintage70sId:
                return (0.06f + SCurve(r, 0.16f) * 0.96f,
                        0.05f + SCurve(g, 0.18f) * 0.90f,
                        0.04f + SCurve(b, 0.12f) * 0.76f);
            case SepiaClassicId:
            {
                float s = SCurve(luma, 0.2f);
                return (s * 1.07f + 0.04f, s * 0.92f + 0.02f, s * 0.72f);
            }
            case MoodyForestId:
                return (SCurve(r, 0.3f) * 0.9f, SCurve(g, 0.25f) * 1.02f, SCurve(b, 0.3f) * 0.95f + 0.04f * (1f - luma));
            case MoodyDarkId:
                return (MathF.Pow(SCurve(r, 0.38f), 1.18f) * 0.94f,
                        MathF.Pow(SCurve(g, 0.36f), 1.15f) * 0.96f,
                        MathF.Pow(SCurve(b, 0.38f), 1.12f) * 0.98f);

            // Pro Camera Log -> Rec.709 Technical Transforms
            case NikonNLogId:
                return LogToRec709(r, g, b, blackLift: 0.09f, contrast: 0.62f, sat: 1.32f, rMul: 1.02f, gMul: 1.00f, bMul: 0.99f);
            case LeicaLLogId:
                return LogToRec709(r, g, b, blackLift: 0.08f, contrast: 0.58f, sat: 1.28f, rMul: 1.03f, gMul: 0.99f, bMul: 0.98f);
            case SamsungLogId:
                return LogToRec709(r, g, b, blackLift: 0.06f, contrast: 0.52f, sat: 1.22f, rMul: 1.00f, gMul: 1.00f, bMul: 1.01f);
            case SonySLog3Id:
                return LogToRec709(r, g, b, blackLift: 0.11f, contrast: 0.68f, sat: 1.38f, rMul: 1.02f, gMul: 0.99f, bMul: 1.00f);
            case CanonCLog3Id:
                return LogToRec709(r, g, b, blackLift: 0.085f, contrast: 0.56f, sat: 1.26f, rMul: 1.03f, gMul: 1.00f, bMul: 0.97f);
            case AppleLogId:
                return LogToRec709(r, g, b, blackLift: 0.095f, contrast: 0.60f, sat: 1.30f, rMul: 1.01f, gMul: 1.00f, bMul: 1.00f);
            case ArriLogC3Id:
                return LogToRec709(r, g, b, blackLift: 0.10f, contrast: 0.64f, sat: 1.34f, rMul: 1.01f, gMul: 1.01f, bMul: 0.99f);
            case DjiDLogMId:
                return LogToRec709(r, g, b, blackLift: 0.07f, contrast: 0.54f, sat: 1.28f, rMul: 1.00f, gMul: 1.01f, bMul: 1.01f);
            default:
                return (r, g, b);
        }
    }

    private static (float R, float G, float B) LogToRec709(
        float r, float g, float b,
        float blackLift, float contrast, float sat,
        float rMul, float gMul, float bMul)
    {
        float invSpan = 1f / Math.Max(0.2f, 1f - blackLift - 0.04f);
        float nr = SCurve(Math.Clamp((r - blackLift) * invSpan, 0f, 1f), contrast);
        float ng = SCurve(Math.Clamp((g - blackLift) * invSpan, 0f, 1f), contrast);
        float nb = SCurve(Math.Clamp((b - blackLift) * invSpan, 0f, 1f), contrast);
        float y = 0.2126f * nr + 0.7152f * ng + 0.0722f * nb;
        return (
            (y + (nr - y) * sat) * rMul,
            (y + (ng - y) * sat) * gMul,
            (y + (nb - y) * sat) * bMul
        );
    }

    private static float SCurve(float x, float amount)
    {
        float clamped = Math.Clamp(x, 0f, 1f);
        float s = clamped * clamped * (3f - 2f * clamped);
        return clamped + (s - clamped) * amount;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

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
