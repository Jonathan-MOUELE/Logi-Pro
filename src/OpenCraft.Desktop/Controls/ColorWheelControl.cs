using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace OpenCraft.Desktop.Controls;

/// <summary>
/// Interactive DaVinci-style 2D chromatic color wheel + bottom master luminance slider (double-click to reset).
/// </summary>
public sealed class ColorWheelControl : Control
{
    private bool _draggingWheel;
    private bool _draggingMaster;

    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<ColorWheelControl, string>(nameof(Title), "LIFT");

    public static readonly StyledProperty<float> RedOffsetProperty =
        AvaloniaProperty.Register<ColorWheelControl, float>(nameof(RedOffset));

    public static readonly StyledProperty<float> GreenOffsetProperty =
        AvaloniaProperty.Register<ColorWheelControl, float>(nameof(GreenOffset));

    public static readonly StyledProperty<float> BlueOffsetProperty =
        AvaloniaProperty.Register<ColorWheelControl, float>(nameof(BlueOffset));

    public static readonly StyledProperty<float> MasterValueProperty =
        AvaloniaProperty.Register<ColorWheelControl, float>(nameof(MasterValue));

    public static readonly StyledProperty<float> DefaultMasterProperty =
        AvaloniaProperty.Register<ColorWheelControl, float>(nameof(DefaultMaster), 0f);

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public float RedOffset
    {
        get => GetValue(RedOffsetProperty);
        set => SetValue(RedOffsetProperty, value);
    }

    public float GreenOffset
    {
        get => GetValue(GreenOffsetProperty);
        set => SetValue(GreenOffsetProperty, value);
    }

    public float BlueOffset
    {
        get => GetValue(BlueOffsetProperty);
        set => SetValue(BlueOffsetProperty, value);
    }

    public float MasterValue
    {
        get => GetValue(MasterValueProperty);
        set => SetValue(MasterValueProperty, value);
    }

    public float DefaultMaster
    {
        get => GetValue(DefaultMasterProperty);
        set => SetValue(DefaultMasterProperty, value);
    }

    public event EventHandler<(float R, float G, float B, float Master)>? ValueCommitted;

    static ColorWheelControl()
    {
        AffectsRender<ColorWheelControl>(TitleProperty, RedOffsetProperty, GreenOffsetProperty, BlueOffsetProperty, MasterValueProperty);
    }

    public ColorWheelControl()
    {
        MinWidth = 148;
        MinHeight = 178;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.ClickCount == 2)
        {
            RedOffset = DefaultMaster;
            GreenOffset = DefaultMaster;
            BlueOffset = DefaultMaster;
            MasterValue = DefaultMaster;
            ValueCommitted?.Invoke(this, (RedOffset, GreenOffset, BlueOffset, MasterValue));
            InvalidateVisual();
            return;
        }

