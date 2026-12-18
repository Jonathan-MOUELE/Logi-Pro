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
    LowerThird
}

public enum TextAlignKind
{
    Left,
    Center,
    Right
}

/// <summary>
/// Full CapCut / After Effects style typography, outline, shadow, pill background, and animation settings.
/// </summary>
public sealed class TextStyleSettings
{
    public string Text { get; set; } = "OPENCRAFT STUDIO";
    public string FontFamily { get; set; } = "Segoe UI";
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
        ("cinema", "Titre Cinéma", "Titres"),
        ("headline_bold", "Grand Titre", "Titres"),
        ("gold_luxe", "Or Luxe", "Titres"),
        ("minimal_serif", "Éditorial", "Titres"),
        ("viral_caption", "Sous-titre Viral", "Sous-titres"),
        ("subtitle_clean", "Sous-titre Net", "Sous-titres"),
        ("outline_pop", "Contour Pop", "Sous-titres"),
        ("lower_third", "Bandeau Intervenant", "Bandeaux"),
        ("sticker_bubble", "Bulle Sticker", "Bandeaux"),
        ("typewriter", "Machine à écrire", "Animés"),
        ("neon_glitch", "Néon Glitch", "Animés"),
        ("retro_80s", "Rétro 80s", "Animés")
    ];

    public static TextStyleSettings CreatePreset(string presetId) => presetId.ToLowerInvariant() switch
    {
        "headline_bold" => new TextStyleSettings
        {
            Text = "GRAND TITRE",
            FontFamily = "Bebas Neue",
            FontSize = 104f,
            Bold = true,
            FillColorHex = "#FFFFFF",
            StrokeColorHex = "#000000",
            StrokeWidth = 2f,
            ShadowEnabled = true,
            ShadowBlur = 16f,
            Animation = TextAnimationKind.ZoomIn
        },
        "gold_luxe" => new TextStyleSettings
        {
            Text = "ÉDITION OR",
            FontFamily = "Cinzel",
            FontSize = 80f,
            Bold = true,
            LetterSpacing = 6f,
            FillColorHex = "#FDE68A",
            GradientEndHex = "#B45309",
            StrokeColorHex = "#1C1917",
            StrokeWidth = 2f,
            Animation = TextAnimationKind.Fade
        },
        "subtitle_clean" => new TextStyleSettings
        {
            Text = "Un sous-titre lisible et propre",
            FontFamily = "Poppins",
            FontSize = 46f,
            Bold = true,
            FillColorHex = "#FFFFFF",
            StrokeWidth = 0f,
            BoxEnabled = true,
            BoxColorHex = "#B3000000",
            BoxCornerRadius = 8f,
            BoxPadding = 14f,
            Animation = TextAnimationKind.Fade
        },
        "outline_pop" => new TextStyleSettings
        {
            Text = "WOW !",
            FontFamily = "Bangers",
            FontSize = 110f,
            Bold = true,
            FillColorHex = "#F472B6",
            StrokeColorHex = "#FFFFFF",
            StrokeWidth = 9f,
            ShadowEnabled = true,
            Animation = TextAnimationKind.PopBounce
        },
        "sticker_bubble" => new TextStyleSettings
        {
            Text = "ABONNE-TOI",
            FontFamily = "Montserrat",
            FontSize = 58f,
            Bold = true,
            FillColorHex = "#111318",
            StrokeWidth = 0f,
            ShadowEnabled = false,
            BoxEnabled = true,
            BoxColorHex = "#FFFACC15",
            BoxCornerRadius = 40f,
            BoxPadding = 22f,
            Animation = TextAnimationKind.PopBounce
        },
        "retro_80s" => new TextStyleSettings
        {
            Text = "RETRO WAVE",
            FontFamily = "Anton",
            FontSize = 92f,
            Italic = true,
            FillColorHex = "#F0ABFC",
            GradientEndHex = "#22D3EE",
            StrokeColorHex = "#3B0764",
            StrokeWidth = 6f,
            Animation = TextAnimationKind.SlideLeft
        },
        "viral_caption" => new TextStyleSettings
        {
            Text = "SOUS-TITRE VIRAL",
            FontFamily = "Oswald",
            FontSize = 64f,
            Bold = true,
            FillColorHex = "#FFE135",
            StrokeColorHex = "#000000",
            StrokeWidth = 7f,
            ShadowEnabled = true,
            Animation = TextAnimationKind.PopBounce
        },
        "lower_third" => new TextStyleSettings
        {
            Text = "CLAIRE MARTIN\nDirectrice Artistique",
            FontFamily = "Space Grotesk",
            FontSize = 42f,
            Bold = true,
            Alignment = TextAlignKind.Left,
            FillColorHex = "#FFFFFF",
            StrokeWidth = 0f,
            BoxEnabled = true,
            BoxColorHex = "#D9141822",
            BoxCornerRadius = 10f,
            BoxPadding = 18f,
            Animation = TextAnimationKind.LowerThird
        },
        "typewriter" => new TextStyleSettings
        {
            Text = "CHAPITRE 01 : LE RÉVEIL",
            FontFamily = "JetBrains Mono",
            FontSize = 48f,
            Bold = true,
            FillColorHex = "#E5E7EB",
            StrokeWidth = 2f,
            BoxEnabled = true,
            BoxColorHex = "#B00B0E14",
            Animation = TextAnimationKind.Typewriter,
            AnimationDurationSec = 1.4
        },
        "neon_glitch" => new TextStyleSettings
        {
            Text = "CYBER NIGHT 2026",
            FontFamily = "Syne",
            FontSize = 72f,
            Bold = true,
            FillColorHex = "#38BDF8",
            GradientEndHex = "#F472B6",
            StrokeColorHex = "#0F172A",
            StrokeWidth = 5f,
            Animation = TextAnimationKind.Glitch
        },
        "minimal_serif" => new TextStyleSettings
        {
            Text = "ÉDITION CINÉMA",
            FontFamily = "Playfair Display",
            FontSize = 66f,
            Bold = false,
            Italic = true,
            LetterSpacing = 4f,
            FillColorHex = "#F8FAFC",
            StrokeWidth = 0f,
            ShadowEnabled = true,
            Animation = TextAnimationKind.Fade
        },
        _ => new TextStyleSettings
        {
            Text = "TITRE CINÉMA",
            FontFamily = "Montserrat",
            FontSize = 76f,
            Bold = true,
            FillColorHex = "#FFFFFF",
            GradientEndHex = "#E89B3C",
            StrokeColorHex = "#111318",
            StrokeWidth = 4f,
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
