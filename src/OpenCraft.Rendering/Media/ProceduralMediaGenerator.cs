using SkiaSharp;

namespace OpenCraft.Rendering.Media;

/// <summary>
/// Generates rich HD procedural video & calibration media natively via SkiaSharp 3 so the suite works immediately with zero external downloads.
/// </summary>
public static class ProceduralMediaGenerator
{
    public const string CinematicLandscapePreset = "cinematic_landscape";
    public const string SkinToneChartPreset = "skin_tone_portrait_chart";
    public const string NeonCyberMotionPreset = "neon_cyber_motion";
    public const string SmpteBarsPreset = "smpte_bars";

    public static SKImage RenderProceduralFrame(string? preset, int width, int height, double timeSeconds)
    {
        int w = Math.Clamp(width, 64, 3840);
        int h = Math.Clamp(height, 64, 2160);
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;

        switch (preset?.ToLowerInvariant())
        {
            case SkinToneChartPreset:
                DrawCalibrationChart(canvas, w, h, timeSeconds);
                break;
            case NeonCyberMotionPreset:
                DrawNeonCyberMotion(canvas, w, h, timeSeconds);
                break;
            case SmpteBarsPreset:
                DrawSmpteBars(canvas, w, h);
                break;
            default:
                DrawCinematicLandscape(canvas, w, h, timeSeconds);
                break;
        }

        return surface.Snapshot();
    }

