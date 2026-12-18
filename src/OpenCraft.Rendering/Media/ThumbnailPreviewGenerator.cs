using System.Collections.Concurrent;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Photo;
using OpenCraft.Core.Stickers;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Stickers;
using OpenCraft.Rendering.Text;
using SkiaSharp;

namespace OpenCraft.Rendering.Media;

/// <summary>
/// Generates cached miniature PNG previews (128x76) for Transitions, 3D LUTs, Effects, Text Presets, Photo Filters, and Media Bin items.
/// Uses varied real Unsplash photography swatches (and optional live user media frame) with zero AI-generated stock imagery.
/// </summary>
public static class ThumbnailPreviewGenerator
{
    private const int ThumbW = 128;
    private const int ThumbH = 76;
    private static readonly ConcurrentDictionary<string, byte[]> Cache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, SKImage> BaseThumbs = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object BaseLock = new();

    private static SKImage GetThumbByFile(string fileName, string fallbackPreset)
    {
        lock (BaseLock)
        {
            if (BaseThumbs.TryGetValue(fileName, out var cached))
                return cached;

            var raw = SampleAssetCatalog.LoadSampleImage(fileName)
                ?? ProceduralMediaGenerator.RenderProceduralFrame(fallbackPreset, ThumbW, ThumbH, 0.5);

            var scaled = ScaleCover(raw);
            raw.Dispose();
            BaseThumbs[fileName] = scaled;
            return scaled;
        }
    }

    private static readonly string[] PreviewPool =
    [
        SampleAssetCatalog.AlpineFile,
        SampleAssetCatalog.PortraitFile,
        SampleAssetCatalog.UrbanNightFile,
        SampleAssetCatalog.ScenicRoadFile,
        SampleAssetCatalog.ManPortraitFile,
        SampleAssetCatalog.UrbanStreetFile
    ];

    public static byte[] RenderTransitionThumbnailPng(TransitionType type)
    {
        return Cache.GetOrAdd($"tr:{type}", _ =>
        {
            int idx = Math.Abs((int)type);
            var from = GetThumbByFile(PreviewPool[idx % PreviewPool.Length], ProceduralMediaGenerator.CinematicLandscapePreset);
            var to = GetThumbByFile(PreviewPool[(idx + 3) % PreviewPool.Length], ProceduralMediaGenerator.NeonCyberMotionPreset);
            using var img = type == TransitionType.None
                ? CloneThumb(from)
                : SkiaFrameCompositor.RenderTransitionBlend(from, to, type, 0.5f, ThumbW, ThumbH);
            return EncodePng(img);
        });
    }

    public static byte[] RenderLutThumbnailPng(string lutId, SkiaFrameCompositor compositor)
    {
        return Cache.GetOrAdd($"lut:{lutId}", _ =>
        {
            string file = lutId.ToLowerInvariant() switch
            {
                BuiltInLuts.TealOrangeId or BuiltInLuts.Kodak2383Id => SampleAssetCatalog.PortraitFile,
                BuiltInLuts.PortraWarmId or BuiltInLuts.VividPopId => SampleAssetCatalog.ManPortraitFile,
                BuiltInLuts.NordicColdId or BuiltInLuts.MoodyForestId or BuiltInLuts.FujiEternaId => SampleAssetCatalog.AlpineFile,
                BuiltInLuts.NeonCyberId or BuiltInLuts.NoirBwId => SampleAssetCatalog.UrbanNightFile,
                BuiltInLuts.MatteFadeId or BuiltInLuts.SepiaClassicId => SampleAssetCatalog.ScenicRoadFile,
                _ => SampleAssetCatalog.UrbanStreetFile
            };
            var src = GetThumbByFile(file, ProceduralMediaGenerator.CinematicLandscapePreset);
            var grade = new ColorGradeSettings { LutId = lutId, LutIntensity = 1.0f };
            using var img = compositor.ApplyColorGrade(src, grade, 0);
            return EncodePng(img);
        });
    }

    public static byte[] RenderEffectThumbnailPng(EffectType type)
    {
        return Cache.GetOrAdd($"fx:{type}", _ =>
        {
            string file = type switch
            {
                EffectType.PortraitGlow or EffectType.ChromaKey or EffectType.GaussianBlur => SampleAssetCatalog.PortraitFile,
                EffectType.Vignette or EffectType.UnsharpMask or EffectType.Duotone => SampleAssetCatalog.ManPortraitFile,
                EffectType.ClarityDehaze or EffectType.TiltShift or EffectType.CinematicLetterbox or EffectType.SplitToningPro => SampleAssetCatalog.AlpineFile,
                EffectType.LightLeak or EffectType.FilmGrain or EffectType.VhsRetroTape or EffectType.RadialZoomBlur => SampleAssetCatalog.ScenicRoadFile,
                EffectType.LensDistortion or EffectType.MirrorSymmetry or EffectType.DirectionalMotionBlur or EffectType.ColorInvert => SampleAssetCatalog.UrbanStreetFile,
                _ => SampleAssetCatalog.UrbanNightFile
            };
            var src = GetThumbByFile(file, ProceduralMediaGenerator.NeonCyberMotionPreset);
            var node = EffectNode.CreateDefault(type);
            using var img = SkiaFrameCompositor.ApplySingleEffect(src, node, 0.5);
            return EncodePng(img);
        });
    }

