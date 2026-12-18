namespace OpenCraft.Core.Text;

public enum TextAnimationKind
{
    None,
    Fade,
    Typewriter,
    PopBounce,
    SlideUp,
    SlideLeft,
    ZoomIn,
    Glitch,
    LowerThird,
    Karaoke,
    WordPop,
    TrackingIn,
    WaveText,
    BounceText,
    NeonFlicker,
    DecodeHacker,
    RollCredits,
    RevealMask
}

public enum TextAlignKind
{
    Left,
    Center,
    Right
}

/// <summary>
/// Full CapCut / DaVinci / Clipchamp / After Effects typography, outline, shadow, gradient fill, pill box, and 18 text animations.
/// </summary>
public sealed class TextStyleSettings
{
    public string Text { get; set; } = "OPENCRAFT STUDIO";
    public string FontFamily { get; set; } = "Montserrat";
    public float FontSize { get; set; } = 68f;
    public bool Bold { get; set; } = true;
    public bool Italic { get; set; }
    public float LetterSpacing { get; set; }
    public float LineHeight { get; set; } = 1.2f;
    public TextAlignKind Alignment { get; set; } = TextAlignKind.Center;

    public string FillColorHex { get; set; } = "#FFFFFF";
    public string? GradientEndHex { get; set; }

    public string StrokeColorHex { get; set; } = "#000000";
    public float StrokeWidth { get; set; } = 4f;

    public bool ShadowEnabled { get; set; } = true;
    public string ShadowColorHex { get; set; } = "#AA000000";
    public float ShadowOffsetX { get; set; } = 3f;
    public float ShadowOffsetY { get; set; } = 5f;
    public float ShadowBlur { get; set; } = 8f;

    public bool BoxEnabled { get; set; }
    public string BoxColorHex { get; set; } = "#CC141822";
    public float BoxCornerRadius { get; set; } = 14f;
    public float BoxPadding { get; set; } = 20f;

    public TextAnimationKind Animation { get; set; } = TextAnimationKind.PopBounce;
    public double AnimationDurationSec { get; set; } = 0.65;

    public TextStyleSettings Clone() => new()
    {
        Text = Text,
        FontFamily = FontFamily,
        FontSize = FontSize,
        Bold = Bold,
        Italic = Italic,
        LetterSpacing = LetterSpacing,
        LineHeight = LineHeight,
        Alignment = Alignment,
        FillColorHex = FillColorHex,
        GradientEndHex = GradientEndHex,
        StrokeColorHex = StrokeColorHex,
        StrokeWidth = StrokeWidth,
        ShadowEnabled = ShadowEnabled,
        ShadowColorHex = ShadowColorHex,
        ShadowOffsetX = ShadowOffsetX,
        ShadowOffsetY = ShadowOffsetY,
        ShadowBlur = ShadowBlur,
        BoxEnabled = BoxEnabled,
        BoxColorHex = BoxColorHex,
        BoxCornerRadius = BoxCornerRadius,
        BoxPadding = BoxPadding,
        Animation = Animation,
        AnimationDurationSec = AnimationDurationSec
    };