    private static void DrawCinematicLandscape(SKCanvas canvas, int w, int h, double t)
    {
        float sunX = w * (0.52f + 0.08f * MathF.Sin((float)t * 0.45f));
        float sunY = h * (0.42f + 0.03f * MathF.Cos((float)t * 0.3f));

        // Golden-hour gradient sky
        using (var skyPaint = new SKPaint())
        {
            skyPaint.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0),
                new SKPoint(0, h * 0.68f),
                [
                    new SKColor(18, 28, 56),
                    new SKColor(68, 52, 92),
                    new SKColor(210, 102, 62),
                    new SKColor(248, 198, 114)
                ],
                [0f, 0.35f, 0.72f, 1f],
                SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, w, h * 0.68f, skyPaint);
        }

        // Sun glow disc
        using (var glowPaint = new SKPaint { IsAntialias = true })
        {
            glowPaint.Shader = SKShader.CreateRadialGradient(
                new SKPoint(sunX, sunY),
                w * 0.28f,
                [new SKColor(255, 245, 210, 240), new SKColor(255, 165, 85, 120), new SKColor(255, 120, 60, 0)],
                [0f, 0.25f, 1f],
                SKShaderTileMode.Clamp);
            canvas.DrawCircle(sunX, sunY, w * 0.28f, glowPaint);
        }

        // Distant mountain silhouette
        using (var mtnPath = new SKPath())
        {
            mtnPath.MoveTo(0, h * 0.68f);
            mtnPath.LineTo(w * 0.16f, h * 0.50f);
            mtnPath.LineTo(w * 0.34f, h * 0.60f);
            mtnPath.LineTo(w * 0.56f, h * 0.45f);
            mtnPath.LineTo(w * 0.78f, h * 0.58f);
            mtnPath.LineTo(w, h * 0.48f);
            mtnPath.LineTo(w, h * 0.68f);
            mtnPath.Close();

            using var mtnPaint = new SKPaint { IsAntialias = true };
            mtnPaint.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, h * 0.45f),
                new SKPoint(0, h * 0.68f),
                [new SKColor(46, 38, 64), new SKColor(22, 24, 38)],
                SKShaderTileMode.Clamp);
            canvas.DrawPath(mtnPath, mtnPaint);
        }

        // Foreground reflective water
        using (var waterPaint = new SKPaint())
        {
            waterPaint.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, h * 0.68f),
                new SKPoint(0, h),
                [new SKColor(24, 42, 68), new SKColor(10, 18, 30)],
                SKShaderTileMode.Clamp);
            canvas.DrawRect(0, h * 0.68f, w, h * 0.32f, waterPaint);
        }

        // Animated water shimmer ripples
        using (var ripplePaint = new SKPaint { Color = new SKColor(255, 200, 130, 130), IsAntialias = true })
        {
            for (int i = 0; i < 18; i++)
            {
                float frac = i / 18f;
                float ry = h * (0.69f + frac * 0.29f);
                float halfW = w * (0.04f + frac * 0.14f) * (0.75f + 0.25f * MathF.Sin((float)t * 2.2f + i * 0.9f));
                float rx = sunX + MathF.Sin((float)t * 1.5f + i) * 14f;
                ripplePaint.Color = new SKColor(255, 205, 135, (byte)(155 - frac * 110));
                canvas.DrawRoundRect(rx - halfW, ry, halfW * 2f, Math.Max(2f, h * 0.005f), 4, 4, ripplePaint);
            }
        }

        // Warm skin-tone / portrait silhouette subject on the dock for grading reference
        float figX = w * 0.25f;
        float figY = h * 0.72f;
        using var bodyPaint = new SKPaint { Color = new SKColor(28, 32, 46), IsAntialias = true };
        canvas.DrawRoundRect(figX - w * 0.025f, figY - h * 0.10f, w * 0.05f, h * 0.15f, 16, 16, bodyPaint);
        using var headPaint = new SKPaint { Color = new SKColor(214, 152, 118), IsAntialias = true };
        canvas.DrawCircle(figX, figY - h * 0.135f, h * 0.032f, headPaint);

        // Subtle cinema badge
        using var font = new SKFont(SKTypeface.Default, Math.Max(14f, h * 0.022f));
        using var textPaint = new SKPaint { Color = new SKColor(255, 255, 255, 150), IsAntialias = true };
        canvas.DrawText($"OPENCRAFT CINEMA  •  {t:00.00}s", w * 0.03f, h * 0.95f, font, textPaint);
    }

    private static void DrawCalibrationChart(SKCanvas canvas, int w, int h, double t)
    {
        canvas.Clear(new SKColor(28, 30, 36));

        // 11-step neutral grayscale ramp at top
        float stepW = (w * 0.88f) / 11f;
        float startX = w * 0.06f;
        float rampY = h * 0.08f;
        float rampH = h * 0.16f;
        for (int i = 0; i < 11; i++)
        {
            byte v = (byte)Math.Round((i / 10f) * 255f);
            using var p = new SKPaint { Color = new SKColor(v, v, v) };
            canvas.DrawRect(startX + i * stepW, rampY, stepW + 1, rampH, p);
        }

        // Rec.709 color checker patches
        SKColor[] swatches =
        [
            new(190, 45, 45),   // Red
            new(210, 175, 45),  // Yellow
            new(55, 165, 75),   // Green
            new(45, 175, 190),  // Cyan
            new(50, 85, 200),   // Blue
            new(180, 60, 175),  // Magenta
            new(216, 156, 124), // Light skin
            new(146, 94, 68)    // Deep skin
        ];

        float patchW = (w * 0.88f) / swatches.Length;
        float patchY = h * 0.30f;
        float patchH = h * 0.24f;
        for (int i = 0; i < swatches.Length; i++)
        {
            using var p = new SKPaint { Color = swatches[i] };
            canvas.DrawRoundRect(startX + i * patchW + 4, patchY, patchW - 8, patchH, 8, 8, p);
        }

        // Smooth skin-tone & chroma gradient sphere
        float cx = w * 0.5f;
        float cy = h * 0.74f;
        float radius = h * 0.16f;
        using (var spherePaint = new SKPaint { IsAntialias = true })
        {
            spherePaint.Shader = SKShader.CreateRadialGradient(
                new SKPoint(cx - radius * 0.28f, cy - radius * 0.28f),
                radius * 1.15f,
                [new SKColor(246, 198, 170), new SKColor(198, 134, 102), new SKColor(82, 46, 36)],
                [0f, 0.55f, 1f],
                SKShaderTileMode.Clamp);
            canvas.DrawCircle(cx, cy, radius, spherePaint);
        }

        // Rotating indicator dot so video playback shows live vectorscope movement
        float angle = (float)(t * 1.4);
        using var dotPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawCircle(cx + MathF.Cos(angle) * radius * 1.45f, cy + MathF.Sin(angle) * radius * 0.5f, 10, dotPaint);

        using var font = new SKFont(SKTypeface.Default, Math.Max(14f, h * 0.022f));
        using var labelPaint = new SKPaint { Color = new SKColor(215, 220, 230), IsAntialias = true };
        canvas.DrawText("REC.709 COLOR & SKIN-TONE CALIBRATION CHART", startX, h * 0.94f, font, labelPaint);
    }

    private static void DrawNeonCyberMotion(SKCanvas canvas, int w, int h, double t)
    {
        using (var bg = new SKPaint())
        {
            bg.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0),
                new SKPoint(w, h),
                [new SKColor(10, 12, 26), new SKColor(28, 12, 48), new SKColor(8, 28, 44)],
                [0f, 0.5f, 1f],
                SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, w, h, bg);
        }

        // Perspective synth grid
        using (var gridPaint = new SKPaint { Color = new SKColor(0, 220, 255, 65), StrokeWidth = 2f, IsAntialias = true })
        {
            float horizon = h * 0.55f;
            for (int i = -10; i <= 10; i++)
            {
                canvas.DrawLine(w * 0.5f + i * w * 0.04f, horizon, w * 0.5f + i * w * 0.16f, h, gridPaint);
            }
            for (int row = 0; row < 10; row++)
            {
                float frac = ((row / 10f) + (float)(t * 0.35) % 0.1f);
                float y = horizon + frac * frac * (h - horizon);
                canvas.DrawLine(0, y, w, y, gridPaint);
            }
        }

        // Glowing neon rings
        float cx = w * 0.5f + MathF.Sin((float)t * 1.1f) * w * 0.14f;
        float cy = h * 0.42f + MathF.Cos((float)t * 0.8f) * h * 0.06f;
        using var magentaGlow = new SKPaint
        {
            Color = new SKColor(255, 45, 165),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(6f, h * 0.015f),
            IsAntialias = true
        };
        using var cyanGlow = new SKPaint
        {
            Color = new SKColor(35, 240, 255),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Math.Max(4f, h * 0.010f),
            IsAntialias = true
        };
        canvas.DrawCircle(cx, cy, h * 0.22f, magentaGlow);
        canvas.DrawCircle(cx + 22, cy - 14, h * 0.15f, cyanGlow);

        using var font = new SKFont(SKTypeface.Default, Math.Max(22f, h * 0.055f));
        using var txtPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawText("OPENCRAFT FX", w * 0.06f, h * 0.14f, font, txtPaint);
    }

    private static void DrawSmpteBars(SKCanvas canvas, int w, int h)
    {
        SKColor[] top =
        [
            new(192, 192, 192), new(192, 192, 0), new(0, 192, 192), new(0, 192, 0),
            new(192, 0, 192), new(192, 0, 0), new(0, 0, 192)
        ];
        float bw = w / 7f;
        for (int i = 0; i < 7; i++)
        {
            using var p = new SKPaint { Color = top[i] };
            canvas.DrawRect(i * bw, 0, bw + 1, h * 0.67f, p);
        }

        SKColor[] mid = [new(0, 0, 192), new(19, 19, 19), new(192, 0, 192), new(19, 19, 19), new(0, 192, 192), new(19, 19, 19), new(192, 192, 192)];
        for (int i = 0; i < 7; i++)
        {
            using var p = new SKPaint { Color = mid[i] };
            canvas.DrawRect(i * bw, h * 0.67f, bw + 1, h * 0.08f, p);
        }

        SKColor[] bot = [new(0, 33, 76), new(255, 255, 255), new(50, 0, 106), new(19, 19, 19)];
        float q = w / 4f;
        for (int i = 0; i < 4; i++)
        {
            using var p = new SKPaint { Color = bot[i] };
            canvas.DrawRect(i * q, h * 0.75f, q + 1, h * 0.25f, p);
        }
    }
}
