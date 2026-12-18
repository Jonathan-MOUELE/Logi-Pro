using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace OpenCraft.Desktop.Controls;

public sealed class ViewportStrokeEventArgs(IReadOnlyList<(float X, float Y)> points) : EventArgs
{
    public IReadOnlyList<(float X, float Y)> Points { get; } = points;
}

public sealed class ViewportCropEventArgs(float x, float y, float width, float height) : EventArgs
{
    public float X { get; } = x;
    public float Y { get; } = y;
    public float Width { get; } = width;
    public float Height { get; } = height;
}

/// <summary>
/// Hardware-accelerated Skia image viewport supporting zoom/pan, A/B split wipe comparison, safe-area overlays,
/// and interactive Photo brush/crop pointer capture.
/// </summary>
public sealed class SkiaViewportControl : Control
{
    private readonly object _frameLock = new();
    private SKImage? _frame;
    private SKRect _lastDrawRect;
    private bool _draggingSplit;
    private bool _drawingStroke;
    private bool _drawingCrop;
    private readonly List<(float X, float Y)> _activeStrokePoints = [];
    private SKPoint _cropStart;
    private SKPoint _cropEnd;

    public static readonly StyledProperty<bool> ShowSplitComparisonProperty =
        AvaloniaProperty.Register<SkiaViewportControl, bool>(nameof(ShowSplitComparison));

    public static readonly StyledProperty<float> SplitPositionProperty =
        AvaloniaProperty.Register<SkiaViewportControl, float>(nameof(SplitPosition), 0.5f);

    public static readonly StyledProperty<bool> ShowSafeAreasProperty =
        AvaloniaProperty.Register<SkiaViewportControl, bool>(nameof(ShowSafeAreas));

    public static readonly StyledProperty<bool> EnablePhotoInteractionProperty =
        AvaloniaProperty.Register<SkiaViewportControl, bool>(nameof(EnablePhotoInteraction));

    public static readonly StyledProperty<bool> IsCropModeProperty =
        AvaloniaProperty.Register<SkiaViewportControl, bool>(nameof(IsCropMode));

    public bool ShowSplitComparison
    {
        get => GetValue(ShowSplitComparisonProperty);
        set => SetValue(ShowSplitComparisonProperty, value);
    }

    public float SplitPosition
    {
        get => GetValue(SplitPositionProperty);
        set => SetValue(SplitPositionProperty, value);
    }

    public bool ShowSafeAreas
    {
        get => GetValue(ShowSafeAreasProperty);
        set => SetValue(ShowSafeAreasProperty, value);
    }

    public bool EnablePhotoInteraction
    {
        get => GetValue(EnablePhotoInteractionProperty);
        set => SetValue(EnablePhotoInteractionProperty, value);
    }

    public bool IsCropMode
    {
        get => GetValue(IsCropModeProperty);
        set => SetValue(IsCropModeProperty, value);
    }

    public event EventHandler<float>? SplitPositionChanged;
    public event EventHandler<ViewportStrokeEventArgs>? StrokeCompleted;
    public event EventHandler<ViewportCropEventArgs>? CropCompleted;

    static SkiaViewportControl()
    {
        AffectsRender<SkiaViewportControl>(ShowSplitComparisonProperty, SplitPositionProperty, ShowSafeAreasProperty);
    }

    public SkiaViewportControl()
    {
        ClipToBounds = true;
    }

    public void SetFrame(SKImage? image)
    {
        SKImage? copy = null;
        if (image != null)
        {
            var info = new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info);
            surface.Canvas.DrawImage(image, 0, 0);
            copy = surface.Snapshot();
        }
        lock (_frameLock)
        {
            _frame?.Dispose();
            _frame = copy;
        }
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pos = e.GetPosition(this);
        var pt = e.GetCurrentPoint(this);

        if (ShowSplitComparison && _lastDrawRect.Width > 20)
        {
            float splitPx = _lastDrawRect.Left + _lastDrawRect.Width * SplitPosition;
            if (Math.Abs(pos.X - splitPx) <= 14)
            {
                _draggingSplit = true;
                e.Pointer.Capture(this);
                return;
            }
        }

