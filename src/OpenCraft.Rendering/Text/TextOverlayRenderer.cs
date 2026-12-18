using OpenCraft.Core.Text;
using OpenCraft.Rendering.Compositor;
using SkiaSharp;

namespace OpenCraft.Rendering.Text;

/// <summary>
/// Rich CapCut / After Effects typography renderer with system fonts, outlines, drop shadows, gradient fills, pill boxes, and 8 animations.
/// </summary>
public static class TextOverlayRenderer
{
    private static readonly object FontLock = new();
    private static readonly Dictionary<string, (SKTypeface? Regular, SKTypeface? Bold)> CustomFonts = new(StringComparer.OrdinalIgnoreCase);

    public static int LoadCustomFontsFromDirectory(string directory)
    {
        if (!Directory.Exists(directory)) return 0;
        int loaded = 0;
        lock (FontLock)
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*.*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext is not ".ttf" and not ".otf") continue;
                try
                {
                    var tf = SKTypeface.FromFile(file);
                    if (tf == null || string.IsNullOrWhiteSpace(tf.FamilyName)) continue;
                    bool isBold = tf.FontWeight >= 600 || file.Contains("Bold", StringComparison.OrdinalIgnoreCase);
                    if (!CustomFonts.TryGetValue(tf.FamilyName, out var pair))
                        pair = (null, null);

                    CustomFonts[tf.FamilyName] = isBold ? (pair.Regular, tf) : (tf, pair.Bold);
                    loaded++;
                }
                catch { }
            }
        }
        return loaded;
    }

    public static SKTypeface ResolveTypeface(string? fontFamily, bool bold, bool italic)
    {
        if (!string.IsNullOrWhiteSpace(fontFamily))
        {
            lock (FontLock)
            {
                if (CustomFonts.TryGetValue(fontFamily.Trim(), out var pair))
                {
                    var custom = bold ? (pair.Bold ?? pair.Regular) : (pair.Regular ?? pair.Bold);
                    if (custom != null) return custom;
                }
            }
        }

        var weight = bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal;
        var slant = italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;
        return SKTypeface.FromFamilyName(fontFamily, new SKFontStyle(weight, SKFontStyleWidth.Normal, slant))
               ?? SKTypeface.Default;
    }

    public static IReadOnlyList<string> GetInstalledFontFamilies()
    {
        var list = new List<string>();
        lock (FontLock)
        {
            list.AddRange(CustomFonts.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase));
        }

        foreach (string sysFont in SKFontManager.Default.FontFamilies
                     .Where(f => !string.IsNullOrWhiteSpace(f))
                     .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (!list.Contains(sysFont, StringComparer.OrdinalIgnoreCase))
                list.Add(sysFont);
        }
        return list;
    }

    public static void DrawStyledText(
        SKCanvas canvas,
        TextStyleSettings style,
        int canvasWidth,
        int canvasHeight,
        double localTimeSec,
        double clipDurationSec,
        float baseOffsetX = 0f,
        float baseOffsetY = 0f,
        float baseScaleX = 1f,
        float baseScaleY = 1f,
        float baseRotationDeg = 0f,
        float baseOpacity = 1f)
    {
        if (string.IsNullOrEmpty(style.Text)) return;

        float animDur = Math.Max(0.05f, (float)style.AnimationDurationSec);
        float pIn = Math.Clamp((float)(localTimeSec / animDur), 0f, 1f);
        float pOut = clipDurationSec > 0
            ? Math.Clamp((float)((clipDurationSec - localTimeSec) / Math.Min(0.35, clipDurationSec * 0.25)), 0f, 1f)
            : 1f;

        string textToDraw = style.Text;
        float alphaMul = 1f;
        float scaleMul = 1f;
        float animShiftX = 0f;
        float animShiftY = 0f;
        float glitchJitter = 0f;

        switch (style.Animation)
        {
            case TextAnimationKind.Fade:
                alphaMul = (0.35f + 0.65f * EaseOutCubic(pIn)) * pOut;
                break;
            case TextAnimationKind.Typewriter:
                int count = Math.Clamp((int)Math.Ceiling(style.Text.Length * Math.Max(0.25f, pIn)), 1, style.Text.Length);
                textToDraw = style.Text[..count];
                alphaMul = pOut;
                break;
            case TextAnimationKind.PopBounce:
            {
                float s = pIn < 1f ? EaseOutBack(Math.Max(0.35f, pIn)) : 1f;
                scaleMul = Math.Max(0.55f, s);
                alphaMul = (0.75f + 0.25f * EaseOutCubic(pIn)) * pOut;
                break;
            }
            case TextAnimationKind.SlideUp:
                animShiftY = (1f - EaseOutCubic(pIn)) * canvasHeight * 0.07f;
                alphaMul = (0.75f + 0.25f * EaseOutCubic(pIn)) * pOut;
                break;
            case TextAnimationKind.SlideLeft:
                animShiftX = (1f - EaseOutCubic(pIn)) * canvasWidth * 0.11f;
                alphaMul = (0.75f + 0.25f * EaseOutCubic(pIn)) * pOut;
                break;
            case TextAnimationKind.ZoomIn:
                scaleMul = 0.72f + 0.28f * EaseOutCubic(pIn);
                alphaMul = (0.75f + 0.25f * EaseOutCubic(pIn)) * pOut;
                break;
            case TextAnimationKind.Glitch:
                if (pIn < 0.99f)
                    glitchJitter = MathF.Sin((float)localTimeSec * 90f) * (1f - pIn) * 14f;
                alphaMul = pOut;
                break;
            case TextAnimationKind.LowerThird:
                animShiftX = -(1f - EaseOutCubic(pIn)) * canvasWidth * 0.12f;
                alphaMul = (0.75f + 0.25f * EaseOutCubic(pIn)) * pOut;
                break;
            case TextAnimationKind.Karaoke:
            {
                string[] words = style.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int wIdx = words.Length > 0 ? Math.Clamp((int)(pIn * words.Length), 0, words.Length - 1) : 0;
                scaleMul = 1f + 0.04f * MathF.Sin((float)localTimeSec * 10f);
                alphaMul = pOut;
                _ = wIdx;
                break;
            }
            case TextAnimationKind.WordPop:
            {
                string[] words = style.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int showCount = Math.Clamp((int)Math.Ceiling(words.Length * Math.Max(0.25f, pIn)), 1, Math.Max(1, words.Length));
                if (words.Length > 0) textToDraw = string.Join(' ', words.Take(showCount));
                scaleMul = 0.88f + 0.12f * EaseOutBack(Math.Max(0.3f, pIn));
                alphaMul = pOut;
                break;
            }
            case TextAnimationKind.TrackingIn:
                scaleMul = 1.18f - 0.18f * EaseOutCubic(pIn);
                alphaMul = (0.4f + 0.6f * EaseOutCubic(pIn)) * pOut;
                break;
            case TextAnimationKind.WaveText:
                animShiftY = MathF.Sin((float)localTimeSec * 5.2f) * canvasHeight * 0.018f;
                alphaMul = (0.75f + 0.25f * EaseOutCubic(pIn)) * pOut;
                break;
            case TextAnimationKind.BounceText:
                animShiftY = -MathF.Abs(MathF.Sin((float)localTimeSec * 6.5f)) * canvasHeight * 0.032f;
                alphaMul = pOut;
                break;
            case TextAnimationKind.NeonFlicker:
                float fl = MathF.Sin((float)localTimeSec * 42f) * MathF.Cos((float)localTimeSec * 19f);
                alphaMul = (fl > -0.45f ? 1f : 0.45f) * pOut;
                break;
            case TextAnimationKind.DecodeHacker:
            {
                int reveal = Math.Clamp((int)Math.Floor(style.Text.Length * Math.Max(0.2f, pIn)), 0, style.Text.Length);
                if (reveal < style.Text.Length)
                {
                    const string glyphPool = "01#@$%&*+=XZ79";
                    var chars = style.Text.ToCharArray();
                    int seed = (int)(localTimeSec * 24.0);
                    for (int ci = reveal; ci < chars.Length; ci++)
                        if (!char.IsWhiteSpace(chars[ci]))
                            chars[ci] = glyphPool[(ci * 7 + seed) % glyphPool.Length];
                    textToDraw = new string(chars);
                }
                alphaMul = pOut;
                break;
            }
            case TextAnimationKind.RollCredits:
                float rollProg = clipDurationSec > 0.1 ? (float)Math.Clamp(localTimeSec / clipDurationSec, 0, 1) : 0.5f;
                animShiftY = (0.45f - rollProg * 0.90f) * canvasHeight;
                alphaMul = pOut;
                break;
            case TextAnimationKind.RevealMask:
                animShiftY = (1f - EaseOutCubic(pIn)) * canvasHeight * 0.045f;
                alphaMul = EaseOutCubic(pIn) * pOut;
                break;
        }

        alphaMul = Math.Clamp(alphaMul * baseOpacity, 0f, 1f);
        if (alphaMul <= 0.01f) return;

        var typeface = ResolveTypeface(style.FontFamily, style.Bold, style.Italic);

        float fontSize = Math.Max(10f, style.FontSize * (canvasHeight / 1080f));
        using var font = new SKFont(typeface, fontSize)
        {
            Embolden = style.Bold && typeface.FontWeight < 600,
            SkewX = style.Italic && !typeface.IsItalic ? -0.22f : 0f,
            Edging = SKFontEdging.Antialias,
            Subpixel = true
        };

        string[] lines = textToDraw.Replace("\r\n", "\n").Split('\n');
        float lineHeightPx = fontSize * Math.Max(0.8f, style.LineHeight);
        var lineWidths = new float[lines.Length];
        float maxW = 0f;
        for (int i = 0; i < lines.Length; i++)
        {
            float lw = font.MeasureText(lines[i]) + Math.Max(0, lines[i].Length - 1) * style.LetterSpacing;
            lineWidths[i] = lw;
            if (lw > maxW) maxW = lw;
        }
        float totalH = lines.Length * lineHeightPx;

        float anchorX = style.Alignment switch
        {
            TextAlignKind.Left => canvasWidth * 0.08f,
            TextAlignKind.Right => canvasWidth * 0.92f - maxW,
            _ => (canvasWidth - maxW) * 0.5f
        };
        float anchorY = style.Animation == TextAnimationKind.LowerThird
            ? canvasHeight * 0.80f - totalH * 0.5f
            : canvasHeight * 0.50f - totalH * 0.5f;

        float centerX = anchorX + maxW * 0.5f + baseOffsetX + animShiftX + glitchJitter;
        float centerY = anchorY + totalH * 0.5f + baseOffsetY + animShiftY;

        canvas.Save();
        canvas.Translate(centerX, centerY);
        if (MathF.Abs(baseRotationDeg) > 1e-3f) canvas.RotateDegrees(baseRotationDeg);
        canvas.Scale(scaleMul * Math.Clamp(baseScaleX, 0.05f, 10f), scaleMul * Math.Clamp(baseScaleY, 0.05f, 10f));
        canvas.Translate(-maxW * 0.5f, -totalH * 0.5f);

        // Background pill box
        if (style.BoxEnabled)
        {
            float pad = style.BoxPadding * (canvasHeight / 1080f);
            var boxRect = new SKRect(-pad, -pad * 0.7f, maxW + pad, totalH + pad * 0.4f);
            var boxCol = SkiaFrameCompositor.ParseColor(style.BoxColorHex, new SKColor(20, 24, 34, 210));
            boxCol = boxCol.WithAlpha((byte)(boxCol.Alpha * alphaMul));
            using var boxPaint = new SKPaint { Color = boxCol, IsAntialias = true };
            canvas.DrawRoundRect(boxRect, style.BoxCornerRadius, style.BoxCornerRadius, boxPaint);

            if (style.Animation == TextAnimationKind.LowerThird)
            {
                using var barPaint = new SKPaint { Color = new SKColor(232, 155, 60, (byte)(255 * alphaMul)), IsAntialias = true };
                canvas.DrawRoundRect(new SKRect(-pad, -pad * 0.7f, -pad + 6f, totalH + pad * 0.4f), 3, 3, barPaint);
            }
        }

        var fillStart = SkiaFrameCompositor.ParseColor(style.FillColorHex, SKColors.White);
        fillStart = fillStart.WithAlpha((byte)(fillStart.Alpha * alphaMul));

        using var fillPaint = new SKPaint { Color = fillStart, IsAntialias = true };
        if (!string.IsNullOrWhiteSpace(style.GradientEndHex))
        {
            var fillEnd = SkiaFrameCompositor.ParseColor(style.GradientEndHex, fillStart);
            fillEnd = fillEnd.WithAlpha((byte)(fillEnd.Alpha * alphaMul));
            fillPaint.Color = SKColors.White;
            fillPaint.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0),
                new SKPoint(0, totalH),
                [fillStart, fillEnd],
                SKShaderTileMode.Clamp);
        }

        if (style.ShadowEnabled)
        {
            var shCol = SkiaFrameCompositor.ParseColor(style.ShadowColorHex, new SKColor(0, 0, 0, 170));
            shCol = shCol.WithAlpha((byte)(shCol.Alpha * alphaMul));
            fillPaint.ImageFilter = SKImageFilter.CreateDropShadow(
                style.ShadowOffsetX, style.ShadowOffsetY, style.ShadowBlur * 0.5f, style.ShadowBlur * 0.5f, shCol);
        }

        SKPaint? strokePaint = null;
        if (style.StrokeWidth > 0.2f)
        {
            var stCol = SkiaFrameCompositor.ParseColor(style.StrokeColorHex, SKColors.Black);
            stCol = stCol.WithAlpha((byte)(stCol.Alpha * alphaMul));
            strokePaint = new SKPaint
            {
                Color = stCol,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = style.StrokeWidth * (canvasHeight / 1080f),
                StrokeJoin = SKStrokeJoin.Round,
                IsAntialias = true
            };
        }

        try
        {
            for (int i = 0; i < lines.Length; i++)
            {
                float lx = style.Alignment switch
                {
                    TextAlignKind.Left => 0f,
                    TextAlignKind.Right => maxW - lineWidths[i],
                    _ => (maxW - lineWidths[i]) * 0.5f
                };
                float ly = (i + 0.82f) * lineHeightPx;

                if (style.Animation == TextAnimationKind.Glitch && MathF.Abs(glitchJitter) > 0.5f)
                {
                    using var cyanP = new SKPaint { Color = new SKColor(0, 240, 255, (byte)(180 * alphaMul)), IsAntialias = true };
                    using var magP = new SKPaint { Color = new SKColor(255, 40, 140, (byte)(180 * alphaMul)), IsAntialias = true };
                    canvas.DrawText(lines[i], lx - 4, ly, font, cyanP);
                    canvas.DrawText(lines[i], lx + 4, ly, font, magP);
                }

                if (strokePaint != null)
                    canvas.DrawText(lines[i], lx, ly, font, strokePaint);

                canvas.DrawText(lines[i], lx, ly, font, fillPaint);
            }
        }
        finally
        {
            strokePaint?.Dispose();
        }

        canvas.Restore();
    }

    private static float EaseOutCubic(float t) => 1f - MathF.Pow(1f - Math.Clamp(t, 0f, 1f), 3f);

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float x = Math.Clamp(t, 0f, 1f) - 1f;
        return 1f + c3 * x * x * x + c1 * x * x;
    }
}
