using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using OpenCraft.Rendering.Scopes;
using SkiaSharp;

namespace OpenCraft.Desktop.Controls;

/// <summary>
/// Live broadcast video scope renderer: Quad View, RGB Parade, Luma Waveform, Rec.709 Vectorscope (with I-line skin indicator), and RGB Histogram.
/// </summary>
public sealed class VideoScopeControl : Control
{
    private VideoScopeData? _data;

    public static readonly StyledProperty<VideoScopeMode> ModeProperty =
        AvaloniaProperty.Register<VideoScopeControl, VideoScopeMode>(nameof(Mode), VideoScopeMode.Quad);

    public VideoScopeMode Mode
    {
        get => GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    static VideoScopeControl()
    {
        AffectsRender<VideoScopeControl>(ModeProperty);
    }

    public void UpdateScopes(VideoScopeData? data)
    {
        _data = data;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        context.Custom(new ScopeDrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), _data, Mode));
    }

    private sealed class ScopeDrawOp(Rect bounds, VideoScopeData? data, VideoScopeMode mode) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public void Dispose() { }
        public bool HitTest(Point p) => bounds.Contains(p);
        public bool Equals(ICustomDrawOperation? other) => false;

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature == null) return;
            using var lease = leaseFeature.Lease();
            var canvas = lease.SkCanvas;
            if (canvas == null) return;

            float w = (float)bounds.Width;
            float h = (float)bounds.Height;
            canvas.Save();

            using var bg = new SKPaint { Color = new SKColor(14, 16, 22) };
            canvas.DrawRect(0, 0, w, h, bg);

            if (data == null)
            {
                using var font = new SKFont(SKTypeface.Default, 12f);
                using var txt = new SKPaint { Color = new SKColor(130, 138, 156), IsAntialias = true };
                canvas.DrawText("En attente d'image pour scopes...", 16, 28, font, txt);
                canvas.Restore();
                return;
            }

            switch (mode)
            {
                case VideoScopeMode.Parade:
                    DrawParade(canvas, SKRect.Create(6, 6, w - 12, h - 12), data);
                    break;
                case VideoScopeMode.Waveform:
                    DrawWaveform(canvas, SKRect.Create(6, 6, w - 12, h - 12), data);
                    break;
                case VideoScopeMode.Vectorscope:
                    DrawVectorscope(canvas, SKRect.Create(6, 6, w - 12, h - 12), data);
                    break;
                case VideoScopeMode.Histogram:
                    DrawHistogram(canvas, SKRect.Create(6, 6, w - 12, h - 12), data);
                    break;
                default:
                    float hw = (w - 18) * 0.5f;
                    float hh = (h - 18) * 0.5f;
                    DrawParade(canvas, SKRect.Create(6, 6, hw, hh), data);
                    DrawWaveform(canvas, SKRect.Create(12 + hw, 6, hw, hh), data);
                    DrawVectorscope(canvas, SKRect.Create(6, 12 + hh, hw, hh), data);
                    DrawHistogram(canvas, SKRect.Create(12 + hw, 12 + hh, hw, hh), data);
                    break;
            }

            canvas.Restore();
        }

        private static void DrawScopeFrame(SKCanvas canvas, SKRect rect, string label)
        {
            using var boxBg = new SKPaint { Color = new SKColor(18, 20, 27) };
            using var border = new SKPaint { Color = new SKColor(42, 48, 62), Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
            using var graticule = new SKPaint { Color = new SKColor(40, 46, 58, 130), StrokeWidth = 1f };
            canvas.DrawRect(rect, boxBg);
            for (int i = 1; i < 4; i++)
            {
                float y = rect.Top + rect.Height * (i / 4f);
                canvas.DrawLine(rect.Left, y, rect.Right, y, graticule);
            }
            canvas.DrawRect(rect, border);

            using var font = new SKFont(SKTypeface.Default, 10f);
            using var txt = new SKPaint { Color = new SKColor(160, 168, 184), IsAntialias = true };
            canvas.DrawText(label, rect.Left + 6, rect.Top + 13, font, txt);
        }

        private static void DrawParade(SKCanvas canvas, SKRect rect, VideoScopeData d)
        {
            DrawScopeFrame(canvas, rect, "PARADE RVB");
            float segW = rect.Width / 3f;
            DrawDensityChannel(canvas, SKRect.Create(rect.Left + 2, rect.Top + 16, segW - 4, rect.Height - 20), d.ParadeR, d.SampleColumns, d.VerticalBins, new SKColor(245, 75, 75));
            DrawDensityChannel(canvas, SKRect.Create(rect.Left + segW + 2, rect.Top + 16, segW - 4, rect.Height - 20), d.ParadeG, d.SampleColumns, d.VerticalBins, new SKColor(75, 225, 115));
            DrawDensityChannel(canvas, SKRect.Create(rect.Left + segW * 2 + 2, rect.Top + 16, segW - 4, rect.Height - 20), d.ParadeB, d.SampleColumns, d.VerticalBins, new SKColor(75, 155, 250));
        }

        private static void DrawWaveform(SKCanvas canvas, SKRect rect, VideoScopeData d)
        {
            DrawScopeFrame(canvas, rect, "WAVEFORM LUMA (IRE)");
            DrawDensityChannel(canvas, SKRect.Create(rect.Left + 4, rect.Top + 16, rect.Width - 8, rect.Height - 20), d.Waveform, d.SampleColumns, d.VerticalBins, new SKColor(232, 238, 248));
        }

        private static void DrawDensityChannel(SKCanvas canvas, SKRect area, int[] grid, int cols, int bins, SKColor color)
        {
            if (cols <= 0 || bins <= 0 || area.Width <= 2 || area.Height <= 2) return;
            using var paint = new SKPaint { StrokeWidth = Math.Max(1.2f, area.Width / cols) };
            for (int c = 0; c < cols; c += 2)
            {
                float x = area.Left + (c / (float)cols) * area.Width;
                int colOff = c * bins;
                for (int b = 0; b < bins; b++)
                {
                    int hits = grid[colOff + b];
                    if (hits <= 0) continue;
                    byte alpha = (byte)Math.Clamp(hits * 28 + 30, 30, 235);
                    paint.Color = color.WithAlpha(alpha);
                    float y = area.Bottom - (b / (float)(bins - 1)) * area.Height;
                    canvas.DrawPoint(x, y, paint);
                }
            }
        }

        private static void DrawVectorscope(SKCanvas canvas, SKRect rect, VideoScopeData d)
        {
            DrawScopeFrame(canvas, rect, "VECTORSCOPE (REC.709)");
            float cx = rect.MidX;
            float cy = rect.MidY + 6;
            float rad = Math.Max(18f, Math.Min(rect.Width, rect.Height - 18) * 0.44f);

            using var circlePaint = new SKPaint { Color = new SKColor(52, 58, 74), Style = SKPaintStyle.Stroke, StrokeWidth = 1f, IsAntialias = true };
            canvas.DrawCircle(cx, cy, rad, circlePaint);
            canvas.DrawCircle(cx, cy, rad * 0.5f, circlePaint);

            // Skin-tone I-line (~123° in Cb/Cr plane)
            float iRad = 123f * MathF.PI / 180f;
            using var skinLine = new SKPaint { Color = new SKColor(232, 155, 60, 140), StrokeWidth = 1.2f, PathEffect = SKPathEffect.CreateDash([4f, 4f], 0), IsAntialias = true };
            canvas.DrawLine(cx, cy, cx + MathF.Cos(iRad) * rad, cy - MathF.Sin(iRad) * rad, skinLine);

            // Sample density points
            int sz = VideoScopeAnalyzer.VectorSize;
            using var dotPaint = new SKPaint { StrokeWidth = 1.6f };
            for (int vy = 0; vy < sz; vy++)
            {
                for (int vx = 0; vx < sz; vx++)
                {
                    int hits = d.Vectorscope[vy * sz + vx];
                    if (hits <= 0) continue;
                    float nx = (vx / (float)(sz - 1)) * 2f - 1f;
                    float ny = (vy / (float)(sz - 1)) * 2f - 1f;
                    byte alpha = (byte)Math.Clamp(hits * 18 + 35, 35, 240);
                    dotPaint.Color = new SKColor(110, 235, 210, alpha);
                    canvas.DrawPoint(cx + nx * rad, cy + ny * rad, dotPaint);
                }
            }
        }

        private static void DrawHistogram(SKCanvas canvas, SKRect rect, VideoScopeData d)
        {
            DrawScopeFrame(canvas, rect, "HISTOGRAMME RVB");
            var plot = SKRect.Create(rect.Left + 6, rect.Top + 18, rect.Width - 12, rect.Height - 24);
            int maxVal = 1;
            for (int i = 2; i < 254; i++)
            {
                maxVal = Math.Max(maxVal, Math.Max(d.HistogramR[i], Math.Max(d.HistogramG[i], d.HistogramB[i])));
            }

            DrawHistCurve(canvas, plot, d.HistogramR, maxVal, new SKColor(239, 68, 68, 175));
            DrawHistCurve(canvas, plot, d.HistogramG, maxVal, new SKColor(34, 197, 94, 175));
            DrawHistCurve(canvas, plot, d.HistogramB, maxVal, new SKColor(59, 130, 246, 175));
        }

        private static void DrawHistCurve(SKCanvas canvas, SKRect plot, int[] hist, int maxVal, SKColor color)
        {
            using var path = new SKPath();
            path.MoveTo(plot.Left, plot.Bottom);
            for (int i = 0; i < 256; i += 2)
            {
                float x = plot.Left + (i / 255f) * plot.Width;
                float norm = Math.Clamp(hist[i] / (float)maxVal, 0f, 1f);
                float y = plot.Bottom - norm * plot.Height;
                path.LineTo(x, y);
            }
            path.LineTo(plot.Right, plot.Bottom);
            path.Close();

            using var fill = new SKPaint { Color = color.WithAlpha(65), Style = SKPaintStyle.Fill, IsAntialias = true };
            using var stroke = new SKPaint { Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, IsAntialias = true };
            canvas.DrawPath(path, fill);
            canvas.DrawPath(path, stroke);
        }
    }
}
