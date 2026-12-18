using SkiaSharp;

namespace OpenCraft.Rendering.Media;

/// <summary>
/// Resolves bundled studio sample photography across dev, Windows single-file, and macOS .app bundle layouts.
/// </summary>
public static class SampleAssetCatalog
{
    public const string PortraitFile = "portrait_cinema.png";
    public const string UrbanNightFile = "urban_night.png";
    public const string AlpineFile = "alpine_cinema.png";
    public const string GreenScreenFile = "greenscreen_model.png";

    public static string? ResolveSamplePath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        if (File.Exists(fileName)) return fileName;

        string[] roots =
        [
            Path.Combine(AppContext.BaseDirectory, "Assets", "Samples"),
            Path.Combine(AppContext.BaseDirectory, "..", "Resources", "Assets", "Samples"),
            Path.Combine(Directory.GetCurrentDirectory(), "src", "OpenCraft.Desktop", "Assets", "Samples"),
            Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Samples")
        ];

        foreach (string root in roots)
        {
            string candidate = Path.GetFullPath(Path.Combine(root, fileName));
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    public static SKImage? LoadSampleImage(string fileName)
    {
        string? path = ResolveSamplePath(fileName);
        if (path == null) return null;
        using var fs = File.OpenRead(path);
        return SKImage.FromEncodedData(fs);
    }
}
