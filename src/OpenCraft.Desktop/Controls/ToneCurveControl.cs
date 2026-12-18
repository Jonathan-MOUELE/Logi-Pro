using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using OpenCraft.Core.Color;
using SkiaSharp;

namespace OpenCraft.Desktop.Controls;

/// <summary>
/// Interactive spline Tone Curve editor (Luma, Red, Green, Blue). Left-click adds/drags point, right-click removes.
/// </summary>
public sealed class ToneCurveControl : Control
{
    private ToneCurveChannel _channel = new();
    private int _dragPointIdx = -1;
    private string _activeChannelName = "luma";

    public event EventHandler<(string Channel, List<CurvePoint> Points)>? CurveChanged;

    public ToneCurveControl()
    {
        MinWidth = 220;
        MinHeight = 190;
    }

    public void SetChannel(string channelName, ToneCurveChannel channel)
    {
        _activeChannelName = channelName;
        _channel = channel.Clone();
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pos = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;
        var rect = GetPlotRect();

        float nx = Math.Clamp(((float)pos.X - rect.Left) / Math.Max(1f, rect.Width), 0f, 1f);
        float ny = Math.Clamp(1f - ((float)pos.Y - rect.Top) / Math.Max(1f, rect.Height), 0f, 1f);

        int hitIdx = FindNearestPoint(nx, ny);
        if (props.IsRightButtonPressed)
        {
            if (hitIdx > 0 && hitIdx < _channel.Points.Count - 1)
            {
                _channel.Points.RemoveAt(hitIdx);
                CurveChanged?.Invoke(this, (_activeChannelName, _channel.Points.Select(p => new CurvePoint(p.X, p.Y)).ToList()));
                InvalidateVisual();
            }
            return;
        }

        if (hitIdx >= 0)
        {
            _dragPointIdx = hitIdx;
        }
        else
        {
            _channel.Points.Add(new CurvePoint(nx, ny));
            _channel.Points = _channel.Points.OrderBy(p => p.X).ToList();
            _dragPointIdx = _channel.Points.FindIndex(p => Math.Abs(p.X - nx) < 1e-4f);
        }
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragPointIdx < 0 || _dragPointIdx >= _channel.Points.Count) return;

        var pos = e.GetPosition(this);
        var rect = GetPlotRect();
        float nx = Math.Clamp(((float)pos.X - rect.Left) / Math.Max(1f, rect.Width), 0f, 1f);
        float ny = Math.Clamp(1f - ((float)pos.Y - rect.Top) / Math.Max(1f, rect.Height), 0f, 1f);

        if (_dragPointIdx == 0) nx = 0f;
        else if (_dragPointIdx == _channel.Points.Count - 1) nx = 1f;
        else nx = Math.Clamp(nx, _channel.Points[_dragPointIdx - 1].X + 0.02f, _channel.Points[_dragPointIdx + 1].X - 0.02f);

        _channel.Points[_dragPointIdx] = new CurvePoint(nx, ny);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragPointIdx >= 0)
        {
            _dragPointIdx = -1;
            e.Pointer.Capture(null);
            CurveChanged?.Invoke(this, (_activeChannelName, _channel.Points.Select(p => new CurvePoint(p.X, p.Y)).ToList()));
        }
    }

    private int FindNearestPoint(float nx, float ny)
    {
        for (int i = 0; i < _channel.Points.Count; i++)
        {
            float dx = _channel.Points[i].X - nx;
            float dy = _channel.Points[i].Y - ny;
            if (dx * dx + dy * dy < 0.005f) return i;
        }
        return -1;
    }

    private SKRect GetPlotRect() =>
        SKRect.Create(14, 12, Math.Max(40f, (float)Bounds.Width - 28f), Math.Max(40f, (float)Bounds.Height - 24f));

    public override void Render(DrawingContext context)
    {
        context.Custom(new CurveDrawOp(new Rect(0, 0, Bounds.Width, Bounds.Height), GetPlotRect(), _channel.Clone(), _activeChannelName));
    }

    private sealed class CurveDrawOp(Rect bounds, SKRect plot, ToneCurveChannel channel, string channelName) : ICustomDrawOperation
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

            canvas.Save();
            using var bg = new SKPaint { Color = new SKColor(18, 20, 26) };
            canvas.DrawRect(plot, bg);

            // 4x4 grid + diagonal identity
            using var grid = new SKPaint { Color = new SKColor(42, 47, 60), StrokeWidth = 1f };
            for (int i = 0; i <= 4; i++)
            {
                float gx = plot.Left + plot.Width * (i / 4f);
                float gy = plot.Top + plot.Height * (i / 4f);
                canvas.DrawLine(gx, plot.Top, gx, plot.Bottom, grid);
                canvas.DrawLine(plot.Left, gy, plot.Right, gy, grid);
            }
            using var diag = new SKPaint { Color = new SKColor(66, 72, 90), StrokeWidth = 1f, PathEffect = SKPathEffect.CreateDash([4f, 4f], 0) };
            canvas.DrawLine(plot.Left, plot.Bottom, plot.Right, plot.Top, diag);

            // Spline curve
            SKColor lineColor = channelName.ToLowerInvariant() switch
            {
                "red" => new SKColor(239, 68, 68),
                "green" => new SKColor(34, 197, 94),
                "blue" => new SKColor(59, 130, 246),
                _ => new SKColor(235, 240, 248)
            };

            float[] lut = channel.SampleLut256();
            using var path = new SKPath();
            for (int i = 0; i < 256; i++)
            {
                float px = plot.Left + (i / 255f) * plot.Width;
                float py = plot.Bottom - lut[i] * plot.Height;
                if (i == 0) path.MoveTo(px, py);
                else path.LineTo(px, py);
            }

            using var curvePaint = new SKPaint { Color = lineColor, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, IsAntialias = true };
            canvas.DrawPath(path, curvePaint);

            // Control points
            using var ptFill = new SKPaint { Color = new SKColor(232, 155, 60), IsAntialias = true };
            using var ptBorder = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
            foreach (var pt in channel.Points)
            {
                float px = plot.Left + pt.X * plot.Width;
                float py = plot.Bottom - pt.Y * plot.Height;
                canvas.DrawCircle(px, py, 5f, ptFill);
                canvas.DrawCircle(px, py, 5f, ptBorder);
            }

            canvas.Restore();
        }
    }
}