        var pos = e.GetPosition(this);
        if (pos.Y >= Bounds.Height - 28)
        {
            _draggingMaster = true;
            UpdateMasterFromX(pos.X);
        }
        else
        {
            _draggingWheel = true;
            UpdateRgbFromPoint(pos);
        }
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        if (_draggingMaster)
            UpdateMasterFromX(pos.X);
        else if (_draggingWheel)
            UpdateRgbFromPoint(pos);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_draggingMaster || _draggingWheel)
        {
            _draggingMaster = false;
            _draggingWheel = false;
            e.Pointer.Capture(null);
            ValueCommitted?.Invoke(this, (RedOffset, GreenOffset, BlueOffset, MasterValue));
        }
    }

    private void UpdateMasterFromX(double x)
    {
        float left = 14f;
        float right = (float)Bounds.Width - 14f;
        float t = Math.Clamp(((float)x - left) / Math.Max(1f, right - left), 0f, 1f);
        MasterValue = DefaultMaster > 0.5f ? 0.3f + t * 1.4f : (t - 0.5f) * 0.8f;
        InvalidateVisual();
    }

    private void UpdateRgbFromPoint(Point p)
    {
        float cx = (float)Bounds.Width * 0.5f;
        float cy = ((float)Bounds.Height - 30f) * 0.5f + 12f;
        float radius = Math.Max(20f, Math.Min(cx - 14f, cy - 20f));

        float dx = ((float)p.X - cx) / radius;
        float dy = ((float)p.Y - cy) / radius;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len > 1f)
        {
            dx /= len;
            dy /= len;
        }

        // Convert 2D wheel vector (angle -> RGB tint)
        float angle = MathF.Atan2(-dy, dx);
        float mag = Math.Min(1f, len) * 0.45f;
        float r = MathF.Cos(angle) * mag;
        float g = MathF.Cos(angle - 2.094395f) * mag;
        float b = MathF.Cos(angle + 2.094395f) * mag;

        float baseVal = DefaultMaster;
        RedOffset = baseVal + r;
        GreenOffset = baseVal + g;
        BlueOffset = baseVal + b;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        context.Custom(new WheelDrawOp(
            new Rect(0, 0, Bounds.Width, Bounds.Height),
            Title,
            RedOffset - DefaultMaster,
            GreenOffset - DefaultMaster,
            BlueOffset - DefaultMaster,
            MasterValue,
            DefaultMaster));
    }

    private sealed class WheelDrawOp(
        Rect bounds,
        string title,
        float dR,
        float dG,
        float dB,
        float master,
        float defaultMaster) : ICustomDrawOperation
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
            float cx = w * 0.5f;
            float cy = (h - 30f) * 0.5f + 12f;
            float radius = Math.Max(20f, Math.Min(cx - 14f, cy - 20f));

            canvas.Save();

            using var titleFont = new SKFont(SKTypeface.Default, 11f);
            using var titlePaint = new SKPaint { Color = new SKColor(200, 206, 220), IsAntialias = true };
            canvas.DrawText(title, 10, 14, titleFont, titlePaint);

            // Outer hue ring via sweep gradient
            SKColor[] ringColors =
            [
                new(255, 50, 50), new(255, 255, 50), new(50, 255, 50),
                new(50, 255, 255), new(50, 50, 255), new(255, 50, 255), new(255, 50, 50)
            ];
            using (var sweep = new SKPaint { IsAntialias = true })
            {
                sweep.Shader = SKShader.CreateSweepGradient(new SKPoint(cx, cy), ringColors);
                canvas.DrawCircle(cx, cy, radius, sweep);
            }

            // Inner neutral radial fade
            using (var radial = new SKPaint { IsAntialias = true })
            {
                radial.Shader = SKShader.CreateRadialGradient(
                    new SKPoint(cx, cy),
                    radius,
                    [new SKColor(28, 32, 42, 245), new SKColor(28, 32, 42, 175), new SKColor(28, 32, 42, 20)],
                    [0f, 0.6f, 1f],
                    SKShaderTileMode.Clamp);
                canvas.DrawCircle(cx, cy, radius, radial);
            }

            // Crosshair
            using var crossPaint = new SKPaint { Color = new SKColor(255, 255, 255, 50), StrokeWidth = 1f };
            canvas.DrawLine(cx - radius, cy, cx + radius, cy, crossPaint);
            canvas.DrawLine(cx, cy - radius, cx, cy + radius, crossPaint);

            using var ringBorder = new SKPaint { Color = new SKColor(58, 65, 82), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
            canvas.DrawCircle(cx, cy, radius, ringBorder);

            // Puck position from RGB delta
            float vecX = dR - 0.5f * (dG + dB);
            float vecY = -0.866025f * (dB - dG);
            float px = cx + Math.Clamp(vecX / 0.45f, -1f, 1f) * radius;
            float py = cy + Math.Clamp(vecY / 0.45f, -1f, 1f) * radius;

            using var puckFill = new SKPaint { Color = new SKColor(232, 155, 60), IsAntialias = true };
            using var puckRing = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, IsAntialias = true };
            canvas.DrawCircle(px, py, 6f, puckFill);
            canvas.DrawCircle(px, py, 6f, puckRing);

            // Master bar at bottom
            float barY = h - 15f;
            float left = 14f;
            float right = w - 14f;
            using var trackPaint = new SKPaint { Color = new SKColor(46, 52, 66), StrokeWidth = 4f, StrokeCap = SKStrokeCap.Round };
            canvas.DrawLine(left, barY, right, barY, trackPaint);

            float t = defaultMaster > 0.5f
                ? Math.Clamp((master - 0.3f) / 1.4f, 0f, 1f)
                : Math.Clamp((master / 0.8f) + 0.5f, 0f, 1f);
            float knobX = left + t * (right - left);
            canvas.DrawCircle(knobX, barY, 5.5f, puckFill);

            canvas.Restore();
        }
    }
}