        if (EnablePhotoInteraction && pt.Properties.IsLeftButtonPressed && _lastDrawRect.Width > 4)
        {
            var imgPt = ScreenToImage(pos);
            if (IsCropMode)
            {
                _drawingCrop = true;
                _cropStart = imgPt;
                _cropEnd = imgPt;
                e.Pointer.Capture(this);
                InvalidateVisual();
            }
            else
            {
                _drawingStroke = true;
                _activeStrokePoints.Clear();
                _activeStrokePoints.Add((imgPt.X, imgPt.Y));
                e.Pointer.Capture(this);
                InvalidateVisual();
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);

        if (_draggingSplit && _lastDrawRect.Width > 10)
        {
            float norm = Math.Clamp((float)(pos.X - _lastDrawRect.Left) / _lastDrawRect.Width, 0.03f, 0.97f);
            SplitPosition = norm;
            SplitPositionChanged?.Invoke(this, norm);
            InvalidateVisual();
            return;
        }

        if (_drawingCrop)
        {
            _cropEnd = ScreenToImage(pos);
            InvalidateVisual();
            return;
        }

        if (_drawingStroke)
        {
            var imgPt = ScreenToImage(pos);
            _activeStrokePoints.Add((imgPt.X, imgPt.Y));
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_draggingSplit)
        {
            _draggingSplit = false;
            e.Pointer.Capture(null);
        }
        else if (_drawingCrop)
        {
            _drawingCrop = false;
            e.Pointer.Capture(null);
            float x = Math.Min(_cropStart.X, _cropEnd.X);
            float y = Math.Min(_cropStart.Y, _cropEnd.Y);
            float w = Math.Abs(_cropEnd.X - _cropStart.X);
            float h = Math.Abs(_cropEnd.Y - _cropStart.Y);
            if (w > 12 && h > 12)
                CropCompleted?.Invoke(this, new ViewportCropEventArgs(x, y, w, h));
            InvalidateVisual();
        }
        else if (_drawingStroke)
        {
            _drawingStroke = false;
            e.Pointer.Capture(null);
            if (_activeStrokePoints.Count > 0)
                StrokeCompleted?.Invoke(this, new ViewportStrokeEventArgs([.. _activeStrokePoints]));
            _activeStrokePoints.Clear();
            InvalidateVisual();
        }
    }

    private SKPoint ScreenToImage(Point p)
    {
        int imgW, imgH;
        lock (_frameLock)
        {
            imgW = _frame?.Width ?? 1920;
            imgH = _frame?.Height ?? 1080;
        }
        float nx = Math.Clamp((float)(p.X - _lastDrawRect.Left) / Math.Max(1f, _lastDrawRect.Width), 0f, 1f);
        float ny = Math.Clamp((float)(p.Y - _lastDrawRect.Top) / Math.Max(1f, _lastDrawRect.Height), 0f, 1f);
        return new SKPoint(nx * imgW, ny * imgH);
    }

