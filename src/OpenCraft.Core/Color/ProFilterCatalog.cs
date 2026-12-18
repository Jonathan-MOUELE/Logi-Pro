namespace OpenCraft.Core.Color;

public sealed record FilmGrainPresetDefinition(
    string Id,
    string Name,
    string Description,
    float Amount,
    float Size,
    float Roughness,
    float ShadowWeight,
    float MidtoneWeight,
    float HighlightWeight,
    float Chroma);

public sealed record ProFilterPreset(
    string Id,
    string Name,
    string Category,
    string Description,
    ColorGradeSettings Grade);

/// <summary>
/// Pro Filter & Film Grain library for Logi Pro:
/// 168 parametric & LUT-backed filters across 15 categories + 10 Cinema Film Grain presets.
/// Every filter is stackable on TimelineClip.Filters with Enabled toggle + Intensity 0..1.
/// </summary>
public static class ProFilterCatalog
{
    public static IReadOnlyList<string> Categories { get; } =
    [
        "Tous", "Cinéma", "Pellicule", "Portrait", "Paysage", "Voyage", "Food",
        "Vintage", "Noir & Blanc", "Néon & Cyber", "Moody", "Pastel & Vlog",
        "VHS & Analog", "Sci-Fi", "Nuit", "Sport & Action", "Caméra Log"
    ];

    public static IReadOnlyList<FilmGrainPresetDefinition> GrainPresets { get; } =
    [
        new("none", "Aucun grain", "Image propre numérique", 0f, 1f, 0.5f, 1f, 1f, 0.5f, 0.1f),
        new("65mm_imax", "65mm IMAX Fin", "Grain ultra-fin grand format", 0.14f, 0.65f, 0.35f, 0.9f, 0.8f, 0.3f, 0.12f),
        new("35mm_cinema", "35mm Cinéma", "Texture cinéma classique équilibrée", 0.28f, 1.0f, 0.5f, 1.2f, 1.0f, 0.45f, 0.18f),
        new("kodak_500t", "Kodak Vision3 500T", "Pellicule tungstène chaude cinéma", 0.36f, 1.15f, 0.55f, 1.35f, 1.05f, 0.4f, 0.24f),
        new("portra_400", "Kodak Portra 400", "Grain doux portrait peau naturelle", 0.26f, 0.95f, 0.42f, 1.1f, 0.95f, 0.4f, 0.20f),
        new("cinestill_800t", "CineStill 800T", "Grain nuit + halation rouge", 0.42f, 1.25f, 0.6f, 1.4f, 1.1f, 0.55f, 0.28f),
        new("16mm_indie", "16mm Indépendant", "Grain organique marqué docu/clip", 0.52f, 1.65f, 0.68f, 1.5f, 1.15f, 0.5f, 0.22f),
        new("super_8mm", "Super 8mm Rétro", "Gros grain épais pellicule vintage", 0.72f, 2.35f, 0.82f, 1.65f, 1.25f, 0.65f, 0.30f),
        new("trix_400", "Kodak Tri-X 400 N&B", "Grain argentique monochrome contrasté", 0.48f, 1.45f, 0.72f, 1.45f, 1.1f, 0.45f, 0.0f),
        new("ilford_hp5", "Ilford HP5 Plus", "Grain noir & blanc doux reporter", 0.40f, 1.3f, 0.58f, 1.3f, 1.0f, 0.4f, 0.0f),
        new("digital_iso", "Bruit Capteur ISO 6400", "Micro-bruit chroma haute sensibilité", 0.32f, 0.75f, 0.85f, 1.6f, 0.7f, 0.25f, 0.55f)
    ];

    public static IReadOnlyList<ProFilterPreset> Filters { get; } = BuildFilters();

