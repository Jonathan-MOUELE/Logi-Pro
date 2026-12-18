using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Engine;
using OpenCraft.Rendering;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Media;
using OpenCraft.Rendering.Scopes;
using OpenCraft.Rendering.Text;
using SkiaSharp;
using Xunit;

namespace OpenCraft.Tests;

public class CompositorTests
{
    [Fact]
    public void RendersTimelineFrameWithColorGradeEffectsAndComputesScopes()
    {
        var session = new StudioSession(new RenderingExportService());
        session.ExecuteJson("color.set_lut", """{"lutId":"builtin:kodak_2383","intensity":0.85}""");
        session.ExecuteJson("effect.add", """{"target":"clip","clipId":"clip_01","effectType":"ChromaticAberration"}""");

        var compositor = new SkiaFrameCompositor();
        using var frame = compositor.RenderTimelineFrame(session.Project, 1.5, 1280, 720);
        Assert.Equal(1280, frame.Width);
        Assert.Equal(720, frame.Height);

        var scopes = VideoScopeAnalyzer.Analyze(frame);
        Assert.True(scopes.HistogramLuma.Sum() > 0);
        Assert.True(scopes.ParadeR.Sum() > 0);
        Assert.True(scopes.Waveform.Sum() > 0);
        Assert.True(scopes.Vectorscope.Sum() > 0);
    }

    [Fact]
    public void RendersMultiLayerPhotoDocumentWithMaskAdjustmentAndCrop()
    {
        var session = new StudioSession(new RenderingExportService());
        session.ExecuteJson("photo.paint_stroke", """{"colorHex":"#FF4500","size":30,"points":[{"x":200,"y":200},{"x":600,"y":400}]}""");
        session.ExecuteJson("photo.add_layer", """{"name":"Warm Adj","kind":"Adjustment"}""");
        session.ExecuteJson("color.set_primary", """{"target":"photo","contrast":0.15,"saturation":1.2}""");
        session.ExecuteJson("photo.set_crop", """{"x":100,"y":50,"width":1000,"height":600}""");

        var compositor = new SkiaFrameCompositor();
        using var img = compositor.RenderPhotoDocument(session.Project.GetActivePhotoDocument()!);
        Assert.Equal(1000, img.Width);
        Assert.Equal(600, img.Height);
    }

    [Fact]
    public void BundledSampleImagesResolveAndLoad()
    {
        string[] samples =
        [
            SampleAssetCatalog.PortraitFile,
            SampleAssetCatalog.ManPortraitFile,
            SampleAssetCatalog.UrbanNightFile,
            SampleAssetCatalog.AlpineFile,
            SampleAssetCatalog.UrbanStreetFile,
            SampleAssetCatalog.ScenicRoadFile
        ];

        foreach (string s in samples)
        {
            using var img = SampleAssetCatalog.LoadSampleImage(s);
            Assert.NotNull(img);
            Assert.True(img!.Width >= 500 && img.Height >= 300, $"{s} dimensions: {img.Width}x{img.Height}");
        }
    }

