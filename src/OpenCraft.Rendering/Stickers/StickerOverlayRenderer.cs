using OpenCraft.Core.Stickers;
using OpenCraft.Core.Workspace;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Text;
using SkiaSharp;

namespace OpenCraft.Rendering.Stickers;

/// <summary>
/// Renders all 32 procedural animated HUD/vector stickers PLUS 480+ Microsoft Fluent Emoji 3D PNG stickers (MIT) with bounded LRU decode caching.
/// </summary>
public static class StickerOverlayRenderer
{
    private static readonly BoundedLruCache<string, SKImage> ImageCache = new(64, StringComparer.OrdinalIgnoreCase);

    public static void ClearCache() => ImageCache.Clear();

    private static SKImage? ResolveStickerImage(StickerSettings sticker)
    {
        string? path = sticker.ImageFilePath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            if (!string.IsNullOrWhiteSpace(sticker.ImageStickerId))
            {
                string file = sticker.ImageStickerId.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                    ? sticker.ImageStickerId
                    : sticker.ImageStickerId + ".png";
                string candidate = Path.Combine(AppContext.BaseDirectory, "Presets", "Stickers", file);
                if (File.Exists(candidate)) path = candidate;
            }
        }
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        if (ImageCache.TryGet(path, out var cached)) return cached;
        var decoded = SKImage.FromEncodedData(path);
        if (decoded != null) ImageCache.Set(path, decoded);
        return decoded;
    }
    public static void DrawSticker(
        SKCanvas canvas,
        StickerSettings sticker,
        int canvasWidth,
        int canvasHeight,
        double localTimeSec,
        float offsetX = 0f,
        float offsetY = 0f,
        float scaleX = 1f,
        float scaleY = 1f,
        float rotationDeg = 0f,
        float opacity = 1f)
    {
        float alpha = Math.Clamp(opacity, 0f, 1f);
        if (alpha <= 0.01f) return;

        float unit = MathF.Min(canvasWidth, canvasHeight) / 1080f;
        float t = (float)localTimeSec;
        float pop = sticker.Animated ? Math.Clamp(t / 0.22f, 0.25f, 1f) : 1f;
        float pulse = sticker.Animated ? 1f + 0.035f * MathF.Sin(t * 5.2f) : 1f;

        SKColor pri = SkiaFrameCompositor.ParseColor(sticker.PrimaryColorHex, new SKColor(255, 45, 70)).WithAlpha((byte)(255 * alpha));
        SKColor sec = SkiaFrameCompositor.ParseColor(sticker.SecondaryColorHex, SKColors.White).WithAlpha((byte)(255 * alpha));

        canvas.Save();
        canvas.Translate(canvasWidth * 0.5f + offsetX, canvasHeight * 0.5f + offsetY);
        if (MathF.Abs(rotationDeg) > 1e-3f) canvas.RotateDegrees(rotationDeg);
        float s = Math.Clamp(sticker.Scale, 0.1f, 5f) * unit * pop;
        canvas.Scale(scaleX * s, scaleY * s);

        using var fillP = new SKPaint { Color = pri, IsAntialias = true };
        using var secP = new SKPaint { Color = sec, IsAntialias = true };
        using var strokeP = new SKPaint { Color = sec, Style = SKPaintStyle.Stroke, StrokeWidth = 6f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true };
        using var priStrokeP = new SKPaint { Color = pri, Style = SKPaintStyle.Stroke, StrokeWidth = 8f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true };
        var tf = TextOverlayRenderer.ResolveTypeface("Montserrat", bold: true, italic: false);
        using var font = new SKFont(tf, 34f) { Edging = SKFontEdging.Antialias, Subpixel = true };

        string lbl = string.IsNullOrWhiteSpace(sticker.Label)
            ? (StickerCatalog.Items.FirstOrDefault(i => i.Kind == sticker.Kind)?.DefaultLabel ?? "")
            : sticker.Label;

        if (sticker.Kind == StickerKind.CustomImage || !string.IsNullOrWhiteSpace(sticker.ImageFilePath))
        {
            var img = ResolveStickerImage(sticker);
            if (img != null)
            {
                canvas.Scale(pulse, pulse);
                const float size = 240f;
                var dst = new SKRect(-size * 0.5f, -size * 0.5f, size * 0.5f, size * 0.5f);
                using var imgPaint = new SKPaint
                {
                    Color = new SKColor(255, 255, 255, (byte)(255 * alpha)),
                    IsAntialias = true,
                    ImageFilter = SKImageFilter.CreateDropShadow(0, 6, 10, 10, new SKColor(0, 0, 0, (byte)(110 * alpha)))
                };
                canvas.DrawImage(img, dst, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), imgPaint);
            }
            canvas.Restore();
            return;
        }

        switch (sticker.Kind)
        {
            case StickerKind.SubscribeButton:
            case StickerKind.LikeThumb:
            case StickerKind.NotificationBell:
            case StickerKind.ShareBadge:
            case StickerKind.FollowPill:
            case StickerKind.LiveBadge:
            case StickerKind.Badge4kUhd:
            case StickerKind.BadgeRaw12Bit:
            {
                canvas.Scale(pulse, pulse);
                float tw = font.MeasureText(lbl);
                float pw = Math.Max(220f, tw + 88f);
                var rect = new SKRect(-pw * 0.5f, -44f, pw * 0.5f, 44f);
                fillP.ImageFilter = SKImageFilter.CreateDropShadow(0, 6, 12, 12, new SKColor(0, 0, 0, (byte)(150 * alpha)));
                canvas.DrawRoundRect(rect, 22f, 22f, fillP);
                fillP.ImageFilter = null;
                canvas.DrawText(lbl, -tw * 0.5f, 12f, font, secP);
                break;
            }
            case StickerKind.ArrowHandDrawn:
            case StickerKind.ArrowNeon:
            {
                if (sticker.Kind == StickerKind.ArrowNeon)
                    priStrokeP.ImageFilter = SKImageFilter.CreateDropShadow(0, 0, 12, 12, pri);
                using var path = new SKPath();
                path.MoveTo(-110, 40);
                path.QuadTo(-10, -45, 95, -20);
                canvas.DrawPath(path, priStrokeP);
                canvas.DrawLine(62, -48, 98, -20, priStrokeP);
                canvas.DrawLine(68, 12, 98, -20, priStrokeP);
                break;
            }
            case StickerKind.HighlightCircle:
            {
                priStrokeP.StrokeWidth = 10f;
                canvas.DrawOval(0, 0, 130 * pulse, 82 * pulse, priStrokeP);
                break;
            }
            case StickerKind.CalloutFrame:
            {
                var r = new SKRect(-150, -85, 150, 85);
                priStrokeP.StrokeWidth = 6f;
                canvas.DrawRoundRect(r, 14, 14, priStrokeP);
                using var pill = new SKPaint { Color = pri, IsAntialias = true };
                canvas.DrawRoundRect(new SKRect(-135, -104, 15, -66), 8, 8, pill);
                using var smFont = new SKFont(tf, 22f);
                canvas.DrawText(string.IsNullOrEmpty(lbl) ? "DÉTAIL" : lbl, -120, -79, smFont, secP);
                break;
            }
            case StickerKind.RedCross:
                priStrokeP.StrokeWidth = 18f;
                canvas.DrawLine(-68, -68, 68, 68, priStrokeP);
                canvas.DrawLine(68, -68, -68, 68, priStrokeP);
                break;
            case StickerKind.GreenCheck:
                priStrokeP.StrokeWidth = 18f;
                canvas.DrawLine(-72, 6, -18, 62, priStrokeP);
                canvas.DrawLine(-18, 62, 78, -56, priStrokeP);
                break;
            case StickerKind.SpeechBubble:
            {
                float tw = font.MeasureText(lbl);
                float bw = Math.Max(240f, tw + 70f);
                var r = new SKRect(-bw * 0.5f, -52, bw * 0.5f, 44);
                canvas.DrawRoundRect(r, 26, 26, fillP);
                using var tail = new SKPath();
                tail.MoveTo(-30, 42); tail.LineTo(-55, 78); tail.LineTo(4, 42); tail.Close();
                canvas.DrawPath(tail, fillP);
                canvas.DrawText(lbl, -tw * 0.5f, 8, font, secP);
                break;
            }
            case StickerKind.QuestionBurst:
            case StickerKind.ExclamationAlert:
            {
                canvas.Scale(pulse, pulse);
                canvas.DrawCircle(0, 0, 74, fillP);
                using var bigFont = new SKFont(tf, 96f);
                float tw = bigFont.MeasureText(lbl);
                canvas.DrawText(lbl, -tw * 0.5f, 34, bigFont, secP);
                break;
            }
            case StickerKind.StarRating:
            {
                for (int i = -2; i <= 2; i++)
                    DrawStar(canvas, i * 54f, 0f, 22f, fillP);
                break;
            }
            case StickerKind.RecViewfinder:
            {
                float blink = sticker.Animated && MathF.Sin(t * 5.5f) < -0.2f ? 0.35f : 1f;
                using var dot = new SKPaint { Color = pri.WithAlpha((byte)(255 * alpha * blink)), IsAntialias = true };
                canvas.DrawCircle(-78, 0, 18, dot);
                using var hudFont = new SKFont(TextOverlayRenderer.ResolveTypeface("JetBrains Mono", true, false), 42f);
                canvas.DrawText("REC", -46, 15, hudFont, secP);
                strokeP.StrokeWidth = 5f;
                canvas.DrawLine(-135, -48, -105, -48, strokeP); canvas.DrawLine(-135, -48, -135, -18, strokeP);
                canvas.DrawLine(135, -48, 105, -48, strokeP); canvas.DrawLine(135, -48, 135, -18, strokeP);
                canvas.DrawLine(-135, 48, -105, 48, strokeP); canvas.DrawLine(-135, 48, -135, 18, strokeP);
                canvas.DrawLine(135, 48, 105, 48, strokeP); canvas.DrawLine(135, 48, 135, 18, strokeP);
                break;
            }
            case StickerKind.LowBatteryHud:
            {
                strokeP.StrokeWidth = 6f;
                canvas.DrawRoundRect(new SKRect(-86, -38, 72, 38), 10, 10, strokeP);
                canvas.DrawRoundRect(new SKRect(74, -14, 90, 14), 4, 4, secP);
                canvas.DrawRoundRect(new SKRect(-74, -26, -42, 26), 5, 5, fillP);
                using var smFont = new SKFont(tf, 24f);
                canvas.DrawText(lbl, -26, 9, smFont, secP);
                break;
            }
            case StickerKind.SafeCrosshair:
            {
                priStrokeP.StrokeWidth = 5f;
                canvas.DrawCircle(0, 0, 52, priStrokeP);
                canvas.DrawLine(-86, 0, -24, 0, priStrokeP); canvas.DrawLine(24, 0, 86, 0, priStrokeP);
                canvas.DrawLine(0, -86, 0, -24, priStrokeP); canvas.DrawLine(0, 24, 0, 86, priStrokeP);
                break;
            }
            case StickerKind.LoadingBar:
            {
                float fillW = 260f * (sticker.Animated ? (t * 0.35f) % 1f : 0.72f);
                strokeP.StrokeWidth = 4f;
                canvas.DrawRoundRect(new SKRect(-135, -22, 135, 22), 12, 12, strokeP);
                canvas.DrawRoundRect(new SKRect(-130, -17, -130 + fillW, 17), 9, 9, fillP);
                using var smFont = new SKFont(tf, 20f);
                float tw = smFont.MeasureText(lbl);
                canvas.DrawText(lbl, -tw * 0.5f, -34, smFont, secP);
                break;
            }
            case StickerKind.CountdownBadge:
            {
                int secLeft = sticker.Animated ? Math.Max(1, 3 - ((int)t % 3)) : 3;
                canvas.DrawCircle(0, 0, 74, fillP);
                strokeP.StrokeWidth = 6f;
                canvas.DrawCircle(0, 0, 86, strokeP);
                using var big = new SKFont(tf, 84f);
                string txt = secLeft.ToString();
                canvas.DrawText(txt, -big.MeasureText(txt) * 0.5f, 30, big, secP);
                break;
            }
            case StickerKind.AudioEqualizer:
            {
                for (int i = -6; i <= 6; i++)
                {
                    float amp = 22f + 56f * MathF.Abs(MathF.Sin(t * 7f + i * 0.7f));
                    using var bar = new SKPaint { Color = i % 2 == 0 ? pri : sec, IsAntialias = true };
                    canvas.DrawRoundRect(new SKRect(i * 20 - 6, -amp, i * 20 + 6, amp), 5, 5, bar);
                }
                break;
            }
            case StickerKind.TimecodeHud:
            {
                using var bg = new SKPaint { Color = new SKColor(12, 14, 20, (byte)(215 * alpha)), IsAntialias = true };
                canvas.DrawRoundRect(new SKRect(-165, -34, 165, 34), 10, 10, bg);
                canvas.DrawRect(new SKRect(-165, -34, -155, 34), secP);
                using var mono = new SKFont(TextOverlayRenderer.ResolveTypeface("JetBrains Mono", true, false), 28f);
                string tc = $"{lbl}  {TimeSpan.FromSeconds(Math.Max(0, localTimeSec)):mm\\:ss}";
                canvas.DrawText(tc, -140, 10, mono, fillP);
                break;
            }
            case StickerKind.PriceTag:
            {
                using var tag = new SKPath();
                tag.MoveTo(-125, -42); tag.LineTo(95, -42); tag.LineTo(140, 0); tag.LineTo(95, 42); tag.LineTo(-125, 42); tag.Close();
                canvas.DrawPath(tag, fillP);
                canvas.DrawCircle(104, 0, 9, secP);
                canvas.DrawText(lbl, -104, 12, font, secP);
                break;
            }
            case StickerKind.SparkleStars:
                DrawStar(canvas, 0, 0, 54 * pulse, fillP);
                DrawStar(canvas, -84, -46, 26, secP);
                DrawStar(canvas, 82, 42, 30, secP);
                break;
            case StickerKind.FloatingHearts:
                DrawHeart(canvas, 0, -10 * MathF.Sin(t * 3f), 58 * pulse, fillP);
                DrawHeart(canvas, -76, -34, 28, secP);
                DrawHeart(canvas, 78, -22, 32, secP);
                break;
            case StickerKind.ConfettiPop:
            {
                SKColor[] cols = [pri, sec, new SKColor(250, 204, 21), new SKColor(16, 232, 138), new SKColor(168, 85, 247)];
                for (int i = 0; i < 18; i++)
                {
                    float ang = i * 0.35f;
                    float dist = 35f + ((i * 23 + (int)(t * 45)) % 95);
                    using var cp = new SKPaint { Color = cols[i % cols.Length].WithAlpha((byte)(255 * alpha)), IsAntialias = true };
                    canvas.DrawRoundRect(new SKRect(MathF.Cos(ang) * dist - 8, MathF.Sin(ang) * dist - 4, MathF.Cos(ang) * dist + 8, MathF.Sin(ang) * dist + 4), 2, 2, cp);
                }
                break;
            }
            case StickerKind.LightningBolt:
            {
                using var bolt = new SKPath();
                bolt.MoveTo(18, -95); bolt.LineTo(-52, 8); bolt.LineTo(-4, 8);
                bolt.LineTo(-26, 95); bolt.LineTo(56, -14); bolt.LineTo(8, -14); bolt.Close();
                canvas.DrawPath(bolt, fillP);
                break;
            }
            case StickerKind.BreakingNewsBanner:
            {
                float tw = font.MeasureText(lbl);
                float bw = Math.Max(380f, tw + 140f);
                canvas.DrawRoundRect(new SKRect(-bw * 0.5f, -38, bw * 0.5f, 38), 8, 8, fillP);
                using var tagBg = new SKPaint { Color = new SKColor(15, 18, 26, (byte)(240 * alpha)), IsAntialias = true };
                canvas.DrawRoundRect(new SKRect(-bw * 0.5f + 8, -28, -bw * 0.5f + 102, 28), 6, 6, tagBg);
                using var liveF = new SKFont(tf, 22f);
                canvas.DrawText("LIVE", -bw * 0.5f + 26, 8, liveF, secP);
                canvas.DrawText(lbl, -bw * 0.5f + 122, 12, font, secP);
                break;
            }
            case StickerKind.GpsLocationPin:
            {
                float tw = font.MeasureText(lbl);
                float bw = Math.Max(240f, tw + 110f);
                using var bg = new SKPaint { Color = new SKColor(14, 16, 24, (byte)(220 * alpha)), IsAntialias = true };
                canvas.DrawRoundRect(new SKRect(-bw * 0.5f, -36, bw * 0.5f, 36), 36, 36, bg);
                canvas.DrawCircle(-bw * 0.5f + 38, -4, 16, fillP);
                canvas.DrawCircle(-bw * 0.5f + 38, -4, 6, secP);
                canvas.DrawText(lbl, -bw * 0.5f + 72, 12, font, secP);
                break;
            }
        }

        canvas.Restore();
    }

    private static void DrawStar(SKCanvas canvas, float cx, float cy, float r, SKPaint paint)
    {
        using var p = new SKPath();
        for (int i = 0; i < 10; i++)
        {
            float rad = i % 2 == 0 ? r : r * 0.44f;
            float a = -MathF.PI * 0.5f + i * MathF.PI / 5f;
            float x = cx + MathF.Cos(a) * rad;
            float y = cy + MathF.Sin(a) * rad;
            if (i == 0) p.MoveTo(x, y); else p.LineTo(x, y);
        }
        p.Close();
        canvas.DrawPath(p, paint);
    }

    private static void DrawHeart(SKCanvas canvas, float cx, float cy, float sz, SKPaint paint)
    {
        using var p = new SKPath();
        p.MoveTo(cx, cy + sz * 0.65f);
        p.CubicTo(cx - sz * 0.9f, cy + sz * 0.1f, cx - sz * 0.7f, cy - sz * 0.75f, cx, cy - sz * 0.25f);
        p.CubicTo(cx + sz * 0.7f, cy - sz * 0.75f, cx + sz * 0.9f, cy + sz * 0.1f, cx, cy + sz * 0.65f);
        p.Close();
        canvas.DrawPath(p, paint);
    }
}