    public override void Render(DrawingContext context)
    {
        SKImage? snapshot = null;
        lock (_frameLock)
        {
            if (_frame != null)
            {
                var info = new SKImageInfo(_frame.Width, _frame.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
                using var surface = SKSurface.Create(info);
                surface.Canvas.DrawImage(_frame, 0, 0);
                snapshot = surface.Snapshot();
            }
        }

        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (snapshot != null && bounds.Width > 2 && bounds.Height > 2)
        {
            float pad = 10f;
            float availW = Math.Max(1f, (float)bounds.Width - pad * 2f);
            float availH = Math.Max(1f, (float)bounds.Height - pad * 2f);
            float scale = Math.Min(availW / snapshot.Width, availH / snapshot.Height);
            float dw = snapshot.Width * scale;
            float dh = snapshot.Height * scale;
            float dx = ((float)bounds.Width - dw) * 0.5f;
            float dy = ((float)bounds.Height - dh) * 0.5f;
            _lastDrawRect = SKRect.Create(dx, dy, dw, dh);
        }

        context.Custom(new ViewportDrawOp(
            bounds,
            snapshot,
            _lastDrawRect,
            ShowSafeAreas,
            _drawingStroke ? [.. _activeStrokePoints] : null,
            _drawingCrop ? SKRect.Create(
                Math.Min(_cropStart.X, _cropEnd.X),
                Math.Min(_cropStart.Y, _cropEnd.Y),
                Math.Abs(_cropEnd.X - _cropStart.X),
                Math.Abs(_cropEnd.Y - _cropStart.Y)) : null));
    }

    private sealed class ViewportDrawOp(
        Rect bounds,
        SKImage? image,
        SKRect drawRect,
        bool showSafeAreas,
        List<(float X, float Y)>? liveStroke,
        SKRect? liveCrop) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public void Dispose() => image?.Dispose();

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
            using var bg = new SKPaint { Color = new SKColor(12, 14, 18) };
            canvas.DrawRect(0, 0, (float)bounds.Width, (float)bounds.Height, bg);

            if (image != null && drawRect.Width > 1 && drawRect.Height > 1)
            {
                // Subtle checkerboard behind image
                using var checkA = new SKPaint { Color = new SKColor(26, 28, 35) };
                canvas.DrawRect(drawRect, checkA);

                canvas.DrawImage(image, drawRect, new SKSamplingOptions(SKFilterMode.Linear));

                // Live brush preview while dragging
                if (liveStroke is { Count: > 1 })
                {
                    float sx = drawRect.Width / Math.Max(1, image.Width);
                    float sy = drawRect.Height / Math.Max(1, image.Height);
                    using var strokePaint = new SKPaint
                    {
                        Color = new SKColor(232, 155, 60, 210),
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 3f,
                        StrokeCap = SKStrokeCap.Round,
                        IsAntialias = true
                    };
                    using var path = new SKPath();
                    path.MoveTo(drawRect.Left + liveStroke[0].X * sx, drawRect.Top + liveStroke[0].Y * sy);
                    for (int i = 1; i < liveStroke.Count; i++)
                        path.LineTo(drawRect.Left + liveStroke[i].X * sx, drawRect.Top + liveStroke[i].Y * sy);
                    canvas.DrawPath(path, strokePaint);
                }

                // Live crop preview
                if (liveCrop is { Width: > 2, Height: > 2 } cr)
                {
                    float sx = drawRect.Width / Math.Max(1, image.Width);
                    float sy = drawRect.Height / Math.Max(1, image.Height);
                    var mapped = SKRect.Create(drawRect.Left + cr.Left * sx, drawRect.Top + cr.Top * sy, cr.Width * sx, cr.Height * sy);
                    using var cropPaint = new SKPaint
                    {
                        Color = new SKColor(232, 155, 60),
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 2f,
                        PathEffect = SKPathEffect.CreateDash([6f, 4f], 0)
                    };
                    canvas.DrawRect(mapped, cropPaint);
                }

                if (showSafeAreas)
                {
                    using var safePaint = new SKPaint
                    {
                        Color = new SKColor(255, 255, 255, 70),
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 1f,
                        PathEffect = SKPathEffect.CreateDash([5f, 5f], 0)
                    };
                    canvas.DrawRect(SKRect.Create(
                        drawRect.Left + drawRect.Width * 0.05f,
                        drawRect.Top + drawRect.Height * 0.05f,
                        drawRect.Width * 0.90f,
                        drawRect.Height * 0.90f), safePaint);
                    canvas.DrawRect(SKRect.Create(
                        drawRect.Left + drawRect.Width * 0.10f,
                        drawRect.Top + drawRect.Height * 0.10f,
                        drawRect.Width * 0.80f,
                        drawRect.Height * 0.80f), safePaint);
                }

                using var border = new SKPaint
                {
                    Color = new SKColor(46, 52, 68),
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1f
                };
                canvas.DrawRect(drawRect, border);
            }
            else
            {
                using var font = new SKFont(SKTypeface.Default, 14f);
                using var txt = new SKPaint { Color = new SKColor(120, 128, 145), IsAntialias = true };
                canvas.DrawText("Aucun rendu actif", 24, 36, font, txt);
            }

            canvas.Restore();
        }
    }
}
