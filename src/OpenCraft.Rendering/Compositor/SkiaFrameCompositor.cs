using OpenCraft.Core;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Photo;
using OpenCraft.Core.Stickers;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Rendering.Media;
using OpenCraft.Rendering.Shaders;
using OpenCraft.Rendering.Stickers;
using OpenCraft.Rendering.Text;
using SkiaSharp;

namespace OpenCraft.Rendering.Compositor;

/// <summary>
/// Zero-leak GPU-accelerated (SkSL SKRuntimeEffect + SkiaSharp 3) compositor for 4K timelines, dual-clip transitions,
/// motion presets, Chroma Key green screen, rich typography, and multi-layer photo documents.
/// </summary>
public sealed class SkiaFrameCompositor
{
    private readonly object _assetLock = new();
    private readonly Dictionary<string, SKImage> _imageCache = new(StringComparer.OrdinalIgnoreCase);

    public void ClearImageCache()
    {
        lock (_imageCache)
        {
            foreach (var img in _imageCache.Values) img.Dispose();
            _imageCache.Clear();
        }
    }

    public static (int Width, int Height) GetPreviewDimensions(TimelineModel timeline)
    {
        int w = Math.Max(16, timeline.Width);
        int h = Math.Max(16, timeline.Height);
        int maxEdge = timeline.PreviewQuality switch
        {
            PreviewQuality.Quarter => 640,
            PreviewQuality.Half => 1280,
            _ => Math.Max(w, h)
        };
        if (Math.Max(w, h) <= maxEdge) return (w, h);
        double scale = maxEdge / (double)Math.Max(w, h);
        return (Math.Max(16, (int)Math.Round(w * scale)), Math.Max(16, (int)Math.Round(h * scale)));
    }

    public SKImage RenderTimelineFrame(
        ProjectDocument project,
        double timeSeconds,
        int? overrideWidth = null,
        int? overrideHeight = null,
        bool bypassGrade = false)
    {
        var (defW, defH) = GetPreviewDimensions(project.Timeline);
        int w = Math.Max(16, overrideWidth ?? defW);
        int h = Math.Max(16, overrideHeight ?? defH);

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Black);

        var mediaMap = project.MediaBin.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        bool anySolo = project.Timeline.Tracks.Any(t => t.Solo && t.Kind != TrackKind.Audio);

        var orderedTracks = project.Timeline.Tracks
            .Where(t => t.Kind != TrackKind.Audio && t.Visible && !t.Muted && (!anySolo || t.Solo))
            .OrderBy(t => t.Kind switch
            {
                TrackKind.Video => 0,
                TrackKind.Adjustment => 1,
                TrackKind.Text => 2,
                _ => 3
            });