    public static IReadOnlyList<(string Id, string Name, string Category)> PresetCatalog { get; } =
    [
        // Titres & Impact
        ("cinema", "Titre Cinéma", "Titres"),
        ("headline_bold", "Grand Titre", "Titres"),
        ("blockbuster_red", "Affiche Rouge", "Titres"),
        ("documentary_clean", "Documentaire", "Titres"),
        ("impact_slab", "Impact Massif", "Titres"),
        ("sports_banner", "Sport Action", "Titres"),
        // Cinéma & Luxe
        ("gold_luxe", "Or Luxe", "Cinéma & Luxe"),
        ("minimal_serif", "Éditorial Mode", "Cinéma & Luxe"),
        ("vogue_bodoni", "Magazine Haute", "Cinéma & Luxe"),
        ("trailer_epic", "Bande-Annonce", "Cinéma & Luxe"),
        ("credits_roll", "Générique Film", "Cinéma & Luxe"),
        // Sous-titres & Viral (CapCut / TikTok / Reels)
        ("viral_caption", "Sous-titre Viral", "Sous-titres"),
        ("subtitle_clean", "Sous-titre Net", "Sous-titres"),
        ("karaoke_pop", "Karaoké Viral", "Sous-titres"),
        ("word_pop_red", "Mot par Mot", "Sous-titres"),
        ("outline_pop", "Contour Pop", "Sous-titres"),
        ("mrbeast_bold", "Thumbnail Pro", "Sous-titres"),
        // Manuscrit & Vlog (Clipchamp / Lifestyle)
        ("vlog_pacifico", "Vlog Été", "Manuscrit & Vlog"),
        ("wedding_script", "Calligraphie", "Manuscrit & Vlog"),
        ("marker_note", "Feutre Studio", "Manuscrit & Vlog"),
        ("handwritten_caveat", "Carnet Note", "Manuscrit & Vlog"),
        ("brush_kaushan", "Pinceau Art", "Manuscrit & Vlog"),
        // Gaming, Techno & Rétro
        ("neon_glitch", "Néon Glitch", "Gaming & Techno"),
        ("retro_80s", "Rétro 80s", "Gaming & Techno"),
        ("arcade_pixel", "Arcade 8-Bit", "Gaming & Techno"),
        ("cyber_orbitron", "HUD Sci-Fi", "Gaming & Techno"),
        ("hacker_decode", "Code Hacker", "Gaming & Techno"),
        ("horror_creep", "Frisson Ciné", "Gaming & Techno"),
        // Bandeaux & Animés
        ("lower_third", "Bandeau Intervenant", "Bandeaux"),
        ("breaking_tv", "Flash Info TV", "Bandeaux"),
        ("sticker_bubble", "Bulle Sticker", "Bandeaux"),
        ("typewriter", "Machine à écrire", "Animés")
    ];

