using System.Collections.Concurrent;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Photo;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Text;
using SkiaSharp;

namespace OpenCraft.Rendering.Media;

/// <summary>
/// Generates cached miniature PNG previews (156x92) for Transitions, 3D LUTs, Effects, Text Presets, Photo Filters, and Media Bin items.
/// </summary>
public static class ThumbnailPreviewGenerator
{
    private const int ThumbW = 156;
    private const int ThumbH = 92;
    private static readonly ConcurrentDictionary<string, byte[]> Cache = new(StringComparer.Ordinal);

    private static SKImage? _basePortrait;
    private static SKImage? _baseUrban;
    private static SKImage? _baseGreenScreen;
    private static readonly object BaseLock = new();

    private static SKImage GetSampleThumb(string fileName, string fallbackPreset)
    {
        var raw = SampleAssetCatalog.LoadSampleImage(fileName)
            ?? ProceduralMediaGenerator.RenderProceduralFrame(fallbackPreset, ThumbW, ThumbH, 0.5);

        var info = new SKImageInfo(ThumbW, ThumbH, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        float scale = Math.Max((float)ThumbW / raw.Width, (float)ThumbH / raw.Height);
        float dw = raw.Width * scale;
        float dh = raw.Height * scale;
        surface.Canvas.DrawImage(raw, new SKRect((ThumbW - dw) * 0.5f, (ThumbH - dh) * 0.5f, (ThumbW + dw) * 0.5f, (ThumbH + dh) * 0.5f), new SKSamplingOptions(SKFilterMode.Linear));
        raw.Dispose();
        return surface.Snapshot();
    }

    private static (SKImage Portrait, SKImage Urban, SKImage Green) GetBaseThumbs()
    {
        lock (BaseLock)
        {
            _basePortrait ??= GetSampleThumb(SampleAssetCatalog.PortraitFile, ProceduralMediaGenerator.CinematicLandscapePreset);
            _baseUrban ??= GetSampleThumb(SampleAssetCatalog.UrbanNightFile, ProceduralMediaGenerator.NeonCyberMotionPreset);
            _baseGreenScreen ??= GetSampleThumb(SampleAssetCatalog.GreenScreenFile, ProceduralMediaGenerator.SkinToneChartPreset);
            return (_basePortrait, _baseUrban, _baseGreenScreen);
        }
    }

    public static byte[] RenderTransitionThumbnailPng(TransitionType type)
    {
        return Cache.GetOrAdd($"tr:{type}", _ =>
        {
            var (from, to, _) = GetBaseThumbs();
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
            var (portrait, _, _) = GetBaseThumbs();
            var grade = new ColorGradeSettings { LutId = lutId, LutIntensity = 1.0f };
            using var img = compositor.ApplyColorGrade(portrait, grade, 0);
            return EncodePng(img);
        });
    }

    public static byte[] RenderEffectThumbnailPng(EffectType type)
    {
        return Cache.GetOrAdd($"fx:{type}", _ =>
        {
            var (_, urban, green) = GetBaseThumbs();
            var src = type == EffectType.ChromaKey ? green : urban;
            var node = EffectNode.CreateDefault(type);
            using var img = SkiaFrameCompositor.ApplySingleEffect(src, node, 0.5);
            return EncodePng(img);
        });
    }

    public static byte[] RenderPhotoFilterThumbnailPng(PhotoFilterPreset preset, SkiaFrameCompositor compositor)
    {
        return Cache.GetOrAdd($"pf:{preset}", _ =>
        {
            var (portrait, _, _) = GetBaseThumbs();
            var grade = new ColorGradeSettings();
            PhotoFilterPresets.Apply(grade, preset);
            using var img = compositor.ApplyColorGrade(portrait, grade, 0);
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

    public static byte[] RenderMediaThumbnailPng(MediaAsset asset)
    {
        return Cache.GetOrAdd($"media:{asset.Id}:{asset.FilePath}:{asset.ProceduralPreset}", _ =>
        {
            if (!string.IsNullOrWhiteSpace(asset.FilePath) && File.Exists(asset.FilePath) && asset.Kind == MediaKind.Image)
            {
                using var dec = FfmpegBridge.ImportAndDecodeImage(asset.FilePath, ThumbW * 2);
                if (dec != null)
                {
                    using var scaled = ScaleCover(dec);
                    return EncodePng(scaled);
                }
            }

            if (!string.IsNullOrWhiteSpace(asset.ProceduralPreset) && asset.ProceduralPreset.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                using var thumb = GetSampleThumb(asset.ProceduralPreset, ProceduralMediaGenerator.CinematicLandscapePreset);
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
