using OpenCraft.Core.Color;
using OpenCraft.Core.Workspace;
using OpenCraft.Rendering.Compositor;
using SkiaSharp;

namespace OpenCraft.Rendering.Media;

/// <summary>
/// Generates crisp, high-craft 152x96 preview thumbnails for all 168 Pro Filters rendered on real bundled studio photos.
/// Backed by a bounded LRU cache so memory stays strictly capped.
/// </summary>
public static class FilterThumbnailGenerator
{
    private static readonly BoundedLruCache<string, byte[]> Cache = new(220, StringComparer.OrdinalIgnoreCase);
    private static readonly SkiaFrameCompositor SharedCompositor = new();
    private static readonly object BaseLock = new();
    private static SKImage? _portraitBase;
    private static SKImage? _landscapeBase;
    private static SKImage? _urbanBase;

    public static byte[] RenderFilterThumbnailPng(string filterId, int w = 152, int h = 96)
    {
        string key = $"{filterId}|{w}x{h}";
        if (Cache.TryGet(key, out var cached)) return cached;

        var preset = ProFilterCatalog.FindById(filterId);
        var baseImg = PickBaseImage(preset?.Category ?? "Cinéma", w, h);

        using var graded = preset != null
            ? SharedCompositor.ApplyColorGrade(baseImg, preset.Grade, 0.5)
            : SKImage.FromEncodedData(baseImg.Encode(SKEncodedImageFormat.Png, 85));

        using var data = graded.Encode(SKEncodedImageFormat.Png, 85);
        byte[] bytes = data.ToArray();
        Cache.Set(key, bytes);
        return bytes;
    }

    public static void ClearCache() => Cache.Clear();

    private static SKImage PickBaseImage(string category, int w, int h)
    {
        lock (BaseLock)
        {
            _portraitBase ??= LoadPhotoOrFallback("sample_portrait.jpg", w, h);
            _landscapeBase ??= LoadPhotoOrFallback("sample_alpine.jpg", w, h);
            _urbanBase ??= LoadPhotoOrFallback("sample_urban.jpg", w, h);

            return category switch
            {
                "Portrait" or "Pastel & Vlog" or "Food" => _portraitBase,
                "Néon & Cyber" or "Nuit" or "VHS & Analog" or "Sci-Fi" => _urbanBase,
                _ => _landscapeBase
            };
        }
    }

    private static SKImage LoadPhotoOrFallback(string fileName, int w, int h)
    {
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "Assets", "Previews", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "src", "OpenCraft.Desktop", "Assets", "Previews", fileName)
        ];

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                using var img = SKImage.FromEncodedData(path);
                if (img != null)
                {
                    var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
                    using var surface = SKSurface.Create(info);
                    float scale = MathF.Max((float)w / img.Width, (float)h / img.Height);
                    float dw = img.Width * scale, dh = img.Height * scale;
                    var dest = SKRect.Create((w - dw) * 0.5f, (h - dh) * 0.5f, dw, dh);
                    surface.Canvas.DrawImage(img, dest, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                    return surface.Snapshot();
                }
            }
        }

        return ProceduralMediaGenerator.RenderProceduralFrame("cinema_ocean", w, h, 1.0);
    }
}
