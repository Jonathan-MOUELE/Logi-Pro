namespace OpenCraft.Core.Stickers;

public enum StickerKind
{
    // Réseaux Sociaux & CTA
    SubscribeButton,
    LikeThumb,
    NotificationBell,
    ShareBadge,
    FollowPill,
    LiveBadge,
    Badge4kUhd,
    BadgeRaw12Bit,
    // Annotations & Callouts
    ArrowHandDrawn,
    ArrowNeon,
    HighlightCircle,
    CalloutFrame,
    RedCross,
    GreenCheck,
    SpeechBubble,
    QuestionBurst,
    ExclamationAlert,
    StarRating,
    // HUD, Caméra & Tech
    RecViewfinder,
    LowBatteryHud,
    SafeCrosshair,
    LoadingBar,
    CountdownBadge,
    AudioEqualizer,
    TimecodeHud,
    // Vlog & Effets
    PriceTag,
    SparkleStars,
    FloatingHearts,
    ConfettiPop,
    LightningBolt,
    // Bandeaux & TV
    BreakingNewsBanner,
    GpsLocationPin,
    // Image Pack Sticker (Microsoft Fluent Emoji 3D MIT / User PNG)
    CustomImage
}

public sealed class StickerSettings
{
    public StickerKind Kind { get; set; } = StickerKind.SubscribeButton;
    public string? ImageStickerId { get; set; }
    public string? ImageFilePath { get; set; }
    public string PrimaryColorHex { get; set; } = "#FF2D46";
    public string SecondaryColorHex { get; set; } = "#FFFFFF";
    public string Label { get; set; } = string.Empty;
    public bool Animated { get; set; } = true;
    public float Scale { get; set; } = 1.0f;

    public StickerSettings Clone() => new()
    {
        Kind = Kind,
        ImageStickerId = ImageStickerId,
        ImageFilePath = ImageFilePath,
        PrimaryColorHex = PrimaryColorHex,
        SecondaryColorHex = SecondaryColorHex,
        Label = Label,
        Animated = Animated,
        Scale = Scale
    };
}

public sealed record StickerCatalogItem(
    StickerKind Kind,
    string DisplayName,
    string Category,
    string DefaultPrimaryHex,
    string DefaultSecondaryHex,
    string DefaultLabel);

public static class StickerCatalog
{
    public static IReadOnlyList<string> Categories { get; } =
    [
        "Tous",
        "Réseaux",
        "Annotations",
        "HUD Caméra",
        "Vlog & FX",
        "Bandeaux TV"
    ];