        foreach (var track in orderedTracks)
        {
            var activeClips = track.Clips
                .Where(c => timeSeconds >= c.StartSeconds && timeSeconds < c.EndSeconds)
                .OrderBy(c => c.StartSeconds)
                .ToList();

            foreach (var clip in activeClips)
            {
                if (track.Kind == TrackKind.Adjustment)
                {
                    if (!bypassGrade)
                    {
                        using var snapshot = surface.Snapshot();
                        using var graded = ApplyColorGradeAndEffects(snapshot, clip.ColorGrade, clip.Effects, timeSeconds, bypassGrade, clip.Filters);
                        canvas.Clear(SKColors.Black);
                        canvas.DrawImage(graded, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear));
                    }
                    continue;
                }

                if (clip.Sticker != null)
                {
                    double localT = Math.Max(0, timeSeconds - clip.StartSeconds);
                    StickerOverlayRenderer.DrawSticker(
                        canvas, clip.Sticker, w, h, localT,
                        clip.GetEvaluatedTransformParam("positionX", localT, clip.Transform.PositionX) * (w / (float)Math.Max(1, project.Timeline.Width)),
                        clip.GetEvaluatedTransformParam("positionY", localT, clip.Transform.PositionY) * (h / (float)Math.Max(1, project.Timeline.Height)),
                        clip.GetEvaluatedTransformParam("scaleX", localT, clip.Transform.ScaleX),
                        clip.GetEvaluatedTransformParam("scaleY", localT, clip.Transform.ScaleY),
                        clip.GetEvaluatedTransformParam("rotationDeg", localT, clip.Transform.RotationDeg),
                        clip.GetEvaluatedTransformParam("opacity", localT, clip.Transform.Opacity));
                    continue;
                }

                if (track.Kind == TrackKind.Text && clip.TextStyle != null)
                {
                    double localT = Math.Max(0, timeSeconds - clip.StartSeconds);
                    TextOverlayRenderer.DrawStyledText(
                        canvas, clip.TextStyle, w, h, localT, clip.DurationSeconds,
                        clip.Transform.PositionX * (w / (float)Math.Max(1, project.Timeline.Width)),
                        clip.Transform.PositionY * (h / (float)Math.Max(1, project.Timeline.Height)),
                        clip.Transform.ScaleX,
                        clip.Transform.ScaleY,
                        clip.Transform.RotationDeg,
                        clip.Transform.Opacity);
                    continue;
                }

                if (!mediaMap.TryGetValue(clip.AssetId, out var asset))
                    continue;

                double localTime = Math.Max(0, timeSeconds - clip.StartSeconds);
                double sourceTime = clip.EvaluateSourceTime(localTime, asset.DurationSeconds);

                using var rawFrame = ResolveAssetFrame(asset, w, h, sourceTime);
                if (rawFrame == null) continue;

                using var gradedFrame = ApplyColorGradeAndEffects(rawFrame, clip.ColorGrade, clip.Effects, timeSeconds, bypassGrade, clip.Filters);

                // Check for True Dual-Clip Transition against previous clip on same track or track below
                using var bgSnapshot = surface.Snapshot();
                using var transitionFrame = ApplyClipTransitions(gradedFrame, bgSnapshot, clip, track, mediaMap, timeSeconds, localTime, w, h, bypassGrade);

                DrawTransformedClip(canvas, transitionFrame, clip, localTime, w, h, project.Timeline.Width, project.Timeline.Height);
            }
        }

        if (!bypassGrade && !project.Timeline.MasterGrade.IsNeutral())
        {
            using var preMaster = surface.Snapshot();
            using var masterGraded = ApplyColorGrade(preMaster, project.Timeline.MasterGrade, timeSeconds);
            canvas.Clear(SKColors.Black);
            canvas.DrawImage(masterGraded, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear));
        }

        return surface.Snapshot();
    }

    public SKImage RenderPhotoDocument(PhotoDocument doc, bool bypassGrade = false)
    {
        int w = Math.Max(16, doc.Width);
        int h = Math.Max(16, doc.Height);

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(ParseColor(doc.BackgroundHex, new SKColor(24, 27, 34)));

        foreach (var layer in doc.Layers)
        {
            if (!layer.Visible || layer.Opacity <= 0.001f)
                continue;

            if (layer.Kind == PhotoLayerKind.Adjustment)
            {
                if (!bypassGrade && !layer.AdjustmentGrade.IsNeutral())
                {
                    using var underlying = surface.Snapshot();
                    using var adjusted = ApplyColorGrade(underlying, layer.AdjustmentGrade, 0);
                    using var adjPaint = new SKPaint
                    {
                        Color = new SKColor(255, 255, 255, (byte)Math.Clamp(layer.Opacity * 255f, 0, 255)),
                        BlendMode = ToSkBlendMode(layer.BlendMode)
                    };
                    canvas.DrawImage(adjusted, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear), adjPaint);
                }
                continue;
            }

            using var layerImg = RenderSinglePhotoLayer(layer, w, h);
            if (layerImg == null) continue;

            using var paint = new SKPaint
            {
                Color = new SKColor(255, 255, 255, (byte)Math.Clamp(layer.Opacity * 255f, 0, 255)),
                BlendMode = ToSkBlendMode(layer.BlendMode),
                IsAntialias = true
            };

            canvas.Save();
            canvas.Translate(w * 0.5f + layer.OffsetX, h * 0.5f + layer.OffsetY);
            if (Math.Abs(layer.RotationDeg) > 1e-3f) canvas.RotateDegrees(layer.RotationDeg);
            canvas.Scale(layer.ScaleX, layer.ScaleY);
            canvas.Translate(-w * 0.5f, -h * 0.5f);
            canvas.DrawImage(layerImg, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear), paint);
            canvas.Restore();
        }

        using var composed = surface.Snapshot();
        using var graded = ApplyColorGradeAndEffects(composed, doc.MasterGrade, doc.Effects, 0, bypassGrade);

        if (doc.Crop is { Width: > 4, Height: > 4 } crop)
        {
            int cx = Math.Clamp((int)MathF.Round(crop.X), 0, w - 1);
            int cy = Math.Clamp((int)MathF.Round(crop.Y), 0, h - 1);
            int cw = Math.Clamp((int)MathF.Round(crop.Width), 4, w - cx);
            int ch = Math.Clamp((int)MathF.Round(crop.Height), 4, h - cy);

            var cropInfo = new SKImageInfo(cw, ch, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var cropSurface = SKSurface.Create(cropInfo);
            cropSurface.Canvas.DrawImage(graded, new SKRect(cx, cy, cx + cw, cy + ch), new SKRect(0, 0, cw, ch), new SKSamplingOptions(SKFilterMode.Linear));
            return cropSurface.Snapshot();
        }

        return CloneSkImage(graded);
    }

    public static SKImage RenderSplitComparison(SKImage graded, SKImage original, float splitXNormalized)
    {
        int w = graded.Width;
        int h = graded.Height;
        float splitX = Math.Clamp(splitXNormalized, 0.02f, 0.98f) * w;

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;

        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, splitX, h));
        canvas.DrawImage(original, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear));
        canvas.Restore();

        canvas.Save();
        canvas.ClipRect(new SKRect(splitX, 0, w, h));
        canvas.DrawImage(graded, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear));
        canvas.Restore();

        using var linePaint = new SKPaint { Color = new SKColor(232, 155, 60), StrokeWidth = 3f, IsAntialias = true };
        canvas.DrawLine(splitX, 0, splitX, h, linePaint);

        using var badgeBg = new SKPaint { Color = new SKColor(16, 18, 24, 200) };
        using var font = new SKFont(SKTypeface.Default, Math.Max(14f, h * 0.024f));
        using var textPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };

        canvas.DrawRoundRect(16, 16, 110, 32, 6, 6, badgeBg);
        canvas.DrawText("AVANT", 32, 38, font, textPaint);

        canvas.DrawRoundRect(w - 126, 16, 110, 32, 6, 6, badgeBg);
        canvas.DrawText("APRÈS", w - 104, 38, font, textPaint);

        return surface.Snapshot();
    }

    public SKImage ApplyColorGradeAndEffects(
        SKImage input,
        ColorGradeSettings grade,
        IReadOnlyList<EffectNode> effects,
        double timeSeconds,
        bool bypassGrade = false,
        IReadOnlyList<ClipFilterNode>? filters = null)
    {
        bool hasActiveFilters = filters != null && filters.Any(f => f.Enabled && f.Intensity > 0.001f);
        if (bypassGrade || (grade.IsNeutral() && !effects.Any(e => e.Enabled) && !hasActiveFilters))
            return CloneSkImage(input);

        SKImage current = CloneSkImage(input);

        if (!grade.IsNeutral())
        {
            var next = ApplyColorGrade(current, grade, timeSeconds);
            current.Dispose();
            current = next;
        }

        // Stackable Pro Filters (multiple filters per clip with Enabled + Intensity blend)
        if (hasActiveFilters && filters != null)
        {
            foreach (var flt in filters)
            {
                if (!flt.Enabled || flt.Intensity <= 0.001f) continue;
                var preset = ProFilterCatalog.FindById(flt.FilterId);
                if (preset == null) continue;
                using var filtered = ApplyColorGrade(current, preset.Grade, timeSeconds);
                if (flt.Intensity >= 0.995f)
                {
                    current.Dispose();
                    current = CloneSkImage(filtered);
                }
                else
                {
                    var blended = BlendImagesByOpacity(current, filtered, Math.Clamp(flt.Intensity, 0f, 1f));
                    current.Dispose();
                    current = blended;
                }
            }
        }

        foreach (var fx in effects)
        {
            if (!fx.Enabled) continue;
            var next = ApplySingleEffect(current, fx, timeSeconds);
            current.Dispose();
            current = next;
        }

        return current;
    }

    private static SKImage BlendImagesByOpacity(SKImage baseImg, SKImage overlayImg, float alpha)
    {
        var info = new SKImageInfo(baseImg.Width, baseImg.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.DrawImage(baseImg, 0, 0);
        using var p = new SKPaint { Color = new SKColor(255, 255, 255, (byte)Math.Clamp(alpha * 255f, 0, 255)) };
        surface.Canvas.DrawImage(overlayImg, 0, 0, new SKSamplingOptions(SKFilterMode.Linear), p);
        return surface.Snapshot();
    }

    public SKImage ApplyColorGrade(SKImage input, ColorGradeSettings grade, double timeSeconds)
    {
        if (!grade.Enabled || grade.IsNeutral())
            return CloneSkImage(input);

        int w = input.Width;
        int h = input.Height;

        var effect = SkslShaders.GetEffect(SkslShaders.ColorGradeKey);
        using var curvesImg = CpuColorOracle.BakeCurvesLutImage(grade.ToneCurves);

        CubeLut3D? lut3d = null;
        if (!string.IsNullOrWhiteSpace(grade.LutId))
        {
            try { lut3d = BuiltInLuts.Resolve(grade.LutId); } catch { lut3d = null; }
        }

        using var lutImg = lut3d != null ? CpuColorOracle.BakeLut3DAtlasImage(lut3d) : CpuColorOracle.BakeDummy1x1Image();

        using var imgShader = input.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
        using var curvesShader = curvesImg.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
        using var lutShader = lutImg.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));

        var children = new SKRuntimeEffectChildren(effect);
        children["u_image"] = imgShader;
        children["u_curvesLut"] = curvesShader;
        children["u_lut3d"] = lutShader;

        var uniforms = new SKRuntimeEffectUniforms(effect);
        uniforms["u_resolution"] = new[] { (float)w, (float)h };
        uniforms["u_exposure"] = grade.Exposure;
        uniforms["u_contrast"] = grade.Contrast;
        uniforms["u_pivot"] = grade.Pivot;
        uniforms["u_temperature"] = grade.Temperature;
        uniforms["u_tint"] = grade.Tint;
        uniforms["u_highlights"] = grade.Highlights;
        uniforms["u_shadows"] = grade.Shadows;
        uniforms["u_whites"] = grade.Whites;
        uniforms["u_blacks"] = grade.Blacks;
        uniforms["u_saturation"] = grade.Saturation;
        uniforms["u_vibrance"] = grade.Vibrance;

        uniforms["u_lift"] = new[] { grade.Lift.R, grade.Lift.G, grade.Lift.B, grade.Lift.Master };
        uniforms["u_gamma"] = new[] { grade.Gamma.R, grade.Gamma.G, grade.Gamma.B, grade.Gamma.Master };
        uniforms["u_gain"] = new[] { grade.Gain.R, grade.Gain.G, grade.Gain.B, grade.Gain.Master };
        uniforms["u_offset"] = new[] { grade.Offset.R, grade.Offset.G, grade.Offset.B, grade.Offset.Master };

        bool hasHsl = grade.HslBands.Any(b => Math.Abs(b.HueShiftDeg) > 1e-3f || Math.Abs(b.Saturation) > 1e-3f || Math.Abs(b.Luminance) > 1e-3f);
        uniforms["u_hasHsl"] = hasHsl ? 1f : 0f;
        for (int i = 0; i < 6; i++)
        {
            var band = i < grade.HslBands.Length ? grade.HslBands[i] : new HslBandAdjustment();
            uniforms[$"u_hsl{i}"] = new[] { band.HueShiftDeg, band.Saturation, band.Luminance };
        }

        uniforms["u_lutSize"] = lut3d != null ? (float)lut3d.Size : 1f;
        uniforms["u_lutIntensity"] = lut3d != null ? grade.LutIntensity : 0f;
        bool proFin = grade.HasProFinishing();
        uniforms["u_vignetteAmount"] = proFin ? 0f : grade.VignetteAmount;
        uniforms["u_vignetteFeather"] = grade.VignetteFeather;
        uniforms["u_grainAmount"] = proFin ? 0f : grade.FilmGrainAmount;
        uniforms["u_time"] = (float)timeSeconds;

        using var runtimeShader = effect.ToShader(uniforms, children);
        var current = RenderShaderToNewImage(runtimeShader, w, h);

        // Apply Serial Secondary / Look Color Nodes
        if (grade.SerialNodes is { Count: > 0 })
        {
            foreach (var node in grade.SerialNodes)
            {
                if (!node.Enabled || node.IsNeutral() || node.Mix <= 0.001f) continue;
                var nodeGrade = new ColorGradeSettings
                {
                    Exposure = node.Exposure,
                    Contrast = node.Contrast,
                    Saturation = node.Saturation,
                    Temperature = node.Temperature,
                    Tint = node.Tint
                };
                using var nodeImg = ApplyColorGrade(current, nodeGrade, timeSeconds);
                var blended = node.Mix >= 0.995f ? CloneSkImage(nodeImg) : BlendImagesByOpacity(current, nodeImg, node.Mix);
                current.Dispose();
                current = blended;
            }
        }

        // Apply Pro Finishing Pass (Grain Editor, Halation, Bloom, Chromatic Aberration, Split Toning, Channel Mixer, Vignette)
        if (proFin)
        {
            var next = ApplyProLookFinishing(current, grade, timeSeconds);
            current.Dispose();
            current = next;
        }

        if (grade.SharpenAmount > 0.005f)
        {
            var sharpNode = new EffectNode { Type = EffectType.UnsharpMask, Enabled = true, Parameters = new() { ["amount"] = grade.SharpenAmount, ["radius"] = 1.4f } };
            var next = ApplySingleEffect(current, sharpNode, timeSeconds);
            current.Dispose();
            current = next;
        }

        return current;
    }

    private static float[] ParseHexRgb01(string? hex, float defR, float defG, float defB)
    {
        if (!string.IsNullOrWhiteSpace(hex) && SKColor.TryParse(hex.Trim(), out var c))
            return [c.Red / 255f, c.Green / 255f, c.Blue / 255f];
        return [defR, defG, defB];
    }

    private static SKImage ApplyProLookFinishing(SKImage input, ColorGradeSettings grade, double timeSeconds)
    {
        int w = input.Width, h = input.Height;
        var effect = SkslShaders.GetEffect(SkslShaders.ProLookFinishingKey);
        using var imgShader = input.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
        var children = new SKRuntimeEffectChildren(effect) { ["u_image"] = imgShader };
        var u = new SKRuntimeEffectUniforms(effect)
        {
            ["u_resolution"] = new[] { (float)w, (float)h },
            ["u_time"] = grade.FilmGrainAnimated ? (float)timeSeconds : 1.0f,
            ["u_grainAmount"] = grade.FilmGrainAmount,
            ["u_grainSize"] = Math.Clamp(grade.FilmGrainSize, 0.5f, 4.0f),
            ["u_grainRough"] = Math.Clamp(grade.FilmGrainRoughness, 0f, 1f),
            ["u_grainWeights"] = new[] { grade.FilmGrainShadowWeight, grade.FilmGrainMidtoneWeight, grade.FilmGrainHighlightWeight },
            ["u_grainChroma"] = Math.Clamp(grade.FilmGrainChroma, 0f, 1f),
            ["u_halationAmt"] = grade.HalationAmount,
            ["u_halationThresh"] = Math.Clamp(grade.HalationThreshold, 0.3f, 0.98f),
            ["u_halationTint"] = ParseHexRgb01(grade.HalationTintHex, 1f, 0.23f, 0.12f),
            ["u_bloomAmt"] = grade.BloomAmount,
            ["u_bloomThresh"] = Math.Clamp(grade.BloomThreshold, 0.3f, 0.98f),
            ["u_chromaAb"] = grade.ChromaticAberration,
            ["u_clarity"] = grade.ClarityAmount,
            ["u_dehaze"] = grade.DehazeAmount,
            ["u_blackFade"] = Math.Clamp(grade.BlackFade, 0f, 0.45f),
            ["u_vigAmt"] = grade.VignetteAmount,
            ["u_vigFeather"] = Math.Clamp(grade.VignetteFeather, 0.05f, 0.95f),
            ["u_vigRound"] = Math.Clamp(grade.VignetteRoundness, 0f, 1f),
            ["u_vigColor"] = ParseHexRgb01(grade.VignetteColorHex, 0f, 0f, 0f),
            ["u_splitShadowCol"] = ParseHexRgb01(grade.SplitShadowColorHex, 0.10f, 0.23f, 0.36f),
            ["u_splitHighCol"] = ParseHexRgb01(grade.SplitHighlightColorHex, 1.0f, 0.80f, 0.53f),
            ["u_splitShadowStr"] = Math.Clamp(grade.SplitShadowStrength, 0f, 1f),
            ["u_splitHighStr"] = Math.Clamp(grade.SplitHighlightStrength, 0f, 1f),
            ["u_splitBal"] = Math.Clamp(grade.SplitBalance, -1f, 1f),
            ["u_chR"] = new[] { grade.ChannelRR, grade.ChannelRG, grade.ChannelRB },
            ["u_chG"] = new[] { grade.ChannelGR, grade.ChannelGG, grade.ChannelGB },
            ["u_chB"] = new[] { grade.ChannelBR, grade.ChannelBG, grade.ChannelBB }
        };
        using var shader = effect.ToShader(u, children);
        return RenderShaderToNewImage(shader, w, h);
    }

    public static SKImage ApplySingleEffect(SKImage input, EffectNode fx, double timeSeconds)
    {
        int w = input.Width;
        int h = input.Height;

        if (fx.Type == EffectType.GaussianBlur)
        {
            float radius = Math.Clamp(fx.GetEvaluatedParam("radius", timeSeconds), 0f, 80f);
            var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            using var filter = SKImageFilter.CreateBlur(radius, radius);
            using var paint = new SKPaint { ImageFilter = filter };
            surface.Canvas.DrawImage(input, 0, 0, new SKSamplingOptions(SKFilterMode.Linear), paint);
            return surface.Snapshot();
        }

        if (ExtendedEffectShaders.Handles(fx.Type))
        {
            var extRes = ExtendedEffectShaders.TryApplyEffect(input, fx, timeSeconds);
            if (extRes != null) return extRes;
        }

        string shaderKey = fx.Type switch
        {
            EffectType.ChromaticAberration => SkslShaders.ChromaticAberrationKey,
            EffectType.HalationGlow => SkslShaders.HalationGlowKey,
            EffectType.GlitchRgbSplit => SkslShaders.GlitchRgbKey,
            EffectType.LensDistortion => SkslShaders.LensDistortionKey,
            EffectType.TiltShift => SkslShaders.TiltShiftKey,
            EffectType.UnsharpMask => SkslShaders.UnsharpMaskKey,
            EffectType.Pixelate => SkslShaders.PixelateKey,
            EffectType.Duotone => SkslShaders.DuotoneKey,
            EffectType.ColorInvert => SkslShaders.ColorInvertKey,
            EffectType.FilmGrain => SkslShaders.FilmGrainKey,
            EffectType.Vignette => SkslShaders.VignetteKey,
            EffectType.ChromaKey => SkslShaders.ChromaKey,
            EffectType.ClarityDehaze => SkslShaders.ClarityDehazeKey,
            EffectType.PortraitGlow => SkslShaders.PortraitGlowKey,
            EffectType.LightLeak => SkslShaders.LightLeakKey,
            EffectType.RadialZoomBlur => SkslShaders.RadialZoomBlurKey,
            EffectType.VhsRetroTape => SkslShaders.VhsRetroTapeKey,
            EffectType.AnamorphicFlare => SkslShaders.AnamorphicFlareKey,
            EffectType.CinematicLetterbox => SkslShaders.CinematicLetterboxKey,
            EffectType.DirectionalMotionBlur => SkslShaders.DirectionalMotionBlurKey,
            EffectType.MirrorSymmetry => SkslShaders.MirrorSymmetryKey,
            EffectType.SplitToningPro => SkslShaders.SplitToningProKey,
            _ => SkslShaders.ColorInvertKey
        };

        var effect = SkslShaders.GetEffect(shaderKey);
        using var imgShader = input.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
        var children = new SKRuntimeEffectChildren(effect);
        children["u_image"] = imgShader;

        var uniforms = new SKRuntimeEffectUniforms(effect);
        switch (fx.Type)
        {
            case EffectType.ChromaticAberration:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_amount"] = fx.GetEvaluatedParam("amount", timeSeconds);
                uniforms["u_radial"] = fx.GetEvaluatedParam("radial", timeSeconds);
                break;
            case EffectType.HalationGlow:
                uniforms["u_threshold"] = fx.GetEvaluatedParam("threshold", timeSeconds);
                uniforms["u_intensity"] = fx.GetEvaluatedParam("intensity", timeSeconds);
                uniforms["u_radius"] = fx.GetEvaluatedParam("radius", timeSeconds);
                break;
            case EffectType.GlitchRgbSplit:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_intensity"] = fx.GetEvaluatedParam("intensity", timeSeconds);
                uniforms["u_slices"] = fx.GetEvaluatedParam("slices", timeSeconds);
                uniforms["u_time"] = (float)timeSeconds;
                break;
            case EffectType.LensDistortion:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_strength"] = fx.GetEvaluatedParam("strength", timeSeconds);
                break;
            case EffectType.TiltShift:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_focusY"] = fx.GetEvaluatedParam("focusY", timeSeconds);
                uniforms["u_bandWidth"] = fx.GetEvaluatedParam("bandWidth", timeSeconds);
                uniforms["u_blur"] = fx.GetEvaluatedParam("blur", timeSeconds);
                break;
            case EffectType.UnsharpMask:
                uniforms["u_amount"] = fx.GetEvaluatedParam("amount", timeSeconds);
                uniforms["u_radius"] = fx.GetEvaluatedParam("radius", timeSeconds);
                break;
            case EffectType.Pixelate:
                uniforms["u_blockSize"] = fx.GetEvaluatedParam("blockSize", timeSeconds);
                break;
            case EffectType.Duotone:
                uniforms["u_warmth"] = fx.GetEvaluatedParam("warmth", timeSeconds);
                uniforms["u_mix"] = fx.GetEvaluatedParam("mix", timeSeconds);
                break;
            case EffectType.ColorInvert:
                uniforms["u_mix"] = fx.GetEvaluatedParam("mix", timeSeconds);
                break;
            case EffectType.FilmGrain:
                uniforms["u_amount"] = fx.GetEvaluatedParam("amount", timeSeconds);
                uniforms["u_size"] = fx.GetEvaluatedParam("size", timeSeconds);
                uniforms["u_time"] = (float)timeSeconds;
                break;
            case EffectType.Vignette:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_amount"] = fx.GetEvaluatedParam("amount", timeSeconds);
                uniforms["u_feather"] = fx.GetEvaluatedParam("feather", timeSeconds);
                break;
            case EffectType.ChromaKey:
                uniforms["u_hueTarget"] = fx.GetEvaluatedParam("hueTarget", timeSeconds);
                uniforms["u_similarity"] = fx.GetEvaluatedParam("similarity", timeSeconds);
                uniforms["u_smoothness"] = fx.GetEvaluatedParam("smoothness", timeSeconds);
                uniforms["u_spill"] = fx.GetEvaluatedParam("spill", timeSeconds);
                break;
            case EffectType.ClarityDehaze:
                uniforms["u_clarity"] = fx.GetEvaluatedParam("clarity", timeSeconds);
                uniforms["u_dehaze"] = fx.GetEvaluatedParam("dehaze", timeSeconds);
                break;
            case EffectType.PortraitGlow:
                uniforms["u_smooth"] = fx.GetEvaluatedParam("smooth", timeSeconds);
                uniforms["u_glow"] = fx.GetEvaluatedParam("glow", timeSeconds);
                break;
            case EffectType.LightLeak:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_intensity"] = fx.GetEvaluatedParam("intensity", timeSeconds);
                uniforms["u_warmth"] = fx.GetEvaluatedParam("warmth", timeSeconds);
                uniforms["u_time"] = (float)timeSeconds;
                break;
            case EffectType.RadialZoomBlur:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_strength"] = fx.GetEvaluatedParam("strength", timeSeconds);
                break;
            case EffectType.VhsRetroTape:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_scanlines"] = fx.GetEvaluatedParam("scanlines", timeSeconds);
                uniforms["u_bleed"] = fx.GetEvaluatedParam("bleed", timeSeconds);
                uniforms["u_noise"] = fx.GetEvaluatedParam("noise", timeSeconds);
                uniforms["u_time"] = (float)timeSeconds;
                break;
            case EffectType.AnamorphicFlare:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_threshold"] = fx.GetEvaluatedParam("threshold", timeSeconds);
                uniforms["u_intensity"] = fx.GetEvaluatedParam("intensity", timeSeconds);
                uniforms["u_warmth"] = fx.GetEvaluatedParam("warmth", timeSeconds);
                break;
            case EffectType.CinematicLetterbox:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_barHeight"] = fx.GetEvaluatedParam("barHeight", timeSeconds);
                break;
            case EffectType.DirectionalMotionBlur:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_angle"] = fx.GetEvaluatedParam("angle", timeSeconds);
                uniforms["u_strength"] = fx.GetEvaluatedParam("strength", timeSeconds);
                break;
            case EffectType.MirrorSymmetry:
                uniforms["u_resolution"] = new[] { (float)w, (float)h };
                uniforms["u_mode"] = fx.GetEvaluatedParam("mode", timeSeconds);
                break;
            case EffectType.SplitToningPro:
                uniforms["u_shadowHue"] = fx.GetEvaluatedParam("shadowHue", timeSeconds);
                uniforms["u_highlightHue"] = fx.GetEvaluatedParam("highlightHue", timeSeconds);
                uniforms["u_strength"] = fx.GetEvaluatedParam("strength", timeSeconds);
                break;
        }

        using var runtimeShader = effect.ToShader(uniforms, children);
        return RenderShaderToNewImage(runtimeShader, w, h);
    }

    public static SKImage RenderTransitionBlend(SKImage fromImg, SKImage toImg, TransitionType type, float progress, int w, int h)
    {
        var effect = GlTransitionsSksl.GetEffect(type);
        using var fromShader = fromImg.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
        using var toShader = toImg.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));

        var children = new SKRuntimeEffectChildren(effect);
        children["u_from"] = fromShader;
        children["u_to"] = toShader;

        var uniforms = new SKRuntimeEffectUniforms(effect);
        uniforms["u_resolution"] = new[] { (float)w, (float)h };
        uniforms["u_progress"] = Math.Clamp(progress, 0f, 1f);

        using var runtimeShader = effect.ToShader(uniforms, children);
        return RenderShaderToNewImage(runtimeShader, w, h);
    }

    private SKImage ApplyClipTransitions(
        SKImage input,
        SKImage background,
        TimelineClip clip,
        TimelineTrack track,
        Dictionary<string, MediaAsset> mediaMap,
        double timelineTime,
        double localTime,
        int w,
        int h,
        bool bypassGrade)
    {
        bool inActive = clip.TransitionIn.Type != TransitionType.None && localTime < clip.TransitionIn.DurationSeconds;
        bool outActive = clip.TransitionOut.Type != TransitionType.None && localTime > clip.DurationSeconds - clip.TransitionOut.DurationSeconds;

        if (!inActive && !outActive)
            return CloneSkImage(input);

        if (inActive)
        {
            float progress = (float)Math.Clamp(localTime / Math.Max(0.01, clip.TransitionIn.DurationSeconds), 0, 1);

            // Check if there is an adjacent preceding clip on the same track so we cross-blend directly from it!
            var prevClip = track.Clips
                .Where(c => c.Id != clip.Id && Math.Abs(c.EndSeconds - clip.StartSeconds) <= 0.15)
                .OrderByDescending(c => c.EndSeconds)
                .FirstOrDefault();

            if (prevClip != null && mediaMap.TryGetValue(prevClip.AssetId, out var prevAsset))
            {
                double prevSourceTime = prevClip.SourceInSeconds + prevClip.DurationSeconds * Math.Max(0.05, prevClip.Speed);
                using var prevRaw = ResolveAssetFrame(prevAsset, w, h, prevSourceTime);
                if (prevRaw != null)
                {
                    using var prevGraded = ApplyColorGradeAndEffects(prevRaw, prevClip.ColorGrade, prevClip.Effects, timelineTime, bypassGrade, prevClip.Filters);
                    return RenderTransitionBlend(prevGraded, input, clip.TransitionIn.Type, progress, w, h);
                }
            }

            return RenderTransitionBlend(background, input, clip.TransitionIn.Type, progress, w, h);
        }

        float outProg = (float)Math.Clamp((localTime - (clip.DurationSeconds - clip.TransitionOut.DurationSeconds)) / Math.Max(0.01, clip.TransitionOut.DurationSeconds), 0, 1);
        return RenderTransitionBlend(input, background, clip.TransitionOut.Type, outProg, w, h);
    }

    private static void DrawTransformedClip(SKCanvas canvas, SKImage frame, TimelineClip clip, double localTime, int w, int h, int timelineW, int timelineH)
    {
        float posX = clip.GetEvaluatedTransformParam("positionX", localTime, clip.Transform.PositionX) * (w / (float)Math.Max(1, timelineW));
        float posY = clip.GetEvaluatedTransformParam("positionY", localTime, clip.Transform.PositionY) * (h / (float)Math.Max(1, timelineH));
        float scaleX = clip.GetEvaluatedTransformParam("scaleX", localTime, clip.Transform.ScaleX);
        float scaleY = clip.GetEvaluatedTransformParam("scaleY", localTime, clip.Transform.ScaleY);
        float rot = clip.GetEvaluatedTransformParam("rotationDeg", localTime, clip.Transform.RotationDeg);
        float opacity = Math.Clamp(clip.GetEvaluatedTransformParam("opacity", localTime, clip.Transform.Opacity), 0f, 1f);

        // Apply 41 CapCut / DaVinci MotionPresets (In / Out / Loop / Combo)
        float progress = clip.DurationSeconds > 0.01 ? (float)Math.Clamp(localTime / clip.DurationSeconds, 0, 1) : 0f;
        float pIn = Math.Clamp((float)localTime / 0.55f, 0f, 1f);
        float pOut = Math.Clamp((float)(clip.DurationSeconds - localTime) / 0.55f, 0f, 1f);
        float easeIn = 1f - MathF.Pow(1f - pIn, 3f);
        float inten = Math.Clamp(clip.MotionIntensity, 0f, 2f);
        float t = (float)localTime;

        switch (clip.MotionPreset)
        {
            case MotionPreset.KenBurnsZoomIn:
                scaleX *= 1f + 0.14f * inten * progress; scaleY *= 1f + 0.14f * inten * progress; break;
            case MotionPreset.KenBurnsZoomOut:
                scaleX *= 1f + 0.14f * inten * (1f - progress); scaleY *= 1f + 0.14f * inten * (1f - progress); break;
            case MotionPreset.MiniZoom:
                scaleX *= 1f + 0.06f * inten * progress; scaleY *= 1f + 0.06f * inten * progress; break;
            case MotionPreset.PanLeft:
                posX -= w * 0.08f * inten * (progress - 0.5f); scaleX *= 1.12f; scaleY *= 1.12f; break;
            case MotionPreset.PanRight:
                posX += w * 0.08f * inten * (progress - 0.5f); scaleX *= 1.12f; scaleY *= 1.12f; break;
            case MotionPreset.FadeInOut:
                opacity *= Math.Min(pIn, pOut); break;
            case MotionPreset.PopUp:
                float pu = 0.55f + 0.45f * easeIn; scaleX *= pu; scaleY *= pu; opacity *= pIn; break;
            case MotionPreset.PopDown:
                float pd = 1.35f - 0.35f * easeIn; scaleX *= pd; scaleY *= pd; opacity *= pIn; break;
            case MotionPreset.SlideInLeft:
                posX -= (1f - easeIn) * w * 0.25f * inten; opacity *= pIn; break;
            case MotionPreset.SlideInRight:
                posX += (1f - easeIn) * w * 0.25f * inten; opacity *= pIn; break;
            case MotionPreset.SlideInUp:
                posY += (1f - easeIn) * h * 0.22f * inten; opacity *= pIn; break;
            case MotionPreset.SlideInDown:
                posY -= (1f - easeIn) * h * 0.22f * inten; opacity *= pIn; break;
            case MotionPreset.SpinIn:
                rot += (1f - easeIn) * 180f * inten; scaleX *= 0.5f + 0.5f * easeIn; scaleY *= 0.5f + 0.5f * easeIn; break;
            case MotionPreset.SpinOut:
                rot += (1f - pOut) * 180f * inten; opacity *= pOut; break;
            case MotionPreset.FlipHorizontal:
                scaleX *= MathF.Max(0.06f, easeIn); break;
            case MotionPreset.FlipVertical:
                scaleY *= MathF.Max(0.06f, easeIn); break;
            case MotionPreset.SwingTop:
                rot += (1f - easeIn) * 28f * inten * MathF.Cos(pIn * MathF.PI * 2.5f); break;
            case MotionPreset.SwingBottom:
                rot -= (1f - easeIn) * 28f * inten * MathF.Cos(pIn * MathF.PI * 2.5f); break;
            case MotionPreset.DropIn:
                posY -= (1f - easeIn) * h * 0.35f * inten; break;
            case MotionPreset.BounceIn:
                float bScale = 1f + MathF.Sin(pIn * MathF.PI * 3f) * (1f - pIn) * 0.28f * inten;
                scaleX *= bScale; scaleY *= bScale; break;
            case MotionPreset.ElasticIn:
                float el = 1f - MathF.Cos(pIn * MathF.PI * 3.5f) * MathF.Exp(-pIn * 4.5f) * 0.35f * inten;
                scaleX *= el; scaleY *= el; break;
            case MotionPreset.FoldIn:
                scaleY *= MathF.Max(0.08f, easeIn); opacity *= pIn; break;
            case MotionPreset.ExpandIn:
                scaleX *= MathF.Max(0.08f, easeIn); opacity *= pIn; break;
            case MotionPreset.RollIn:
                posX -= (1f - easeIn) * w * 0.3f; rot -= (1f - easeIn) * 120f; break;
            case MotionPreset.HandheldShake:
                posX += MathF.Sin(t * 7.3f) * 8f * inten; posY += MathF.Cos(t * 5.9f) * 6f * inten;
                rot += MathF.Sin(t * 4.1f) * 0.8f * inten; scaleX *= 1.05f; scaleY *= 1.05f; break;
            case MotionPreset.Earthquake:
                posX += MathF.Sin(t * 38f) * 18f * inten; posY += MathF.Cos(t * 31f) * 14f * inten;
                rot += MathF.Sin(t * 27f) * 2.4f * inten; scaleX *= 1.09f; scaleY *= 1.09f; break;
            case MotionPreset.PulseBeat:
                float pulse = 1f + 0.05f * inten * MathF.Abs(MathF.Sin(t * MathF.PI * 2f));
                scaleX *= pulse; scaleY *= pulse; break;
            case MotionPreset.Heartbeat:
                float hb = 1f + 0.09f * inten * MathF.Pow(MathF.Max(0f, MathF.Sin(t * MathF.PI * 2.2f)), 4f);
                scaleX *= hb; scaleY *= hb; break;
            case MotionPreset.Wiggle:
                rot += MathF.Sin(t * 9f) * 5.5f * inten; break;
            case MotionPreset.FloatSmooth:
                posY += MathF.Sin(t * 2.4f) * h * 0.025f * inten; break;
            case MotionPreset.Levitate:
                posY += MathF.Sin(t * 3.2f) * h * 0.035f * inten; posX += MathF.Cos(t * 1.9f) * w * 0.012f * inten; break;
            case MotionPreset.Pendulum:
                rot += MathF.Sin(t * 3.0f) * 12f * inten; break;
            case MotionPreset.SwingLoop:
                rot += MathF.Sin(t * 4.5f) * 8f * inten; posX += MathF.Sin(t * 4.5f) * 18f * inten; break;
            case MotionPreset.SpinLoop:
                rot += t * 72f * inten; break;
            case MotionPreset.WaveMotion:
                posX += MathF.Sin(t * 3.6f) * 22f * inten; posY += MathF.Cos(t * 3.6f) * 12f * inten; break;
            case MotionPreset.JellySquash:
                scaleX *= 1f + MathF.Sin(t * 7f) * 0.07f * inten; scaleY *= 1f - MathF.Sin(t * 7f) * 0.07f * inten; break;
            case MotionPreset.BounceLoop:
                posY -= MathF.Abs(MathF.Sin(t * 4.2f)) * h * 0.045f * inten; break;
            case MotionPreset.BlinkPulse:
                opacity *= 0.45f + 0.55f * (0.5f + 0.5f * MathF.Sin(t * 8f)); break;
            case MotionPreset.FlashPop:
                opacity *= (MathF.Sin(t * 14f) > -0.6f) ? 1f : 0.3f; break;
            case MotionPreset.JitterMicro:
                posX += MathF.Sin(t * 53f) * 4f * inten; posY += MathF.Cos(t * 47f) * 4f * inten; break;
            case MotionPreset.RockSway:
                rot += MathF.Sin(t * 2.6f) * 6f * inten; scaleX *= 1.04f; scaleY *= 1.04f; break;
        }

        using var paint = new SKPaint
        {
            Color = new SKColor(255, 255, 255, (byte)Math.Round(opacity * 255f)),
            BlendMode = ToSkBlendMode(clip.Transform.BlendMode),
            IsAntialias = true
        };

        canvas.Save();
        canvas.Translate(w * 0.5f + posX, h * 0.5f + posY);
        if (Math.Abs(rot) > 1e-3f) canvas.RotateDegrees(rot);
        canvas.Scale(scaleX, scaleY);
        canvas.Translate(-w * 0.5f, -h * 0.5f);
        canvas.DrawImage(frame, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear), paint);
        canvas.Restore();
    }

    private SKImage? RenderSinglePhotoLayer(PhotoLayer layer, int w, int h)
    {
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        switch (layer.Kind)
        {
            case PhotoLayerKind.Image:
                if (!string.IsNullOrWhiteSpace(layer.SourceFilePath) && File.Exists(layer.SourceFilePath))
                {
                    var img = LoadCachedImage(layer.SourceFilePath);
                    if (img != null)
                        DrawAspectFit(canvas, img, w, h);
                }
                else
                {
                    using var sample = ResolveSampleOrProcedural(layer.ProceduralPreset, w, h, 1.5);
                    if (sample != null)
                        DrawAspectCover(canvas, sample, w, h);
                }
                break;

            case PhotoLayerKind.Text:
            {
                if (layer.TextStyle != null)
                {
                    TextOverlayRenderer.DrawStyledText(canvas, layer.TextStyle, w, h, 2.0, 10.0);
                }
                else
                {
                    var typeface = SKTypeface.FromFamilyName(layer.FontFamily, SKFontStyle.Bold) ?? SKTypeface.Default;
                    using var font = new SKFont(typeface, Math.Max(10f, layer.FontSize));
                    using var shadowPaint = new SKPaint { Color = new SKColor(0, 0, 0, 140), IsAntialias = true };
                    using var textPaint = new SKPaint { Color = ParseColor(layer.TextColorHex, SKColors.White), IsAntialias = true };
                    float tx = w * 0.08f;
                    float ty = h * 0.85f;
                    canvas.DrawText(layer.TextContent, tx + 3, ty + 4, font, shadowPaint);
                    canvas.DrawText(layer.TextContent, tx, ty, font, textPaint);
                }
                break;
            }

            case PhotoLayerKind.Shape:
            {
                using var shapePaint = new SKPaint
                {
                    Color = ParseColor(layer.ShapeColorHex, new SKColor(232, 155, 60)),
                    IsAntialias = true
                };
                canvas.DrawRoundRect(w * 0.35f, h * 0.35f, w * 0.3f, h * 0.3f, 24, 24, shapePaint);
                break;
            }
        }

        foreach (var stroke in layer.Strokes.Where(s => !s.OnMask))
            DrawStroke(canvas, stroke);

        if (layer.HasMask && layer.MaskEnabled && layer.Strokes.Any(s => s.OnMask))
        {
            using var maskSurface = SKSurface.Create(info);
            var maskCanvas = maskSurface.Canvas;
            maskCanvas.Clear(SKColors.White);
            foreach (var stroke in layer.Strokes.Where(s => s.OnMask))
                DrawStroke(maskCanvas, stroke);

            using var maskImg = maskSurface.Snapshot();
            using var dstInPaint = new SKPaint { BlendMode = SKBlendMode.DstIn };
            canvas.DrawImage(maskImg, 0, 0, new SKSamplingOptions(SKFilterMode.Linear), dstInPaint);
        }

        return surface.Snapshot();
    }

    private static void DrawStroke(SKCanvas canvas, BrushStroke stroke)
    {
        if (stroke.Points.Count == 0) return;

        var color = stroke.IsEraser
            ? SKColors.Transparent
            : ParseColor(stroke.ColorHex, SKColors.White);
        if (!stroke.IsEraser)
            color = color.WithAlpha((byte)Math.Clamp(stroke.Opacity * 255f, 1, 255));

        using var paint = new SKPaint
        {
            Color = color,
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            StrokeWidth = Math.Max(1f, stroke.Size),
            IsAntialias = true,
            BlendMode = stroke.IsEraser ? SKBlendMode.Clear : SKBlendMode.SrcOver
        };

        if (stroke.Hardness < 0.95f)
        {
            float sigma = (1f - stroke.Hardness) * Math.Max(1f, stroke.Size * 0.35f);
            paint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma);
        }

        if (stroke.Points.Count == 1)
        {
            var pt = stroke.Points[0];
            paint.Style = SKPaintStyle.Fill;
            canvas.DrawCircle(pt.X, pt.Y, Math.Max(1f, stroke.Size * 0.5f * pt.Pressure), paint);
            return;
        }

        using var path = new SKPath();
        path.MoveTo(stroke.Points[0].X, stroke.Points[0].Y);
        for (int i = 1; i < stroke.Points.Count; i++)
            path.LineTo(stroke.Points[i].X, stroke.Points[i].Y);
        canvas.DrawPath(path, paint);
    }

    private SKImage? ResolveAssetFrame(MediaAsset asset, int targetW, int targetH, double sourceTime)
    {
        if (!string.IsNullOrWhiteSpace(asset.ProceduralPreset) &&
            (asset.ProceduralPreset.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
             asset.ProceduralPreset.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)))
        {
            using var sample = ResolveSampleOrProcedural(asset.ProceduralPreset, targetW, targetH, sourceTime);
            if (sample == null) return null;
            var info = new SKImageInfo(targetW, targetH, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            DrawAspectCover(surface.Canvas, sample, targetW, targetH);
            return surface.Snapshot();
        }

        if (asset.Kind is MediaKind.ProceduralVideo or MediaKind.ProceduralImage)
        {
            return ProceduralMediaGenerator.RenderProceduralFrame(asset.ProceduralPreset, targetW, targetH, sourceTime);
        }

        if (asset.Kind == MediaKind.Image && !string.IsNullOrWhiteSpace(asset.FilePath) && File.Exists(asset.FilePath))
        {
            var img = LoadCachedImage(asset.FilePath);
            if (img == null) return null;
            var info = new SKImageInfo(targetW, targetH, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            surface.Canvas.Clear(SKColors.Black);
            DrawAspectFit(surface.Canvas, img, targetW, targetH);
            return surface.Snapshot();
        }

        if (asset.Kind == MediaKind.Video && !string.IsNullOrWhiteSpace(asset.FilePath))
        {
            string decodePath = (!string.IsNullOrWhiteSpace(asset.ProxyFilePath) && targetW <= 1920 && File.Exists(asset.ProxyFilePath))
                ? asset.ProxyFilePath
                : asset.FilePath;
            var decoded = FfmpegBridge.DecodeVideoFrame(decodePath, sourceTime, targetW, targetH);
            if (decoded != null) return decoded;
            return ProceduralMediaGenerator.RenderProceduralFrame(ProceduralMediaGenerator.SmpteBarsPreset, targetW, targetH, sourceTime);
        }

        return null;
    }

    private SKImage? ResolveSampleOrProcedural(string? preset, int w, int h, double timeSeconds)
    {
        if (!string.IsNullOrWhiteSpace(preset))
        {
            string? resolved = SampleAssetCatalog.ResolveSamplePath(preset);
            if (resolved != null)
            {
                var cached = LoadCachedImage(resolved);
                if (cached != null) return CloneSkImage(cached);
            }
        }
        return ProceduralMediaGenerator.RenderProceduralFrame(preset, w, h, timeSeconds);
    }

    private SKImage? LoadCachedImage(string filePath)
    {
        lock (_assetLock)
        {
            if (_imageCache.TryGetValue(filePath, out var existing))
                return existing;
            var img = FfmpegBridge.ImportAndDecodeImage(filePath, 3840);
            if (img != null)
            {
                if (_imageCache.Count > 24)
                {
                    foreach (var old in _imageCache.Values) old.Dispose();
                    _imageCache.Clear();
                }
                _imageCache[filePath] = img;
            }
            return img;
        }
    }

    private static void DrawAspectFit(SKCanvas canvas, SKImage img, int targetW, int targetH)
    {
        float scale = Math.Min((float)targetW / img.Width, (float)targetH / img.Height);
        float drawW = img.Width * scale;
        float drawH = img.Height * scale;
        float x = (targetW - drawW) * 0.5f;
        float y = (targetH - drawH) * 0.5f;
        canvas.DrawImage(img, new SKRect(x, y, x + drawW, y + drawH), new SKSamplingOptions(SKFilterMode.Linear));
    }

    private static void DrawAspectCover(SKCanvas canvas, SKImage img, int targetW, int targetH)
    {
        float scale = Math.Max((float)targetW / img.Width, (float)targetH / img.Height);
        float drawW = img.Width * scale;
        float drawH = img.Height * scale;
        float x = (targetW - drawW) * 0.5f;
        float y = (targetH - drawH) * 0.5f;
        canvas.DrawImage(img, new SKRect(x, y, x + drawW, y + drawH), new SKSamplingOptions(SKFilterMode.Linear));
    }

    private static SKImage CloneSkImage(SKImage source)
    {
        var info = new SKImageInfo(source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.DrawImage(source, 0, 0);
        return surface.Snapshot();
    }

    private static SKImage RenderShaderToNewImage(SKShader shader, int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        using var paint = new SKPaint { Shader = shader };
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawRect(0, 0, width, height, paint);
        return surface.Snapshot();
    }

    public static SKBlendMode ToSkBlendMode(BlendModeKind kind) => kind switch
    {
        BlendModeKind.Multiply => SKBlendMode.Multiply,
        BlendModeKind.Screen => SKBlendMode.Screen,
        BlendModeKind.Overlay => SKBlendMode.Overlay,
        BlendModeKind.SoftLight => SKBlendMode.SoftLight,
        BlendModeKind.HardLight => SKBlendMode.HardLight,
        BlendModeKind.ColorDodge => SKBlendMode.ColorDodge,
        BlendModeKind.ColorBurn => SKBlendMode.ColorBurn,
        BlendModeKind.Difference => SKBlendMode.Difference,
        BlendModeKind.Lighten => SKBlendMode.Lighten,
        BlendModeKind.Darken => SKBlendMode.Darken,
        BlendModeKind.Hue => SKBlendMode.Hue,
        BlendModeKind.Saturation => SKBlendMode.Saturation,
        BlendModeKind.Color => SKBlendMode.Color,
        BlendModeKind.Luminosity => SKBlendMode.Luminosity,
        _ => SKBlendMode.SrcOver
    };

    public static SKColor ParseColor(string? hex, SKColor fallback)
    {
        if (!string.IsNullOrWhiteSpace(hex) && SKColor.TryParse(hex, out var c))
            return c;
        return fallback;
    }
}