    public static TextStyleSettings CreatePreset(string presetId) => presetId.ToLowerInvariant() switch
    {
        "headline_bold" => new()
        {
            Text = "GRAND TITRE", FontFamily = "Bebas Neue", FontSize = 104f, Bold = true,
            FillColorHex = "#FFFFFF", StrokeColorHex = "#000000", StrokeWidth = 2f,
            ShadowEnabled = true, ShadowBlur = 16f, Animation = TextAnimationKind.ZoomIn
        },
        "blockbuster_red" => new()
        {
            Text = "PREMIÈRE", FontFamily = "Anton", FontSize = 102f, Bold = true, LetterSpacing = 4f,
            FillColorHex = "#FF2D46", GradientEndHex = "#991B1B", StrokeColorHex = "#FFFFFF", StrokeWidth = 3f,
            ShadowEnabled = true, ShadowBlur = 18f, Animation = TextAnimationKind.TrackingIn
        },
        "documentary_clean" => new()
        {
            Text = "ARCHIVES 2026", FontFamily = "Outfit", FontSize = 68f, Bold = true, LetterSpacing = 6f,
            FillColorHex = "#F8FAFC", StrokeWidth = 0f, ShadowEnabled = true, Animation = TextAnimationKind.RevealMask
        },
        "impact_slab" => new()
        {
            Text = "PUISSANCE", FontFamily = "Alfa Slab One", FontSize = 86f, Bold = true,
            FillColorHex = "#FFFFFF", GradientEndHex = "#CBD5E1", StrokeColorHex = "#0F172A", StrokeWidth = 6f,
            Animation = TextAnimationKind.PopBounce
        },
        "sports_banner" => new()
        {
            Text = "TOP CHRONO", FontFamily = "Russo One", FontSize = 84f, Italic = true,
            FillColorHex = "#FACC15", GradientEndHex = "#F97316", StrokeColorHex = "#111318", StrokeWidth = 6f,
            Animation = TextAnimationKind.SlideLeft
        },
        "gold_luxe" => new()
        {
            Text = "ÉDITION OR", FontFamily = "Cinzel", FontSize = 80f, Bold = true, LetterSpacing = 6f,
            FillColorHex = "#FDE68A", GradientEndHex = "#B45309", StrokeColorHex = "#1C1917", StrokeWidth = 2f,
            Animation = TextAnimationKind.Fade
        },
        "minimal_serif" => new()
        {
            Text = "ÉDITION CINÉMA", FontFamily = "Playfair Display", FontSize = 66f, Bold = false, Italic = true,
            LetterSpacing = 4f, FillColorHex = "#F8FAFC", StrokeWidth = 0f, ShadowEnabled = true, Animation = TextAnimationKind.Fade
        },
        "vogue_bodoni" => new()
        {
            Text = "ATELIER PARIS", FontFamily = "Bodoni Moda", FontSize = 78f, Bold = true, LetterSpacing = 8f,
            FillColorHex = "#FFFFFF", StrokeWidth = 0f, ShadowEnabled = true, Animation = TextAnimationKind.TrackingIn
        },
        "trailer_epic" => new()
        {
            Text = "CET ÉTÉ AU CINÉMA", FontFamily = "Marcellus", FontSize = 60f, LetterSpacing = 12f,
            FillColorHex = "#E2E8F0", GradientEndHex = "#94A3B8", StrokeWidth = 0f, Animation = TextAnimationKind.TrackingIn
        },
        "credits_roll" => new()
        {
            Text = "RÉALISATION\nOPENCRAFT STUDIO\n\nIMAGE & ÉTALONNAGE\nN-LOG / L-LOG", FontFamily = "Cormorant Garamond", FontSize = 48f,
            FillColorHex = "#F8FAFC", StrokeWidth = 0f, ShadowEnabled = true, Animation = TextAnimationKind.RollCredits, AnimationDurationSec = 4.0
        },
        "viral_caption" => new()
        {
            Text = "SOUS-TITRE VIRAL", FontFamily = "Montserrat", FontSize = 64f, Bold = true,
            FillColorHex = "#FFE135", StrokeColorHex = "#000000", StrokeWidth = 7f, ShadowEnabled = true, Animation = TextAnimationKind.PopBounce
        },
        "subtitle_clean" => new()
        {
            Text = "Un sous-titre lisible et propre", FontFamily = "Poppins", FontSize = 46f, Bold = true,
            FillColorHex = "#FFFFFF", StrokeWidth = 0f, BoxEnabled = true, BoxColorHex = "#B3000000",
            BoxCornerRadius = 8f, BoxPadding = 14f, Animation = TextAnimationKind.Fade
        },
        "karaoke_pop" => new()
        {
            Text = "CHAQUE MOT S'ALLUME EN DIRECT", FontFamily = "Rubik", FontSize = 56f, Bold = true,
            FillColorHex = "#FFFFFF", GradientEndHex = "#10E88A", StrokeColorHex = "#090B10", StrokeWidth = 6f,
            Animation = TextAnimationKind.Karaoke, AnimationDurationSec = 2.0
        },
        "word_pop_red" => new()
        {
            Text = "REGARDE ÇA MAINTENANT", FontFamily = "Kanit", FontSize = 68f, Bold = true, Italic = true,
            FillColorHex = "#FFFFFF", StrokeColorHex = "#FF2D46", StrokeWidth = 8f, Animation = TextAnimationKind.WordPop
        },
        "outline_pop" => new()
        {
            Text = "WOW !", FontFamily = "Bangers", FontSize = 110f, Bold = true,
            FillColorHex = "#F472B6", StrokeColorHex = "#FFFFFF", StrokeWidth = 9f, ShadowEnabled = true, Animation = TextAnimationKind.BounceText
        },
        "mrbeast_bold" => new()
        {
            Text = "INCROYABLE !", FontFamily = "Luckiest Guy", FontSize = 98f, Bold = true,
            FillColorHex = "#FACC15", GradientEndHex = "#F59E0B", StrokeColorHex = "#000000", StrokeWidth = 10f,
            Animation = TextAnimationKind.PopBounce
        },
        "vlog_pacifico" => new()
        {
            Text = "Escapade d'été", FontFamily = "Pacifico", FontSize = 78f, Bold = false,
            FillColorHex = "#FEF08A", GradientEndHex = "#FB7185", StrokeColorHex = "#1F2937", StrokeWidth = 3f,
            Animation = TextAnimationKind.WaveText
        },
        "wedding_script" => new()
        {
            Text = "Moments Précieux", FontFamily = "Great Vibes", FontSize = 88f, Bold = false,
            FillColorHex = "#FFF7ED", StrokeWidth = 0f, ShadowEnabled = true, Animation = TextAnimationKind.Fade
        },
        "marker_note" => new()
        {
            Text = "NOTE IMPORTANTE !", FontFamily = "Permanent Marker", FontSize = 68f, Bold = false,
            FillColorHex = "#FFFFFF", StrokeColorHex = "#FF2D46", StrokeWidth = 5f, Animation = TextAnimationKind.PopBounce
        },
        "handwritten_caveat" => new()
        {
            Text = "Jour 03 — Tokyo", FontFamily = "Caveat", FontSize = 80f, Bold = true,
            FillColorHex = "#F8FAFC", StrokeColorHex = "#111827", StrokeWidth = 2f, Animation = TextAnimationKind.Typewriter
        },
        "brush_kaushan" => new()
        {
            Text = "Style Libre", FontFamily = "Kaushan Script", FontSize = 82f, Bold = false,
            FillColorHex = "#38BDF8", GradientEndHex = "#A855F7", StrokeColorHex = "#0F172A", StrokeWidth = 4f,
            Animation = TextAnimationKind.SlideUp
        },
        "neon_glitch" => new()
        {
            Text = "CYBER NIGHT 2026", FontFamily = "Syne", FontSize = 72f, Bold = true,
            FillColorHex = "#38BDF8", GradientEndHex = "#F472B6", StrokeColorHex = "#0F172A", StrokeWidth = 5f,
            Animation = TextAnimationKind.Glitch
        },
        "retro_80s" => new()
        {
            Text = "RETRO WAVE", FontFamily = "Bungee", FontSize = 84f, Italic = true,
            FillColorHex = "#F0ABFC", GradientEndHex = "#22D3EE", StrokeColorHex = "#3B0764", StrokeWidth = 6f,
            Animation = TextAnimationKind.NeonFlicker
        },
        "arcade_pixel" => new()
        {
            Text = "LEVEL UP +99", FontFamily = "Press Start 2P", FontSize = 44f, Bold = false,
            FillColorHex = "#10E88A", StrokeColorHex = "#064E3B", StrokeWidth = 5f, Animation = TextAnimationKind.BounceText
        },
        "cyber_orbitron" => new()
        {
            Text = "SYSTEM ONLINE", FontFamily = "Orbitron", FontSize = 64f, Bold = true, LetterSpacing = 5f,
            FillColorHex = "#2D8CFF", GradientEndHex = "#00E5FF", StrokeColorHex = "#0B1120", StrokeWidth = 3f,
            Animation = TextAnimationKind.NeonFlicker
        },
        "hacker_decode" => new()
        {
            Text = "ACCESS GRANTED // 4K RAW", FontFamily = "Share Tech Mono", FontSize = 50f, Bold = true,
            FillColorHex = "#10E88A", StrokeWidth = 0f, BoxEnabled = true, BoxColorHex = "#D906120B",
            BoxCornerRadius = 6f, BoxPadding = 16f, Animation = TextAnimationKind.DecodeHacker, AnimationDurationSec = 1.6
        },
        "horror_creep" => new()
        {
            Text = "DANS L'OMBRE", FontFamily = "Creepster", FontSize = 94f,
            FillColorHex = "#EF4444", GradientEndHex = "#7F1D1D", StrokeColorHex = "#000000", StrokeWidth = 5f,
            Animation = TextAnimationKind.NeonFlicker
        },
        "lower_third" => new()
        {
            Text = "CLAIRE MARTIN\nDirectrice Artistique", FontFamily = "Space Grotesk", FontSize = 42f, Bold = true,
            Alignment = TextAlignKind.Left, FillColorHex = "#FFFFFF", StrokeWidth = 0f,
            BoxEnabled = true, BoxColorHex = "#D9141822", BoxCornerRadius = 10f, BoxPadding = 18f,
            Animation = TextAnimationKind.LowerThird
        },
        "breaking_tv" => new()
        {
            Text = "FLASH INFO • EN DIRECT", FontFamily = "Barlow", FontSize = 46f, Bold = true,
            Alignment = TextAlignKind.Left, FillColorHex = "#FFFFFF", StrokeWidth = 0f,
            BoxEnabled = true, BoxColorHex = "#E6DC2626", BoxCornerRadius = 6f, BoxPadding = 16f,
            Animation = TextAnimationKind.LowerThird
        },
        "sticker_bubble" => new()
        {
            Text = "ABONNE-TOI", FontFamily = "Fredoka", FontSize = 58f, Bold = true,
            FillColorHex = "#111318", StrokeWidth = 0f, ShadowEnabled = false,
            BoxEnabled = true, BoxColorHex = "#FFFACC15", BoxCornerRadius = 40f, BoxPadding = 22f,
            Animation = TextAnimationKind.PopBounce
        },
        "typewriter" => new()
        {
            Text = "CHAPITRE 01 : LE RÉVEIL", FontFamily = "Special Elite", FontSize = 48f, Bold = false,
            FillColorHex = "#E5E7EB", StrokeWidth = 1f, BoxEnabled = true, BoxColorHex = "#B00B0E14",
            Animation = TextAnimationKind.Typewriter, AnimationDurationSec = 1.4
        },
        _ => new()
        {
            Text = "TITRE CINÉMA", FontFamily = "Montserrat", FontSize = 76f, Bold = true,
            FillColorHex = "#FFFFFF", GradientEndHex = "#FF2D46", StrokeColorHex = "#111318", StrokeWidth = 4f,
            Animation = TextAnimationKind.SlideUp
        }
    };