    public static IReadOnlyList<StickerCatalogItem> Items { get; } =
    [
        new(StickerKind.SubscribeButton, "S'abonner", "Réseaux", "#FF2D46", "#FFFFFF", "S'ABONNER"),
        new(StickerKind.LikeThumb, "J'aime / Like", "Réseaux", "#2D8CFF", "#FFFFFF", "LIKE"),
        new(StickerKind.NotificationBell, "Cloche Notif.", "Réseaux", "#F59E0B", "#111318", "ACTIVER"),
        new(StickerKind.ShareBadge, "Partager", "Réseaux", "#10E88A", "#080B0E", "PARTAGER"),
        new(StickerKind.FollowPill, "Suivez-nous", "Réseaux", "#EC4899", "#FFFFFF", "@OPENCRAFT"),
        new(StickerKind.LiveBadge, "Badge LIVE", "Réseaux", "#EF4444", "#FFFFFF", "● LIVE"),
        new(StickerKind.Badge4kUhd, "Badge 4K UHD", "Réseaux", "#00D1E0", "#080A0D", "4K UHD 60"),
        new(StickerKind.BadgeRaw12Bit, "Badge RAW 12-bit", "Réseaux", "#F59E0B", "#080A0D", "RAW 12-BIT"),

        new(StickerKind.ArrowHandDrawn, "Flèche Main", "Annotations", "#FF2D46", "#FFFFFF", ""),
        new(StickerKind.ArrowNeon, "Flèche Néon", "Annotations", "#00E5FF", "#FFFFFF", ""),
        new(StickerKind.HighlightCircle, "Cercle Focus", "Annotations", "#FF2D46", "#FACC15", ""),
        new(StickerKind.CalloutFrame, "Encadré Zone", "Annotations", "#10E88A", "#FFFFFF", "DÉTAIL"),
        new(StickerKind.RedCross, "Croix Rouge", "Annotations", "#EF4444", "#FFFFFF", ""),
        new(StickerKind.GreenCheck, "Coche Verte", "Annotations", "#10E88A", "#FFFFFF", ""),
        new(StickerKind.SpeechBubble, "Bulle BD", "Annotations", "#FFFFFF", "#111318", "INCROYABLE !"),
        new(StickerKind.QuestionBurst, "Point ?", "Annotations", "#F59E0B", "#FFFFFF", "?"),
        new(StickerKind.ExclamationAlert, "Alerte !", "Annotations", "#FF2D46", "#FFFFFF", "!"),
        new(StickerKind.StarRating, "5 Étoiles", "Annotations", "#FACC15", "#111318", "5.0"),

        new(StickerKind.RecViewfinder, "Viseur REC", "HUD Caméra", "#FF2D46", "#FFFFFF", "REC"),
        new(StickerKind.LowBatteryHud, "Batterie Faible", "HUD Caméra", "#EF4444", "#FFFFFF", "12%"),
        new(StickerKind.SafeCrosshair, "Grille Visée", "HUD Caméra", "#10E88A", "#FFFFFF", "AF-C"),
        new(StickerKind.LoadingBar, "Barre Chargement", "HUD Caméra", "#2D8CFF", "#FFFFFF", "CHARGEMENT"),
        new(StickerKind.CountdownBadge, "Compte à Rebours", "HUD Caméra", "#FF2D46", "#FFFFFF", "3..2..1"),
        new(StickerKind.AudioEqualizer, "Égaliseur Audio", "HUD Caméra", "#10E88A", "#00D1E0", "STEREO"),
        new(StickerKind.TimecodeHud, "HUD Timecode", "HUD Caméra", "#FFFFFF", "#FF2D46", "N-LOG 24P"),

        new(StickerKind.PriceTag, "Étiquette Prix", "Vlog & FX", "#F59E0B", "#111318", "0 € OPEN"),
        new(StickerKind.SparkleStars, "Étoiles Éclat", "Vlog & FX", "#FDE047", "#FFFFFF", ""),
        new(StickerKind.FloatingHearts, "Cœurs Flottants", "Vlog & FX", "#FF2D46", "#F472B6", ""),
        new(StickerKind.ConfettiPop, "Confettis Fête", "Vlog & FX", "#FF2D46", "#2D8CFF", ""),
        new(StickerKind.LightningBolt, "Éclair Énergie", "Vlog & FX", "#FACC15", "#FF2D46", ""),

        new(StickerKind.BreakingNewsBanner, "Breaking News", "Bandeaux TV", "#DC2626", "#FFFFFF", "ÉDITION SPÉCIALE"),
        new(StickerKind.GpsLocationPin, "Pin Localisation", "Bandeaux TV", "#FF2D46", "#FFFFFF", "PARIS, FR")
    ];

    public static StickerSettings CreateDefault(StickerKind kind)
    {
        var item = Items.FirstOrDefault(i => i.Kind == kind) ?? Items[0];
        return new StickerSettings
        {
            Kind = item.Kind,
            PrimaryColorHex = item.DefaultPrimaryHex,
            SecondaryColorHex = item.DefaultSecondaryHex,
            Label = item.DefaultLabel,
            Animated = true,
            Scale = 1.0f
        };
    }

    public static StickerSettings CreateImageSticker(string id, string filePath, string label) => new()
    {
        Kind = StickerKind.CustomImage,
        ImageStickerId = id,
        ImageFilePath = filePath,
        Label = label,
        Animated = true,
        Scale = 1.0f
    };

    public static List<ImageStickerManifestItem> LoadBundledImageStickers(params string[] candidateDirs)
    {
        var opts = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        foreach (string dir in candidateDirs)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            string manifestPath = Path.Combine(dir, "stickers.json");
            if (!File.Exists(manifestPath)) continue;
            try
            {
                var doc = System.Text.Json.JsonSerializer.Deserialize<ImageStickerManifest>(File.ReadAllText(manifestPath), opts);
                if (doc?.Items is { Count: > 0 })
                {
                    var resolved = new List<ImageStickerManifestItem>(doc.Items.Count);
                    foreach (var it in doc.Items)
                    {
                        string full = Path.Combine(dir, it.File);
                        if (File.Exists(full))
                        {
                            it.FullPath = full;
                            resolved.Add(it);
                        }
                    }
                    if (resolved.Count > 0) return resolved;
                }
            }
            catch { }
        }
        return [];
    }
}

public sealed class ImageStickerManifest
{
    public string SchemaVersion { get; set; } = "9.0";
    public int Count { get; set; }
    public List<ImageStickerManifestItem> Items { get; set; } = [];
}

public sealed class ImageStickerManifestItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Réactions";
    public string File { get; set; } = string.Empty;
    public string Tags { get; set; } = string.Empty;
    public string Source { get; set; } = "Microsoft Fluent Emoji 3D";
    public string License { get; set; } = "MIT";
    [System.Text.Json.Serialization.JsonIgnore]
    public string FullPath { get; set; } = string.Empty;
}