    public static ProFilterPreset? FindById(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : Filters.FirstOrDefault(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<ProFilterPreset> BuildFilters()
    {
        var list = new List<ProFilterPreset>(180);

        // 1. Include all 32 BuiltIn 3D LUTs directly as high-craft filters
        foreach (var lut in BuiltInLuts.Catalog)
        {
            string mappedCat = lut.Category switch
            {
                "Caméra Log" => "Caméra Log",
                "Monochrome" => "Noir & Blanc",
                "Rétro" => "Vintage",
                "Stylisé" => "Néon & Cyber",
                "Vie" => "Pastel & Vlog",
                _ => lut.Category
            };
            list.Add(new ProFilterPreset(
                $"lut_{lut.Id}", lut.Name, mappedCat, lut.Description,
                new ColorGradeSettings { LutId = lut.Id, LutIntensity = 1.0f }));
        }

        void Add(string id, string name, string cat, string desc, Action<ColorGradeSettings> cfg)
        {
            var g = new ColorGradeSettings();
            cfg(g);
            list.Add(new ProFilterPreset(id, name, cat, desc, g));
        }

        // 2. Cinéma (12)
        Add("cin_blockbuster", "Blockbuster IMAX", "Cinéma", "Teal ombres + or peau + contraste riche", g => { g.Contrast = 0.22f; g.SplitShadowColorHex = "#0D4F6B"; g.SplitShadowStrength = 0.34f; g.SplitHighlightColorHex = "#FFB86C"; g.SplitHighlightStrength = 0.28f; g.VignetteAmount = 0.25f; g.ClarityAmount = 0.2f; });
        Add("cin_anamorphic", "Anamorphique Bleu", "Cinéma", "Ombres acier + halation douce", g => { g.Temperature = -14f; g.Contrast = 0.26f; g.HalationAmount = 0.22f; g.HalationTintHex = "#38BDF8"; g.BlackFade = 0.05f; g.VignetteAmount = 0.32f; });
        Add("cin_dune_sand", "Désert Doré", "Cinéma", "Sable chaud + hautes lumières dorées", g => { g.Temperature = 28f; g.Tint = 4f; g.Contrast = 0.18f; g.Saturation = 0.92f; g.SplitHighlightColorHex = "#F59E0B"; g.SplitHighlightStrength = 0.32f; g.BlackFade = 0.06f; });
        Add("cin_thriller", "Thriller Acier", "Cinéma", "Froid désaturé + noirs profonds", g => { g.Temperature = -24f; g.Tint = -6f; g.Saturation = 0.65f; g.Contrast = 0.32f; g.Blacks = -0.18f; g.ClarityAmount = 0.32f; g.VignetteAmount = 0.35f; });
        Add("cin_amber_drama", "Drame Ambre", "Cinéma", "Chaleur intimiste + grain 35mm", g => { g.Temperature = 20f; g.Contrast = 0.16f; g.FilmGrainAmount = 0.26f; g.SplitShadowColorHex = "#2A1F1A"; g.SplitShadowStrength = 0.28f; g.VignetteAmount = 0.28f; });
        Add("cin_emerald_matrix", "Émeraude Urbain", "Cinéma", "Teinte verte cinéma + contraste fort", g => { g.Tint = -28f; g.Temperature = -10f; g.Contrast = 0.28f; g.Saturation = 0.85f; g.SplitShadowColorHex = "#064E3B"; g.SplitShadowStrength = 0.35f; });
        Add("cin_crimson_opera", "Opéra Crimson", "Cinéma", "Rouges riches + ombres velours", g => { g.Contrast = 0.24f; g.Vibrance = 0.22f; g.SplitShadowColorHex = "#3B0A18"; g.SplitShadowStrength = 0.30f; g.HalationAmount = 0.28f; g.VignetteAmount = 0.3f; });
        Add("cin_nordic_ice", "Polar Nordique", "Cinéma", "Bleus glaciaux + clarté nette", g => { g.Temperature = -32f; g.Saturation = 0.72f; g.Contrast = 0.2f; g.DehazeAmount = 0.2f; g.ClarityAmount = 0.24f; });
        Add("cin_french_new_wave", "Nouvelle Vague", "Cinéma", "Couleurs douces Paris 60s", g => { g.Contrast = 0.12f; g.Saturation = 0.82f; g.BlackFade = 0.09f; g.FilmGrainAmount = 0.3f; g.Temperature = 8f; });
        Add("cin_western_dust", "Western Poussière", "Cinéma", "Ocre sec + contraste solaire", g => { g.Temperature = 34f; g.Saturation = 0.78f; g.Contrast = 0.24f; g.BlackFade = 0.08f; g.FilmGrainAmount = 0.32f; g.VignetteAmount = 0.36f; });
        Add("cin_velvet_romance", "Romance Velours", "Cinéma", "Bloom doux + teinte pêche", g => { g.Temperature = 14f; g.Tint = 10f; g.BloomAmount = 0.32f; g.BlackFade = 0.07f; g.Contrast = -0.06f; });
        Add("cin_bleach_silver", "Argentique Bleach", "Cinéma", "Haut contraste métallique désaturé", g => { g.Contrast = 0.42f; g.Saturation = 0.48f; g.ClarityAmount = 0.35f; g.FilmGrainAmount = 0.34f; });

        // 3. Pellicule (12)
        Add("film_kodak_2383", "Kodak 2383 Print", "Pellicule", "Émulsion cinéma référence", g => { g.LutId = "kodak_2383"; g.Contrast = 0.14f; g.FilmGrainAmount = 0.24f; g.HalationAmount = 0.18f; });
        Add("film_portra_160", "Portra 160 Doux", "Pellicule", "Tons chair naturels + ombres propres", g => { g.Temperature = 10f; g.Tint = 4f; g.Contrast = -0.04f; g.Saturation = 0.94f; g.FilmGrainAmount = 0.18f; g.BlackFade = 0.05f; });
        Add("film_portra_800", "Portra 800 Chaud", "Pellicule", "Grain riche + chaleur dorée", g => { g.Temperature = 18f; g.Contrast = 0.1f; g.Vibrance = 0.18f; g.FilmGrainAmount = 0.36f; g.FilmGrainSize = 1.25f; });
        Add("film_ektar_100", "Kodak Ektar 100", "Pellicule", "Saturation vive + micro-grain", g => { g.Saturation = 1.26f; g.Vibrance = 0.24f; g.Contrast = 0.18f; g.Temperature = 12f; g.FilmGrainAmount = 0.14f; });
        Add("film_fuji_pro400h", "Fuji Pro 400H", "Pellicule", "Verts menthe + hautes lumières aériennes", g => { g.Tint = -10f; g.Temperature = -6f; g.Highlights = 0.15f; g.BlackFade = 0.06f; g.FilmGrainAmount = 0.24f; });
        Add("film_fuji_superia", "Fuji Superia 400", "Pellicule", "Contraste nerveux + ombres émeraude", g => { g.SplitShadowColorHex = "#0F3D34"; g.SplitShadowStrength = 0.26f; g.Contrast = 0.18f; g.FilmGrainAmount = 0.3f; });
        Add("film_fuji_provia", "Fuji Provia 100F", "Pellicule", "Diapositive fidèle + bleus purs", g => { g.Temperature = -8f; g.Contrast = 0.2f; g.Saturation = 1.15f; g.ClarityAmount = 0.18f; });
        Add("film_fuji_astia", "Fuji Astia Soft", "Pellicule", "Diapo douce idéale peau", g => { g.Contrast = -0.05f; g.Temperature = 8f; g.BloomAmount = 0.18f; g.Saturation = 1.06f; });
        Add("film_cinestill_50d", "CineStill 50D", "Pellicule", "Lumière du jour + halation subtile", g => { g.Temperature = 6f; g.Contrast = 0.14f; g.HalationAmount = 0.26f; g.FilmGrainAmount = 0.16f; });
        Add("film_cinestill_800", "CineStill 800T Halo", "Pellicule", "Nuit tungstène + halo rouge cinéma", g => { g.Temperature = -20f; g.HalationAmount = 0.45f; g.HalationTintHex = "#FF2A1A"; g.FilmGrainAmount = 0.38f; g.Contrast = 0.2f; });
        Add("film_agfa_vista", "Agfa Vista 200", "Pellicule", "Rouges vibrants + grain nostalgique", g => { g.Temperature = 14f; g.Tint = 8f; g.Saturation = 1.18f; g.FilmGrainAmount = 0.32f; g.BlackFade = 0.06f; });
        Add("film_lomochrome", "LomoChrome Purple", "Pellicule", "Inversion magenta créative", g => { g.Tint = 48f; g.Contrast = 0.2f; g.SplitShadowColorHex = "#4C1D95"; g.SplitShadowStrength = 0.35f; g.FilmGrainAmount = 0.34f; });

        // 4. Portrait (12)
        Add("prt_glamour_glow", "Glamour Doux", "Portrait", "Bloom soyeux + teint lumineux", g => { g.Exposure = 0.18f; g.BloomAmount = 0.3f; g.Temperature = 10f; g.Contrast = -0.05f; g.Vibrance = 0.12f; });
        Add("prt_editorial", "Éditorial Vogue", "Portrait", "Contraste net + couleurs maîtrisées", g => { g.Contrast = 0.22f; g.Saturation = 0.88f; g.ClarityAmount = 0.2f; g.VignetteAmount = 0.22f; });
        Add("prt_warm_skin", "Teint Doré", "Portrait", "Chaleur soleil sur peau", g => { g.Temperature = 18f; g.Tint = 5f; g.Shadows = 0.15f; g.Vibrance = 0.16f; });
        Add("prt_clean_studio", "Studio Propre", "Portrait", "Blancs nets + rendu fidèle", g => { g.Exposure = 0.12f; g.Whites = 0.15f; g.Contrast = 0.1f; g.ClarityAmount = 0.12f; });
        Add("prt_porcelain", "Porcelaine Froid", "Portrait", "Haute clé lumineuse douce", g => { g.Exposure = 0.28f; g.Temperature = -12f; g.Saturation = 0.84f; g.Contrast = -0.08f; });
        Add("prt_bronze", "Bronze Été", "Portrait", "Bronzage chaud + contraste ambre", g => { g.Temperature = 26f; g.Contrast = 0.16f; g.Saturation = 1.12f; g.SplitHighlightColorHex = "#F59E0B"; g.SplitHighlightStrength = 0.22f; });
        Add("prt_intimate", "Intime Basse Lum.", "Portrait", "Ombres douces + grain fin", g => { g.Exposure = -0.15f; g.Contrast = 0.18f; g.FilmGrainAmount = 0.24f; g.VignetteAmount = 0.38f; });
        Add("prt_rose_beauty", "Beauté Rosée", "Portrait", "Teinte rose délicate + bloom", g => { g.Tint = 16f; g.BloomAmount = 0.25f; g.Exposure = 0.14f; g.BlackFade = 0.05f; });
        Add("prt_street_raw", "Portrait Rue", "Portrait", "Clarté punchy + grain reporter", g => { g.ClarityAmount = 0.32f; g.Contrast = 0.24f; g.Saturation = 0.86f; g.FilmGrainAmount = 0.28f; });
        Add("prt_peach_cream", "Pêche & Crème", "Portrait", "Tons pastel doux + ombres relevées", g => { g.Temperature = 14f; g.Shadows = 0.22f; g.BlackFade = 0.08f; g.Saturation = 0.92f; });
        Add("prt_dramatic_key", "Clair-Obscur", "Portrait", "Contraste dramatique + vignette forte", g => { g.Contrast = 0.36f; g.Blacks = -0.22f; g.VignetteAmount = 0.5f; g.ClarityAmount = 0.28f; });
        Add("prt_fresh_natural", "Naturel Frais", "Portrait", "Équilibre parfait sans excès", g => { g.Contrast = 0.08f; g.Vibrance = 0.14f; g.Shadows = 0.1f; g.Highlights = -0.08f; });

        // 5. Paysage (10)
        Add("lnd_alpine_crisp", "Alpin Cristal", "Paysage", "Ciels profonds + dehaze + netteté", g => { g.DehazeAmount = 0.3f; g.ClarityAmount = 0.26f; g.Temperature = -8f; g.Vibrance = 0.26f; g.Contrast = 0.18f; });
        Add("lnd_golden_ridge", "Crête Dorée", "Paysage", "Coucher de soleil montagne", g => { g.Temperature = 30f; g.Tint = 8f; g.Vibrance = 0.3f; g.Highlights = -0.18f; g.BloomAmount = 0.22f; });
        Add("lnd_emerald_forest", "Forêt Émeraude", "Paysage", "Verts profonds + brume douce", g => { g.Tint = -16f; g.Temperature = -6f; g.Contrast = 0.16f; g.Shadows = 0.12f; g.VignetteAmount = 0.24f; });
        Add("lnd_ocean_azure", "Océan Azur", "Paysage", "Bleus tropicaux lumineux", g => { g.Temperature = -16f; g.Vibrance = 0.34f; g.DehazeAmount = 0.2f; g.Contrast = 0.14f; });
        Add("lnd_autumn_amber", "Automne Cuivré", "Paysage", "Feuillages orange et or", g => { g.Temperature = 28f; g.Saturation = 1.2f; g.Contrast = 0.18f; g.SplitHighlightColorHex = "#F97316"; g.SplitHighlightStrength = 0.25f; });
        Add("lnd_misty_morning", "Brume Matinale", "Paysage", "Douceur laiteuse + tons froids", g => { g.Temperature = -12f; g.BlackFade = 0.12f; g.Contrast = -0.1f; g.BloomAmount = 0.24f; });
        Add("lnd_volcanic", "Volcanique Sombre", "Paysage", "Noirs profonds + clarté roche", g => { g.Exposure = -0.22f; g.Contrast = 0.34f; g.ClarityAmount = 0.38f; g.Saturation = 0.72f; });
        Add("lnd_desert_mirage", "Mirage Sahara", "Paysage", "Chaleur extrême + contraste sec", g => { g.Temperature = 38f; g.Contrast = 0.22f; g.DehazeAmount = 0.25f; g.Saturation = 1.08f; });
        Add("lnd_drone_vivid", "Drone 4K Vif", "Paysage", "Correction voile atmosphérique + pop", g => { g.DehazeAmount = 0.36f; g.Contrast = 0.2f; g.Vibrance = 0.32f; g.ClarityAmount = 0.22f; });
        Add("lnd_storm_epic", "Orage Épique", "Paysage", "Nuages dramatiques + bleu ardoise", g => { g.Temperature = -20f; g.Contrast = 0.35f; g.ClarityAmount = 0.36f; g.DehazeAmount = 0.32f; g.VignetteAmount = 0.35f; });

        // 6. Voyage (10)
        Add("trv_tokyo_neon", "Tokyo Nuit", "Voyage", "Cyan + magenta néons Japon", g => { g.SplitShadowColorHex = "#0E7490"; g.SplitShadowStrength = 0.35f; g.SplitHighlightColorHex = "#EC4899"; g.SplitHighlightStrength = 0.28f; g.Contrast = 0.22f; g.HalationAmount = 0.28f; });
        Add("trv_paris_cafe", "Café Parisien", "Voyage", "Chaleur bistro + grain fin", g => { g.Temperature = 16f; g.BlackFade = 0.07f; g.FilmGrainAmount = 0.22f; g.Contrast = 0.1f; });
        Add("trv_bali_tropic", "Bali Tropical", "Voyage", "Turquoise + verts riches", g => { g.Tint = -10f; g.Vibrance = 0.32f; g.Exposure = 0.12f; g.Shadows = 0.18f; });
        Add("trv_iceland_slate", "Islande Minéral", "Voyage", "Bleu gris + contraste dramatique", g => { g.Temperature = -22f; g.Saturation = 0.76f; g.Contrast = 0.26f; g.ClarityAmount = 0.28f; });
        Add("trv_california", "Californie Sun", "Voyage", "Soleil doré + ombres ouvertes", g => { g.Temperature = 22f; g.Exposure = 0.16f; g.Shadows = 0.22f; g.BloomAmount = 0.2f; });
        Add("trv_mediterranean", "Méditerranée", "Voyage", "Blancs éclatants + mer bleue", g => { g.Whites = 0.2f; g.Temperature = -6f; g.Vibrance = 0.28f; g.Contrast = 0.14f; });
        Add("trv_morocco", "Marrakech Ocre", "Voyage", "Terre cuite + épices chaudes", g => { g.Temperature = 30f; g.Tint = 8f; g.Contrast = 0.18f; g.Saturation = 1.16f; });
        Add("trv_nyc_grit", "New York Street", "Voyage", "Béton urbain + contraste fort", g => { g.Contrast = 0.28f; g.ClarityAmount = 0.32f; g.Saturation = 0.84f; g.VignetteAmount = 0.26f; });
        Add("trv_kyoto_zen", "Kyoto Zen", "Voyage", "Teintes équilibrées + calme", g => { g.Contrast = 0.08f; g.Saturation = 0.9f; g.Temperature = 6f; g.BlackFade = 0.06f; });
        Add("trv_santorini", "Santorin Blanc", "Voyage", "Contraste lumineux + azur pur", g => { g.Exposure = 0.2f; g.Temperature = -14f; g.Vibrance = 0.28f; g.DehazeAmount = 0.18f; });

        // 7. Food (8)
        Add("fd_gourmet_warm", "Gourmet Chaud", "Food", "Appétissant + textures nettes", g => { g.Temperature = 16f; g.Vibrance = 0.26f; g.ClarityAmount = 0.24f; g.Contrast = 0.14f; });
        Add("fd_fresh_organic", "Frais & Bio", "Food", "Légumes éclatants + blancs purs", g => { g.Exposure = 0.18f; g.Vibrance = 0.3f; g.Whites = 0.16f; g.ClarityAmount = 0.18f; });
        Add("fd_dark_bistro", "Bistrot Sombre", "Food", "Clair-obscur gastronomique", g => { g.Exposure = -0.14f; g.Contrast = 0.26f; g.VignetteAmount = 0.42f; g.Temperature = 12f; });
        Add("fd_coffee_roast", "Café Torréfié", "Food", "Tons moka + contraste riche", g => { g.Temperature = 22f; g.Contrast = 0.22f; g.BlackFade = 0.08f; g.SplitShadowColorHex = "#3B2314"; g.SplitShadowStrength = 0.3f; });
        Add("fd_pastry_bright", "Pâtisserie Clair", "Food", "Lumineux + teinte crème", g => { g.Exposure = 0.24f; g.Temperature = 10f; g.Shadows = 0.2f; g.BloomAmount = 0.18f; });
        Add("fd_street_spicy", "Street Food Pop", "Food", "Couleurs vives + punch", g => { g.Saturation = 1.24f; g.Contrast = 0.22f; g.ClarityAmount = 0.26f; });
        Add("fd_sushi_clean", "Minimal Japon", "Food", "Couleurs neutres haute précision", g => { g.Contrast = 0.12f; g.ClarityAmount = 0.2f; g.Temperature = -4f; g.Vibrance = 0.18f; });
        Add("fd_wine_cellar", "Cave à Vin", "Food", "Bordeaux profond + ambre doux", g => { g.Temperature = 14f; g.Tint = 10f; g.Contrast = 0.24f; g.VignetteAmount = 0.38f; });

        // 8. Vintage (10)
        Add("vnt_polaroid_70", "Polaroid 1970", "Vintage", "Noirs délavés + teinte jaune/vert", g => { g.BlackFade = 0.16f; g.Temperature = 18f; g.Tint = -10f; g.VignetteAmount = 0.34f; g.FilmGrainAmount = 0.32f; });
        Add("vnt_sepia_gold", "Sépia Doré", "Vintage", "Monochrome chaud archive", g => { g.Saturation = 0.22f; g.Temperature = 42f; g.BlackFade = 0.1f; g.FilmGrainAmount = 0.36f; g.VignetteAmount = 0.38f; });
        Add("vnt_kodachrome", "Kodachrome 64", "Vintage", "Couleurs icônes 70s", g => { g.Contrast = 0.24f; g.Temperature = 16f; g.Saturation = 1.14f; g.SplitShadowColorHex = "#1E3A3A"; g.SplitShadowStrength = 0.24f; g.FilmGrainAmount = 0.28f; });
        Add("vnt_faded_memory", "Souvenir Délavé", "Vintage", "Contraste doux + brume rétro", g => { g.BlackFade = 0.2f; g.Contrast = -0.12f; g.Saturation = 0.72f; g.Temperature = 12f; });
        Add("vnt_retro_80s", "Rétro 1984", "Vintage", "Halation chaude + grain 16mm", g => { g.Temperature = 16f; g.Tint = 12f; g.HalationAmount = 0.3f; g.FilmGrainAmount = 0.4f; g.BlackFade = 0.08f; });
        Add("vnt_super8_home", "Super 8 Famille", "Vintage", "Gros grain + vignette forte", g => { g.FilmGrainAmount = 0.6f; g.FilmGrainSize = 2.1f; g.VignetteAmount = 0.48f; g.Temperature = 24f; g.BlackFade = 0.12f; });
        Add("vnt_brownie", "Chambre 1950", "Vintage", "Tons brun chocolat anciens", g => { g.Saturation = 0.38f; g.Temperature = 30f; g.Contrast = 0.18f; g.BlackFade = 0.14f; g.FilmGrainAmount = 0.42f; });
        Add("vnt_teal_retro", "Rétro Menthe", "Vintage", "Ombres cyan vintage + crème", g => { g.SplitShadowColorHex = "#115E59"; g.SplitShadowStrength = 0.34f; g.SplitHighlightColorHex = "#FDE68A"; g.SplitHighlightStrength = 0.28f; g.BlackFade = 0.12f; });
        Add("vnt_sunburn", "Pellicule Brûlée", "Vintage", "Chaleur intense + halation rouge", g => { g.Temperature = 36f; g.HalationAmount = 0.42f; g.BlackFade = 0.1f; g.VignetteAmount = 0.32f; });
        Add("vnt_antique_card", "Carte Postale", "Vintage", "Doux + désaturé + bords sombres", g => { g.Saturation = 0.62f; g.Temperature = 20f; g.VignetteAmount = 0.4f; g.FilmGrainAmount = 0.26f; });

        // 9. Noir & Blanc (10)
        Add("bw_leica_mono", "Leica Monochrom", "Noir & Blanc", "Micro-contraste tonal riche", g => { g.Saturation = 0f; g.Contrast = 0.26f; g.ClarityAmount = 0.28f; g.FilmGrainAmount = 0.16f; g.FilmGrainChroma = 0f; });
        Add("bw_noir_cinema", "Film Noir 1940", "Noir & Blanc", "Noirs denses + vignette dramatique", g => { g.Saturation = 0f; g.Contrast = 0.44f; g.Blacks = -0.25f; g.VignetteAmount = 0.52f; g.FilmGrainAmount = 0.36f; g.FilmGrainChroma = 0f; });
        Add("bw_trix_street", "Tri-X 400 Street", "Noir & Blanc", "Grain argentique pur reportage", g => { g.Saturation = 0f; g.Contrast = 0.3f; g.FilmGrainAmount = 0.48f; g.FilmGrainSize = 1.45f; g.FilmGrainChroma = 0f; });
        Add("bw_hp5_soft", "Ilford HP5 Doux", "Noir & Blanc", "Gris riches + ombres ouvertes", g => { g.Saturation = 0f; g.Contrast = 0.14f; g.Shadows = 0.18f; g.BlackFade = 0.08f; g.FilmGrainAmount = 0.34f; g.FilmGrainChroma = 0f; });
        Add("bw_high_key", "Haute Clé Studio", "Noir & Blanc", "Blancs lumineux mode", g => { g.Saturation = 0f; g.Exposure = 0.32f; g.Whites = 0.22f; g.Contrast = 0.12f; });
        Add("bw_selenium", "Tirage Sélénium", "Noir & Blanc", "N&B virage froid galerie", g => { g.Saturation = 0f; g.Contrast = 0.26f; g.SplitShadowColorHex = "#1E293B"; g.SplitShadowStrength = 0.28f; g.FilmGrainAmount = 0.22f; g.FilmGrainChroma = 0f; });
        Add("bw_platinum", "Platine Doux", "Noir & Blanc", "Hautes lumières veloutées", g => { g.Saturation = 0f; g.Contrast = 0.08f; g.BlackFade = 0.1f; g.SplitHighlightColorHex = "#E7E5E4"; g.SplitHighlightStrength = 0.2f; });
        Add("bw_infra", "Infrarouge", "Noir & Blanc", "Ciels noirs + feuillages blancs", g => { g.Saturation = 0f; g.ChannelRR = 0.1f; g.ChannelGG = 1.4f; g.ChannelBB = -0.5f; g.Contrast = 0.38f; });
        Add("bw_newspaper", "Journal Press", "Noir & Blanc", "Contraste fort + grain dur", g => { g.Saturation = 0f; g.Contrast = 0.5f; g.ClarityAmount = 0.4f; g.FilmGrainAmount = 0.55f; g.FilmGrainChroma = 0f; });
        Add("bw_faded_matte", "Matte Charbon", "Noir & Blanc", "Noirs mats modernes", g => { g.Saturation = 0f; g.BlackFade = 0.18f; g.Contrast = 0.18f; g.VignetteAmount = 0.28f; });

        // 10. Néon & Cyber (10)
        Add("cyb_blade_runner", "Blade Runner 2049", "Néon & Cyber", "Cyan profond + orange néon", g => { g.SplitShadowColorHex = "#083344"; g.SplitShadowStrength = 0.45f; g.SplitHighlightColorHex = "#F97316"; g.SplitHighlightStrength = 0.42f; g.Contrast = 0.28f; g.HalationAmount = 0.35f; });
        Add("cyb_outrun_pink", "Outrun Magenta", "Néon & Cyber", "Rose néon + bleu électrique", g => { g.SplitShadowColorHex = "#1E1B4B"; g.SplitShadowStrength = 0.45f; g.SplitHighlightColorHex = "#F43F5E"; g.SplitHighlightStrength = 0.38f; g.BloomAmount = 0.35f; g.ChromaticAberration = 0.25f; });
        Add("cyb_vaporwave", "Vaporwave 90s", "Néon & Cyber", "Cyan pastel + violet rêveur", g => { g.SplitShadowColorHex = "#3B0764"; g.SplitShadowStrength = 0.38f; g.SplitHighlightColorHex = "#22D3EE"; g.SplitHighlightStrength = 0.34f; g.BlackFade = 0.1f; g.BloomAmount = 0.3f; });
        Add("cyb_acid_lime", "Acide Vert RGB", "Néon & Cyber", "Néon vert gaming + contraste", g => { g.Tint = -36f; g.Vibrance = 0.42f; g.Contrast = 0.3f; g.BloomAmount = 0.28f; });
        Add("cyb_red_alert", "Crimson Néon", "Néon & Cyber", "Rouge laser + noirs profonds", g => { g.SplitShadowColorHex = "#2A0610"; g.SplitShadowStrength = 0.42f; g.SplitHighlightColorHex = "#FF2D46"; g.SplitHighlightStrength = 0.4f; g.HalationAmount = 0.42f; g.Contrast = 0.3f; });
        Add("cyb_electric_blue", "Électrique Cobalt", "Néon & Cyber", "Bleu intense + aberrations", g => { g.Temperature = -38f; g.Vibrance = 0.38f; g.ChromaticAberration = 0.3f; g.BloomAmount = 0.32f; });
        Add("cyb_ultraviolet", "Ultraviolet Club", "Néon & Cyber", "Violet intense + halo", g => { g.Tint = 44f; g.Temperature = -22f; g.BloomAmount = 0.36f; g.Contrast = 0.24f; });
        Add("cyb_hologram", "Hologramme Cyan", "Néon & Cyber", "Dominante cyan futuriste", g => { g.Temperature = -44f; g.Tint = -16f; g.BloomAmount = 0.3f; g.BlackFade = 0.08f; });
        Add("cyb_arcade", "Arcade 80s", "Néon & Cyber", "Saturation forte + bloom CRT", g => { g.Saturation = 1.38f; g.Contrast = 0.26f; g.BloomAmount = 0.34f; g.ChromaticAberration = 0.28f; });
        Add("cyb_hyper_pop", "Hyper Pop", "Néon & Cyber", "Couleurs explosives clips musicaux", g => { g.Saturation = 1.42f; g.Vibrance = 0.35f; g.ClarityAmount = 0.28f; g.HalationAmount = 0.24f; });

        // 11. Moody (10)
        Add("md_dark_forest", "Forêt Sombre", "Moody", "Verts éteints + noirs profonds", g => { g.Exposure = -0.2f; g.Saturation = 0.7f; g.Tint = -14f; g.Contrast = 0.22f; g.VignetteAmount = 0.38f; });
        Add("md_chocolate", "Chocolat Mat", "Moody", "Bruns riches + noirs relevés", g => { g.Temperature = 16f; g.BlackFade = 0.14f; g.Saturation = 0.78f; g.Contrast = 0.2f; g.SplitShadowColorHex = "#2E1C14"; g.SplitShadowStrength = 0.32f; });
        Add("md_rainy_city", "Pluie Urbaine", "Moody", "Asphalte bleu + reflets doux", g => { g.Temperature = -20f; g.Saturation = 0.68f; g.Contrast = 0.24f; g.ClarityAmount = 0.24f; g.VignetteAmount = 0.34f; });
        Add("md_melancholy", "Mélancolie", "Moody", "Teintes froides désaturées", g => { g.Temperature = -16f; g.Saturation = 0.58f; g.BlackFade = 0.12f; g.Contrast = 0.12f; });
        Add("md_obsidian", "Obsidienne", "Moody", "Ombres très sombres + éclat net", g => { g.Exposure = -0.25f; g.Contrast = 0.36f; g.Blacks = -0.24f; g.ClarityAmount = 0.3f; g.VignetteAmount = 0.45f; });
        Add("md_amber_shadow", "Ombre Ambre", "Moody", "Basse lumière bougie", g => { g.Exposure = -0.18f; g.Temperature = 26f; g.Contrast = 0.24f; g.VignetteAmount = 0.44f; g.HalationAmount = 0.22f; });
        Add("md_slate_matte", "Ardoise Mate", "Moody", "Gris bleu minimaliste", g => { g.Temperature = -14f; g.Saturation = 0.64f; g.BlackFade = 0.15f; g.Contrast = 0.16f; });
        Add("md_autumn_gloom", "Automne Sombre", "Moody", "Oranges ternis + brume", g => { g.Temperature = 14f; g.Saturation = 0.74f; g.Exposure = -0.14f; g.VignetteAmount = 0.36f; });
        Add("md_midnight_teal", "Minuit Pétrole", "Moody", "Bleu pétrole profond", g => { g.SplitShadowColorHex = "#0B2938"; g.SplitShadowStrength = 0.42f; g.Exposure = -0.18f; g.Contrast = 0.26f; });
        Add("md_velvet_dark", "Velours Sombre", "Moody", "Contraste feutré luxe", g => { g.Exposure = -0.15f; g.BlackFade = 0.1f; g.Contrast = 0.22f; g.Saturation = 0.82f; g.VignetteAmount = 0.34f; });

        // 12. Pastel & Vlog (10)
        Add("pst_bright_vlog", "Vlog Lumineux", "Pastel & Vlog", "Clair, propre et engageant", g => { g.Exposure = 0.22f; g.Shadows = 0.2f; g.Vibrance = 0.22f; g.Contrast = 0.08f; });
        Add("pst_cotton_candy", "Barbe à Papa", "Pastel & Vlog", "Rose et bleu pastel aérien", g => { g.SplitShadowColorHex = "#93C5FD"; g.SplitShadowStrength = 0.22f; g.SplitHighlightColorHex = "#F9A8D4"; g.SplitHighlightStrength = 0.24f; g.Exposure = 0.2f; g.Contrast = -0.1f; });
        Add("pst_korean_soft", "Coréen Doux", "Pastel & Vlog", "Peau claire + tons menthe/crème", g => { g.Exposure = 0.24f; g.Temperature = -6f; g.BlackFade = 0.08f; g.Saturation = 0.86f; g.BloomAmount = 0.22f; });
        Add("pst_milk_tea", "Thé au Lait", "Pastel & Vlog", "Beige chaud esthétique", g => { g.Temperature = 16f; g.BlackFade = 0.12f; g.Saturation = 0.78f; g.Exposure = 0.12f; });
        Add("pst_matcha", "Matcha Frais", "Pastel & Vlog", "Vert doux + lumière claire", g => { g.Tint = -12f; g.Exposure = 0.16f; g.BlackFade = 0.08f; g.Saturation = 0.88f; });
        Add("pst_lavender", "Lavande Rêve", "Pastel & Vlog", "Lilas délicat + bloom", g => { g.Tint = 18f; g.Temperature = -10f; g.BloomAmount = 0.28f; g.Exposure = 0.18f; });
        Add("pst_summer_peach", "Pêche Été", "Pastel & Vlog", "Lumière joyeuse lifestyle", g => { g.Temperature = 16f; g.Tint = 8f; g.Exposure = 0.18f; g.Vibrance = 0.2f; });
        Add("pst_minimal_white", "Minimal Blanc", "Pastel & Vlog", "Esthétique Apple épurée", g => { g.Exposure = 0.2f; g.Whites = 0.2f; g.Saturation = 0.82f; g.Contrast = 0.06f; });
        Add("pst_youtube_pop", "YouTube Pro", "Pastel & Vlog", "Couleurs nettes et dynamiques", g => { g.Contrast = 0.16f; g.Vibrance = 0.26f; g.ClarityAmount = 0.18f; g.Shadows = 0.12f; });
        Add("pst_tiktok_glow", "TikTok Glow", "Pastel & Vlog", "Éclat viral + peau lissée", g => { g.Exposure = 0.16f; g.BloomAmount = 0.26f; g.Vibrance = 0.28f; g.Contrast = 0.12f; });

        // 13. VHS & Analog (8)
        Add("vhs_1992", "VHS 1992", "VHS & Analog", "Aberration + grain + noirs verts", g => { g.ChromaticAberration = 0.45f; g.FilmGrainAmount = 0.52f; g.BlackFade = 0.14f; g.SplitShadowColorHex = "#14532D"; g.SplitShadowStrength = 0.26f; g.Saturation = 0.82f; });
        Add("vhs_camcorder", "Caméscope Hi8", "VHS & Analog", "Couleurs bande magnétique", g => { g.ChromaticAberration = 0.35f; g.FilmGrainAmount = 0.44f; g.Temperature = 12f; g.Contrast = 0.18f; });
        Add("vhs_late_night", "TV Minuit", "VHS & Analog", "Bleu cathodique + bruit fort", g => { g.Temperature = -28f; g.ChromaticAberration = 0.5f; g.FilmGrainAmount = 0.58f; g.BloomAmount = 0.32f; });
        Add("vhs_damaged", "Cassette Usée", "VHS & Analog", "Délavé + fort grain + halo", g => { g.BlackFade = 0.22f; g.Saturation = 0.65f; g.FilmGrainAmount = 0.65f; g.FilmGrainSize = 1.9f; g.ChromaticAberration = 0.55f; });
        Add("vhs_betamax", "Betamax 80s", "VHS & Analog", "Contraste chaud analogique", g => { g.Temperature = 18f; g.Contrast = 0.24f; g.FilmGrainAmount = 0.38f; g.HalationAmount = 0.28f; });
        Add("vhs_cctv", "Caméra Sécurité", "VHS & Analog", "Vert pâle + contraste sec", g => { g.Saturation = 0.18f; g.Tint = -30f; g.Contrast = 0.32f; g.FilmGrainAmount = 0.5f; g.VignetteAmount = 0.4f; });
        Add("vhs_dv_2002", "MiniDV 2002", "VHS & Analog", "Rendu numérique début 2000", g => { g.Contrast = 0.2f; g.ClarityAmount = 0.25f; g.ChromaticAberration = 0.22f; g.Saturation = 1.08f; });
        Add("vhs_warm_tape", "Bande Chaude", "VHS & Analog", "Douceur analogique lo-fi", g => { g.Temperature = 22f; g.BlackFade = 0.15f; g.BloomAmount = 0.26f; g.FilmGrainAmount = 0.42f; });

        // 14. Sci-Fi (8)
        Add("sci_interstellar", "Espace Profond", "Sci-Fi", "Bleu cosmos + hautes lumières pures", g => { g.Temperature = -24f; g.Contrast = 0.32f; g.Blacks = -0.2f; g.BloomAmount = 0.28f; g.VignetteAmount = 0.36f; });
        Add("sci_mars_colony", "Colonie Mars", "Sci-Fi", "Ocre rouge planétaire", g => { g.Temperature = 44f; g.Tint = 16f; g.Contrast = 0.26f; g.DehazeAmount = 0.22f; });
        Add("sci_alien_bio", "Bio-Luminescent", "Sci-Fi", "Cyan et vert fluorescent", g => { g.SplitShadowColorHex = "#064E3B"; g.SplitShadowStrength = 0.42f; g.SplitHighlightColorHex = "#22D3EE"; g.SplitHighlightStrength = 0.36f; g.BloomAmount = 0.34f; });
        Add("sci_dystopia", "Dystopie Grise", "Sci-Fi", "Béton froid + quasi monochrome", g => { g.Saturation = 0.35f; g.Temperature = -16f; g.Contrast = 0.34f; g.ClarityAmount = 0.36f; });
        Add("sci_quantum", "Quantique Bleu", "Sci-Fi", "Lueur bleue + aberration", g => { g.Temperature = -34f; g.BloomAmount = 0.38f; g.ChromaticAberration = 0.28f; g.Contrast = 0.24f; });
        Add("sci_solar_flare", "Éruption Solaire", "Sci-Fi", "Or brûlant + halation", g => { g.Temperature = 38f; g.HalationAmount = 0.48f; g.BloomAmount = 0.36f; g.Contrast = 0.22f; });
        Add("sci_cryo", "Cryogénie", "Sci-Fi", "Glace chirurgicale + netteté", g => { g.Temperature = -40f; g.Exposure = 0.14f; g.ClarityAmount = 0.3f; g.Saturation = 0.72f; });
        Add("sci_void", "Néant Violet", "Sci-Fi", "Ombres violettes + éclat blanc", g => { g.SplitShadowColorHex = "#2E1065"; g.SplitShadowStrength = 0.48f; g.Contrast = 0.3f; g.VignetteAmount = 0.42f; });

        // 15. Nuit (8)
        Add("ngt_moonlight", "Clair de Lune", "Nuit", "Bleu nocturne + ombres propres", g => { g.Temperature = -30f; g.Exposure = -0.18f; g.Contrast = 0.22f; g.VignetteAmount = 0.36f; });
        Add("ngt_sodium_street", "Lampadaire Nuit", "Nuit", "Ambre urbain + ombres bleu nuit", g => { g.SplitShadowColorHex = "#0F172A"; g.SplitShadowStrength = 0.4f; g.SplitHighlightColorHex = "#F59E0B"; g.SplitHighlightStrength = 0.36f; g.HalationAmount = 0.3f; });
        Add("ngt_club_laser", "Club Nocturne", "Nuit", "Contraste fort + néons", g => { g.Contrast = 0.32f; g.Vibrance = 0.34f; g.BloomAmount = 0.34f; g.HalationAmount = 0.3f; });
        Add("ngt_clean_boost", "Nuit Claire (+EV)", "Nuit", "Rehausse scènes sombres proprement", g => { g.Exposure = 0.48f; g.Shadows = 0.42f; g.Contrast = 0.1f; g.DenoiseAmount = 0.4f; });
        Add("ngt_noir_car", "Drift Minuit", "Nuit", "Feux rouges + asphalte noir", g => { g.Contrast = 0.34f; g.Blacks = -0.22f; g.HalationAmount = 0.42f; g.HalationTintHex = "#FF2D46"; });
        Add("ngt_starry", "Ciel Étoilé", "Nuit", "Dehaze + bleus profonds", g => { g.Temperature = -20f; g.DehazeAmount = 0.34f; g.Contrast = 0.26f; g.ClarityAmount = 0.28f; });
        Add("ngt_aurora", "Aurore Boréale", "Nuit", "Émeraude nocturne + bloom", g => { g.SplitHighlightColorHex = "#10E88A"; g.SplitHighlightStrength = 0.34f; g.SplitShadowColorHex = "#0F172A"; g.SplitShadowStrength = 0.36f; g.BloomAmount = 0.28f; });
        Add("ngt_warm_indoor", "Soirée Intérieur", "Nuit", "Équilibre ampoules chaudes", g => { g.Temperature = -14f; g.Shadows = 0.22f; g.Contrast = 0.12f; g.FilmGrainAmount = 0.2f; });

        // 16. Sport & Action (8)
        Add("spt_gopro_punch", "Action Cam Punch", "Sport & Action", "Clarté + vibrance + contraste", g => { g.Contrast = 0.24f; g.Vibrance = 0.32f; g.ClarityAmount = 0.32f; g.DehazeAmount = 0.22f; });
        Add("spt_motorsport", "Motorsport Acier", "Sport & Action", "Métal net + rouges vifs", g => { g.Contrast = 0.3f; g.ClarityAmount = 0.38f; g.Temperature = -8f; g.Vibrance = 0.24f; g.VignetteAmount = 0.25f; });
        Add("spt_gym_grit", "Fitness Grit", "Sport & Action", "Relief musculaire + ombres fortes", g => { g.Contrast = 0.34f; g.ClarityAmount = 0.45f; g.Saturation = 0.72f; g.VignetteAmount = 0.32f; });
        Add("spt_stadium_hdr", "Stade HDR", "Sport & Action", "Pelouse vive + hautes lumières contrôlées", g => { g.Highlights = -0.25f; g.Shadows = 0.28f; g.Vibrance = 0.32f; g.ClarityAmount = 0.22f; });
        Add("spt_snow_pro", "Ski & Neige", "Sport & Action", "Neige blanche + ciel bleu intense", g => { g.Exposure = 0.18f; g.Highlights = -0.2f; g.Temperature = -12f; g.DehazeAmount = 0.26f; });
        Add("spt_surf_aqua", "Surf & Mer", "Sport & Action", "Turquoise éclatant + soleil", g => { g.Temperature = -6f; g.Vibrance = 0.38f; g.Contrast = 0.18f; g.DehazeAmount = 0.2f; });
        Add("spt_esport_rgb", "Gaming Esports", "Sport & Action", "Contraste agressif + éclat néon", g => { g.Contrast = 0.28f; g.Saturation = 1.28f; g.ClarityAmount = 0.28f; g.BloomAmount = 0.22f; });
        Add("spt_trail_earth", "Trail & Nature", "Sport & Action", "Terre contrastée + verts nets", g => { g.Contrast = 0.22f; g.ClarityAmount = 0.3f; g.Temperature = 8f; g.Vibrance = 0.24f; });

        return list;
    }
}