    public static int ExportPresetsToDirectory(string directory)
    {
        Directory.CreateDirectory(directory);
        int written = 0;
        var opts = new System.Text.Json.JsonSerializerOptions { WriteIndented = true };
        foreach (var entry in PresetCatalog)
        {
            string path = Path.Combine(directory, $"{entry.Id}.json");
            if (File.Exists(path)) continue;
            var payload = new
            {
                entry.Id,
                entry.Name,
                entry.Category,
                Style = CreatePreset(entry.Id)
            };
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(payload, opts));
            written++;
        }
        return written;
    }

    public static List<(string Id, string Name, string Category, TextStyleSettings Style)> LoadCustomPresets(string directory)
    {
        var result = new List<(string, string, string, TextStyleSettings)>();
        if (!Directory.Exists(directory)) return result;
        var builtIn = PresetCatalog.Select(p => p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (string file in Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories))
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                string id = root.TryGetProperty("Id", out var idEl) ? idEl.GetString() ?? Path.GetFileNameWithoutExtension(file) : Path.GetFileNameWithoutExtension(file);
                if (builtIn.Contains(id)) continue;
                string name = root.TryGetProperty("Name", out var nEl) ? nEl.GetString() ?? id : id;
                string cat = root.TryGetProperty("Category", out var cEl) ? cEl.GetString() ?? "Titres" : "Titres";
                if (root.TryGetProperty("Style", out var stEl))
                {
                    var style = System.Text.Json.JsonSerializer.Deserialize<TextStyleSettings>(stEl.GetRawText());
                    if (style != null) result.Add((id, name, cat, style));
                }
            }
            catch { }
        }
        return result;
    }
}
