using SkiaSharp;

namespace OpenCraft.Rendering.Media;

/// <summary>
/// Resolves genuine Unsplash preview photography (Assets/Previews) strictly for gallery swatch thumbnails and unit tests.
/// Never injected into user projects, timelines, media bins, photo canvases, or webcams.
/// </summary>
public static class SampleAssetCatalog
{
    public const string PortraitFile = "real_portrait.jpg";
    public const string ManPortraitFile = "real_man.jpg";
    public const string UrbanNightFile = "real_city_night.jpg";
    public const string AlpineFile = "real_landscape.jpg";
    public const string UrbanStreetFile = "real_urban.jpg";
    public const string ScenicRoadFile = "real_road.jpg";
    public const string GreenScreenFile = "real_man.jpg";

    public static string? ResolveSamplePath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        if (File.Exists(fileName)) return fileName;

        string[] roots =
        [
            Path.Combine(AppContext.BaseDirectory, "Assets", "Previews"),
            Path.Combine(AppContext.BaseDirectory, "..", "Resources", "Assets", "Previews"),
            Path.Combine(Directory.GetCurrentDirectory(), "src", "OpenCraft.Desktop", "Assets", "Previews"),
            Path.Combine(Directory.GetCurrentDirectory(), "Assets", "Previews")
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
