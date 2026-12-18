using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace OpenCraft.Desktop.Controls;

/// <summary>
/// DaVinci Fairlight-style Stereo L/R segmented LED audio VU meter with peak hold indicators.
/// </summary>
public sealed class AudioMeterControl : Control
{
    private float _peakL;
    private float _peakR;

    public static readonly StyledProperty<float> LeftLevelProperty =
        AvaloniaProperty.Register<AudioMeterControl, float>(nameof(LeftLevel));

    public static readonly StyledProperty<float> RightLevelProperty =
        AvaloniaProperty.Register<AudioMeterControl, float>(nameof(RightLevel));

    public float LeftLevel
    {
        get => GetValue(LeftLevelProperty);
        set => SetValue(LeftLevelProperty, Math.Clamp(value, 0f, 1f));
    }

    public float RightLevel
    {
        get => GetValue(RightLevelProperty);
        set => SetValue(RightLevelProperty, Math.Clamp(value, 0f, 1f));
    }

    static AudioMeterControl()
    {
        AffectsRender<AudioMeterControl>(LeftLevelProperty, RightLevelProperty);
    }

    public AudioMeterControl()
    {
        ClipToBounds = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LeftLevelProperty)
            _peakL = LeftLevel > _peakL ? LeftLevel : Math.Max(LeftLevel, _peakL * 0.92f);
        else if (change.Property == RightLevelProperty)
            _peakR = RightLevel > _peakR ? RightLevel : Math.Max(RightLevel, _peakR * 0.92f);
    }

    public override void Render(DrawingContext context)
    {
        context.Custom(new MeterDrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), LeftLevel, RightLevel, _peakL, _peakR));
    }

    private sealed class MeterDrawOp(Rect bounds, float levelL, float levelR, float peakL, float peakR) : ICustomDrawOperation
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
            if (w < 10 || h < 30) return;

            using var bg = new SKPaint { Color = new SKColor(11, 13, 18), IsAntialias = true };
            using var border = new SKPaint { Color = new SKColor(31, 36, 50), Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
            canvas.DrawRoundRect(SKRect.Create(0.5f, 0.5f, w - 1, h - 1), 5, 5, bg);
            canvas.DrawRoundRect(SKRect.Create(0.5f, 0.5f, w - 1, h - 1), 5, 5, border);

            float topPad = 6f;
            float botPad = 18f;
            float meterH = Math.Max(10f, h - topPad - botPad);
            float colW = Math.Max(4f, (w - 12f) * 0.5f);
            float lx = 4f;
            float rx = lx + colW + 4f;

            DrawBar(canvas, lx, topPad, colW, meterH, levelL, peakL);
            DrawBar(canvas, rx, topPad, colW, meterH, levelR, peakR);

            using var font = new SKFont(SKTypeface.Default, 9f);
            using var txt = new SKPaint { Color = new SKColor(120, 130, 150), IsAntialias = true };
            canvas.DrawText("L", lx + colW * 0.5f - 2.5f, h - 5f, font, txt);
            canvas.DrawText("R", rx + colW * 0.5f - 3f, h - 5f, font, txt);
        }

        private static void DrawBar(SKCanvas canvas, float x, float y, float w, float h, float level, float peak)
        {
            const int segments = 24;
            float segH = h / segments;
            int lit = (int)MathF.Round(level * segments);
            int peakIdx = (int)MathF.Round(peak * segments);

            for (int i = 0; i < segments; i++)
            {
                float frac = (float)i / segments;
                float sy = y + h - (i + 1) * segH + 1f;
                float sh = Math.Max(1.5f, segH - 1.6f);

                SKColor litCol = frac > 0.86f
                    ? new SKColor(244, 63, 94)
                    : frac > 0.68f
                        ? new SKColor(245, 158, 11)
                        : new SKColor(16, 185, 129);

                bool isLit = i < lit;
                bool isPeak = peak > 0.02f && i == Math.Clamp(peakIdx - 1, 0, segments - 1);

                using var p = new SKPaint
                {
                    Color = isPeak ? SKColors.White : isLit ? litCol : new SKColor(24, 28, 38),
                    IsAntialias = true
                };
                canvas.DrawRoundRect(SKRect.Create(x, sy, w, sh), 1.2f, 1.2f, p);
            }
        }
    }
}