    [Fact]
    public void ChromaKeyRemovesGreenAndKeepsSubjectOpaque()
    {
        var info = new SKImageInfo(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(new SKColor(0, 216, 32)); // Bright chroma green
        using var skinPaint = new SKPaint { Color = new SKColor(210, 150, 118) };
        surface.Canvas.DrawRect(20, 20, 24, 24, skinPaint);
        using var src = surface.Snapshot();

        var ck = EffectNode.CreateDefault(EffectType.ChromaKey);
        using var keyed = SkiaFrameCompositor.ApplySingleEffect(src, ck, 0);
        using var bmp = SKBitmap.FromImage(keyed);

        Assert.True(bmp.GetPixel(4, 4).Alpha < 20, "Green background must be keyed out");
        Assert.True(bmp.GetPixel(32, 32).Alpha > 235, "Subject skin tone must remain opaque");
    }

    [Fact]
    public void AllTransitionsCompileAndBlendCleanly()
    {
        var info = new SKImageInfo(128, 72, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var sA = SKSurface.Create(info);
        sA.Canvas.Clear(SKColors.DarkBlue);
        using var imgA = sA.Snapshot();

        using var sB = SKSurface.Create(info);
        sB.Canvas.Clear(SKColors.OrangeRed);
        using var imgB = sB.Snapshot();

        var all = Enum.GetValues<TransitionType>();
        Assert.True(all.Length >= 65, $"Expected >=65 transitions, got {all.Length}");

        foreach (TransitionType tt in all)
        {
            if (tt == TransitionType.None) continue;
            using var blended = SkiaFrameCompositor.RenderTransitionBlend(imgA, imgB, tt, 0.5f, 128, 72);
            Assert.Equal(128, blended.Width);
            Assert.Equal(72, blended.Height);
        }
    }

    [Fact]
    public void AllAspectRatiosBuiltInLutsAndThumbnailsWork()
    {
        var ratios = Enum.GetValues<AspectRatioPreset>();
        Assert.True(ratios.Length >= 14, $"Expected >=14 ratios, got {ratios.Length}");
        foreach (var r in ratios)
        {
            var (w, h, lbl) = MediaFormats.GetResolution(r);
            Assert.True(w >= 1080 && h >= 1080);
            Assert.False(string.IsNullOrWhiteSpace(lbl));
        }

        var compositor = new SkiaFrameCompositor();
        Assert.Equal(32, BuiltInLuts.Catalog.Count);
        foreach (var lut in BuiltInLuts.Catalog)
        {
            Assert.True(ThumbnailPreviewGenerator.RenderLutThumbnailPng(lut.Id, compositor).Length > 1000);
        }
        foreach (var preset in TextStyleSettings.PresetCatalog)
        {
            Assert.True(ThumbnailPreviewGenerator.RenderTextPresetThumbnailPng(preset.Id).Length > 500);
        }
    }

    [Fact]
    public void RichTextOverlayAndPreviewQualityWorkCleanly()
    {
        var info = new SKImageInfo(640, 360, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.Black);

        var style = TextStyleSettings.CreatePreset("viral_caption");
        TextOverlayRenderer.DrawStyledText(surface.Canvas, style, 640, 360, 0.4, 4.0);
        using var img = surface.Snapshot();
        using var bmp = SKBitmap.FromImage(img);
        bool anyLit = false;
        for (int y = 0; y < bmp.Height && !anyLit; y += 4)
            for (int x = 0; x < bmp.Width && !anyLit; x += 4)
                if (bmp.GetPixel(x, y).Red > 80) anyLit = true;
        Assert.True(anyLit, "Styled text overlay should render visible pixels");

        var tl = new TimelineModel { Width = 3840, Height = 2160, PreviewQuality = PreviewQuality.Quarter };
        var (pw, ph) = SkiaFrameCompositor.GetPreviewDimensions(tl);
        Assert.Equal(640, pw);
        Assert.Equal(360, ph);
    }

    [Fact]
    public void All23GpuEffectsCompileAndRenderCleanly()
    {
        var allFx = Enum.GetValues<EffectType>();
        Assert.True(allFx.Length >= 23, $"Expected >=23 effects, got {allFx.Length}");
        var info = new SKImageInfo(96, 64, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surf = SKSurface.Create(info);
        surf.Canvas.Clear(new SKColor(180, 120, 80));
        using var src = surf.Snapshot();

        foreach (var fx in allFx)
        {
            var node = EffectNode.CreateDefault(fx);
            using var rendered = SkiaFrameCompositor.ApplySingleEffect(src, node, 0.5);
            Assert.Equal(96, rendered.Width);
            Assert.Equal(64, rendered.Height);
        }
    }

    [Fact]
    public void TextTrackRendersOnTopOfVideoTrackAndVisibleAtFrameZero()
    {
        var session = new StudioSession(new RenderingExportService(), StudioSession.CreateEmptyProject("TitleOrderTest"));
        session.ExecuteJson("media.add_procedural", """{"preset":"cinematic_landscape","name":"BgVideo","durationSeconds":4.0}""");
        string assetId = session.Project.MediaBin[0].Id;
        session.ExecuteJson("timeline.add_clip", $$"""{"assetId":"{{assetId}}","startSeconds":0.0}""");

        var compositor = new SkiaFrameCompositor();
        using var videoOnly = compositor.RenderTimelineFrame(session.Project, 0.0, 640, 360);

        session.ExecuteJson("timeline.add_text_clip", """{"preset":"cinema","text":"VISIBLE TITLE","startSeconds":0.0}""");
        using var withTitle = compositor.RenderTimelineFrame(session.Project, 0.0, 640, 360);

        using var b1 = SKBitmap.FromImage(videoOnly);
        using var b2 = SKBitmap.FromImage(withTitle);

        int changedPixels = 0;
        for (int y = 0; y < b1.Height; y += 2)
            for (int x = 0; x < b1.Width; x += 2)
            {
                var p1 = b1.GetPixel(x, y);
                var p2 = b2.GetPixel(x, y);
                if (Math.Abs(p1.Red - p2.Red) + Math.Abs(p1.Green - p2.Green) + Math.Abs(p1.Blue - p2.Blue) > 60)
                    changedPixels++;
            }

        Assert.True(changedPixels > 80, $"Expected text track rendered over video at t=0, changed pixels: {changedPixels}");
    }
}