    public static byte[] RenderPhotoFilterThumbnailPng(PhotoFilterPreset preset, SkiaFrameCompositor compositor)
    {
        return Cache.GetOrAdd($"pf:{preset}", _ =>
        {
            string file = preset switch
            {
                PhotoFilterPreset.StudioPortrait => SampleAssetCatalog.PortraitFile,
                PhotoFilterPreset.GoldenHour => SampleAssetCatalog.ScenicRoadFile,
                PhotoFilterPreset.CinemaTeal => SampleAssetCatalog.AlpineFile,
                PhotoFilterPreset.EditorialBw => SampleAssetCatalog.ManPortraitFile,
                PhotoFilterPreset.UrbanNeon => SampleAssetCatalog.UrbanNightFile,
                _ => SampleAssetCatalog.UrbanStreetFile
            };
            var src = GetThumbByFile(file, ProceduralMediaGenerator.CinematicLandscapePreset);
            var grade = new ColorGradeSettings();
            PhotoFilterPresets.Apply(grade, preset);
            using var img = compositor.ApplyColorGrade(src, grade, 0);
            return EncodePng(img);
        });
    }

    public static byte[] RenderTextPresetThumbnailPng(string presetId)
    {
        return Cache.GetOrAdd($"txt:{presetId}", _ =>
        {
            var style = TextStyleSettings.CreatePreset(presetId);
            style.Text = "ART";
            style.FontSize = 380f;
            style.Alignment = TextAlignKind.Center;
            style.Animation = TextAnimationKind.None;

            var info = new SKImageInfo(ThumbW, ThumbH, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            using (var bg = new SKPaint())
            {
                bg.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0), new SKPoint(ThumbW, ThumbH),
                    [new SKColor(28, 31, 42), new SKColor(18, 20, 26)],
                    SKShaderTileMode.Clamp);
                surface.Canvas.DrawRect(0, 0, ThumbW, ThumbH, bg);
            }
            TextOverlayRenderer.DrawStyledText(surface.Canvas, style, ThumbW, ThumbH, 1.0, 5.0);
            using var img = surface.Snapshot();
            return EncodePng(img);
        });
    }

    public static byte[] RenderStickerThumbnailPng(StickerKind kind)
    {
        return Cache.GetOrAdd($"stk:{kind}", _ =>
        {
            var settings = StickerCatalog.CreateDefault(kind);
            settings.Animated = false;
            settings.Scale = 2.6f;

            var info = new SKImageInfo(ThumbW, ThumbH, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            using (var bg = new SKPaint())
            {
                bg.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0), new SKPoint(ThumbW, ThumbH),
                    [new SKColor(28, 30, 42), new SKColor(15, 17, 24)],
                    SKShaderTileMode.Clamp);
                surface.Canvas.DrawRect(0, 0, ThumbW, ThumbH, bg);
            }
            StickerOverlayRenderer.DrawSticker(surface.Canvas, settings, ThumbW, ThumbH, 1.0);
            using var img = surface.Snapshot();
            return EncodePng(img);
        });
    }

    public static byte[] RenderMediaThumbnailPng(MediaAsset asset)
    {
        return Cache.GetOrAdd($"media:{asset.Id}:{asset.FilePath}:{asset.ProceduralPreset}", _ =>
        {
            if (!string.IsNullOrWhiteSpace(asset.FilePath) && File.Exists(asset.FilePath))
            {
                if (asset.Kind == MediaKind.Image)
                {
                    using var dec = FfmpegBridge.ImportAndDecodeImage(asset.FilePath, ThumbW * 2);
                    if (dec != null)
                    {
                        using var scaled = ScaleCover(dec);
                        return EncodePng(scaled);
                    }
                }
                else if (asset.Kind == MediaKind.Video)
                {
                    using var vidFrame = FfmpegBridge.DecodeVideoFrame(asset.FilePath, Math.Min(1.0, asset.DurationSeconds * 0.2), ThumbW * 2, ThumbH * 2);
                    if (vidFrame != null)
                    {
                        using var scaled = ScaleCover(vidFrame);
                        return EncodePng(scaled);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(asset.ProceduralPreset) &&
                (asset.ProceduralPreset.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                 asset.ProceduralPreset.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)))
            {
                var thumb = GetThumbByFile(asset.ProceduralPreset, ProceduralMediaGenerator.CinematicLandscapePreset);
                return EncodePng(thumb);
            }

            using var proc = ProceduralMediaGenerator.RenderProceduralFrame(asset.ProceduralPreset, ThumbW, ThumbH, 1.0);
            return EncodePng(proc);
        });
    }

    private static SKImage ScaleCover(SKImage src)
    {
        var info = new SKImageInfo(ThumbW, ThumbH, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        float scale = Math.Max((float)ThumbW / src.Width, (float)ThumbH / src.Height);
        float dw = src.Width * scale;
        float dh = src.Height * scale;
        surface.Canvas.DrawImage(src, new SKRect((ThumbW - dw) * 0.5f, (ThumbH - dh) * 0.5f, (ThumbW + dw) * 0.5f, (ThumbH + dh) * 0.5f), new SKSamplingOptions(SKFilterMode.Linear));
        return surface.Snapshot();
    }

    private static SKImage CloneThumb(SKImage src)
    {
        var info = new SKImageInfo(ThumbW, ThumbH, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.DrawImage(src, 0, 0);
        return surface.Snapshot();
    }

    private static byte[] EncodePng(SKImage img)
    {
        using var data = img.Encode(SKEncodedImageFormat.Png, 85);
        return data.ToArray();
    }
}
