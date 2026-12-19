using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using OpenCraft.Desktop.Services;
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

public sealed class ViewportTransformEventArgs(float posX, float posY, float scaleX, float scaleY) : EventArgs
{
    public float PosX { get; } = posX;
    public float PosY { get; } = posY;
    public float ScaleX { get; } = scaleX;
    public float ScaleY { get; } = scaleY;
}

/// <summary>
/// Hardware-accelerated Skia viewport supporting zoom/pan, A/B split wipe comparison, safe-area guides,
/// interactive on-canvas Transform Gizmo (drag to move, drag corners to scale), Photo brush/crop tools,
/// and direct OS + in-app Drag & Drop with luminous drop overlay feedback.
/// </summary>
public sealed class SkiaViewportControl : Control
{
    private readonly object _frameLock = new();
    private SKImage? _frame;
    private SKRect _lastDrawRect;
    private bool _draggingSplit;
    private bool _drawingStroke;
    private bool _drawingCrop;
    private bool _panning;
    private Point _panStart;
    private float _panX;
    private float _panY;

    // On-canvas transform gizmo drag state
    private enum TransformHandle { None, Move, TopLeft, TopRight, BottomLeft, BottomRight }
    private TransformHandle _activeHandle = TransformHandle.None;
    private Point _transformStartPt;
    private float _origPosX;
    private float _origPosY;
    private float _origScaleX;
    private float _origScaleY;

    // Drag & Drop hover label
    private string? _dropOverlayLabel;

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

    public static readonly StyledProperty<bool> EnableTransformOverlayProperty =
        AvaloniaProperty.Register<SkiaViewportControl, bool>(nameof(EnableTransformOverlay));

    public static readonly StyledProperty<float> TransformPosXProperty =
        AvaloniaProperty.Register<SkiaViewportControl, float>(nameof(TransformPosX));

    public static readonly StyledProperty<float> TransformPosYProperty =
        AvaloniaProperty.Register<SkiaViewportControl, float>(nameof(TransformPosY));

    public static readonly StyledProperty<float> TransformScaleXProperty =
        AvaloniaProperty.Register<SkiaViewportControl, float>(nameof(TransformScaleX), 1f);

    public static readonly StyledProperty<float> TransformScaleYProperty =
        AvaloniaProperty.Register<SkiaViewportControl, float>(nameof(TransformScaleY), 1f);

    public static readonly StyledProperty<float> TransformRotationDegProperty =
        AvaloniaProperty.Register<SkiaViewportControl, float>(nameof(TransformRotationDeg), 0f);

    public static readonly StyledProperty<int> ProjectWidthProperty =
        AvaloniaProperty.Register<SkiaViewportControl, int>(nameof(ProjectWidth), 1920);

    public static readonly StyledProperty<int> ProjectHeightProperty =
        AvaloniaProperty.Register<SkiaViewportControl, int>(nameof(ProjectHeight), 1080);

    public static readonly StyledProperty<double> ViewportZoomProperty =
        AvaloniaProperty.Register<SkiaViewportControl, double>(nameof(ViewportZoom), 1.0);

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

    public bool EnableTransformOverlay
    {
        get => GetValue(EnableTransformOverlayProperty);
        set => SetValue(EnableTransformOverlayProperty, value);
    }

    public float TransformPosX
    {
        get => GetValue(TransformPosXProperty);
        set => SetValue(TransformPosXProperty, value);
    }

    public float TransformPosY
    {
        get => GetValue(TransformPosYProperty);
        set => SetValue(TransformPosYProperty, value);
    }

    public float TransformScaleX
    {
        get => GetValue(TransformScaleXProperty);
        set => SetValue(TransformScaleXProperty, value);
    }

    public float TransformScaleY
    {
        get => GetValue(TransformScaleYProperty);
        set => SetValue(TransformScaleYProperty, value);
    }

    public float TransformRotationDeg
    {
        get => GetValue(TransformRotationDegProperty);
        set => SetValue(TransformRotationDegProperty, value);
    }

    public int ProjectWidth
    {
        get => GetValue(ProjectWidthProperty);
        set => SetValue(ProjectWidthProperty, value);
    }

    public int ProjectHeight
    {
        get => GetValue(ProjectHeightProperty);
        set => SetValue(ProjectHeightProperty, value);
    }

    public double ViewportZoom
    {
        get => GetValue(ViewportZoomProperty);
        set => SetValue(ViewportZoomProperty, Math.Clamp(value, 0.25, 4.0));
    }

    public event EventHandler<float>? SplitPositionChanged;
    public event EventHandler<ViewportStrokeEventArgs>? StrokeCompleted;
    public event EventHandler<ViewportCropEventArgs>? CropCompleted;
    public event EventHandler<ViewportTransformEventArgs>? TransformChanged;
    public event EventHandler<(float ImageX, float ImageY)>? CanvasClicked;
    public event EventHandler<StudioDragPayload>? AssetDropped;
    public event EventHandler<IReadOnlyList<string>>? ExternalFilesDropped;

    static SkiaViewportControl()
    {
        AffectsRender<SkiaViewportControl>(
            ShowSplitComparisonProperty,
            SplitPositionProperty,
            ShowSafeAreasProperty,
            EnableTransformOverlayProperty,
            TransformPosXProperty,
            TransformPosYProperty,
            TransformScaleXProperty,
            TransformScaleYProperty,
            TransformRotationDegProperty,
            ViewportZoomProperty);
    }

    public SkiaViewportControl()
    {
        ClipToBounds = true;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnViewportDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnViewportDragLeave);
        AddHandler(DragDrop.DropEvent, OnViewportDrop);
    }

    public void ResetView()
    {
        ViewportZoom = 1.0;
        _panX = 0;
        _panY = 0;
        InvalidateVisual();
    }

    public void SetFrame(SKImage? image, bool takeOwnership = false)
    {
        SKImage? next = null;
        if (image != null)
        {
            if (takeOwnership)
            {
                next = image;
            }
            else
            {
                var info = new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
                using var surface = SKSurface.Create(info);
                surface.Canvas.DrawImage(image, 0, 0);
                next = surface.Snapshot();
            }
        }
        lock (_frameLock)
        {
            _frame?.Dispose();
            _frame = next;
        }
        InvalidateVisual();
    }

    public void UpdateInAppDrag(StudioDragPayload payload)
    {
        if (payload.Kind == StudioDragKind.PhotoLayer) return;
        _dropOverlayLabel = payload.Kind switch
        {
            StudioDragKind.Lut => $"Appliquer filtre : {payload.Label}",
            StudioDragKind.Effect => $"Ajouter effet GPU : {payload.Label}",
            StudioDragKind.Transition => $"Appliquer transition : {payload.Label}",
            StudioDragKind.Motion => $"Appliquer animation : {payload.Label}",
            StudioDragKind.TextPreset => $"Ajouter titre : {payload.Label}",
            StudioDragKind.PhotoFilter => $"Appliquer filtre photo : {payload.Label}",
            _ => $"Déposer : {payload.Label}"
        };
        InvalidateVisual();
    }

    public void ClearDragPreview()
    {
        if (_dropOverlayLabel == null) return;
        _dropOverlayLabel = null;
        InvalidateVisual();
    }

    public void CommitInAppDrag(StudioDragPayload payload)
    {
        ClearDragPreview();
        if (payload.Kind != StudioDragKind.PhotoLayer)
            AssetDropped?.Invoke(this, payload);
    }

    private void OnViewportDragOver(object? sender, DragEventArgs e)
    {
        if (StudioDragDrop.HasExternalFiles(e.DataTransfer))
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
            var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
            _dropOverlayLabel = paths.Count == 1
                ? $"Importer : {Path.GetFileName(paths[0])}"
                : $"Importer {paths.Count} éléments";
            InvalidateVisual();
            return;
        }

        e.DragEffects = DragDropEffects.None;
    }

    private void OnViewportDragLeave(object? sender, DragEventArgs e) => ClearDragPreview();

    private void OnViewportDrop(object? sender, DragEventArgs e)
    {
        ClearDragPreview();
        var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
        if (paths.Count > 0)
        {
            e.Handled = true;
            ExternalFilesDropped?.Invoke(this, paths);
        }
    }

    private SKRect ComputeTransformGizmoRect()
    {
        float pw = Math.Max(1f, ProjectWidth);
        float ph = Math.Max(1f, ProjectHeight);
        float rx = _lastDrawRect.Width / pw;
        float ry = _lastDrawRect.Height / ph;
        float cx = _lastDrawRect.MidX + TransformPosX * rx;
        float cy = _lastDrawRect.MidY + TransformPosY * ry;
        float bw = Math.Max(24f, _lastDrawRect.Width * Math.Clamp(TransformScaleX, 0.05f, 5f));
        float bh = Math.Max(24f, _lastDrawRect.Height * Math.Clamp(TransformScaleY, 0.05f, 5f));
        return SKRect.Create(cx - bw * 0.5f, cy - bh * 0.5f, bw, bh);
    }

    private TransformHandle HitTestTransformHandle(Point pos)
    {
        if (!EnableTransformOverlay || _lastDrawRect.Width < 20) return TransformHandle.None;
        var r = ComputeTransformGizmoRect();
        const float tol = 11f;
        if (Dist(pos, r.Left, r.Top) <= tol) return TransformHandle.TopLeft;
        if (Dist(pos, r.Right, r.Top) <= tol) return TransformHandle.TopRight;
        if (Dist(pos, r.Left, r.Bottom) <= tol) return TransformHandle.BottomLeft;
        if (Dist(pos, r.Right, r.Bottom) <= tol) return TransformHandle.BottomRight;
        if (pos.X >= r.Left && pos.X <= r.Right && pos.Y >= r.Top && pos.Y <= r.Bottom)
            return TransformHandle.Move;
        return TransformHandle.None;
    }

    private static float Dist(Point p, float x, float y) =>
        MathF.Sqrt((float)((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y)));

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            double factor = e.Delta.Y > 0 ? 1.15 : 0.87;
            ViewportZoom = Math.Clamp(ViewportZoom * factor, 0.25, 4.0);
            if (Math.Abs(ViewportZoom - 1.0) < 0.06) { ViewportZoom = 1.0; _panX = 0; _panY = 0; }
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pos = e.GetPosition(this);
        var pt = e.GetCurrentPoint(this);

        if (pt.Properties.IsMiddleButtonPressed)
        {
            _panning = true;
            _panStart = pos;
            e.Pointer.Capture(this);
            return;
        }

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

        if (EnableTransformOverlay && !EnablePhotoInteraction && pt.Properties.IsLeftButtonPressed && _lastDrawRect.Width > 20)
        {
            var imgPt = ScreenToImage(pos);
            CanvasClicked?.Invoke(this, (imgPt.X, imgPt.Y));

            var handle = HitTestTransformHandle(pos);
            if (handle != TransformHandle.None)
            {
                _activeHandle = handle;
                _transformStartPt = pos;
                _origPosX = TransformPosX;
                _origPosY = TransformPosY;
                _origScaleX = TransformScaleX;
                _origScaleY = TransformScaleY;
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

        if (_panning)
        {
            _panX += (float)(pos.X - _panStart.X);
            _panY += (float)(pos.Y - _panStart.Y);
            _panStart = pos;
            InvalidateVisual();
            return;
        }

        if (_draggingSplit && _lastDrawRect.Width > 10)
        {
            float norm = Math.Clamp((float)(pos.X - _lastDrawRect.Left) / _lastDrawRect.Width, 0.03f, 0.97f);
            SplitPosition = norm;
            SplitPositionChanged?.Invoke(this, norm);
            InvalidateVisual();
            return;
        }

        if (_activeHandle != TransformHandle.None && _lastDrawRect.Width > 10)
        {
            float pw = Math.Max(1f, ProjectWidth);
            float ph = Math.Max(1f, ProjectHeight);
            float dxProj = (float)(pos.X - _transformStartPt.X) * (pw / _lastDrawRect.Width);
            float dyProj = (float)(pos.Y - _transformStartPt.Y) * (ph / _lastDrawRect.Height);

            if (_activeHandle == TransformHandle.Move)
            {
                float nx = Math.Clamp(_origPosX + dxProj, -pw, pw);
                float ny = Math.Clamp(_origPosY + dyProj, -ph, ph);
                // Snap subtly to dead center (0,0)
                if (MathF.Abs(nx) < 12f) nx = 0f;
                if (MathF.Abs(ny) < 12f) ny = 0f;
                TransformPosX = nx;
                TransformPosY = ny;
                TransformChanged?.Invoke(this, new ViewportTransformEventArgs(nx, ny, TransformScaleX, TransformScaleY));
            }
            else
            {
                float signX = _activeHandle is TransformHandle.TopRight or TransformHandle.BottomRight ? 1f : -1f;
                float signY = _activeHandle is TransformHandle.BottomLeft or TransformHandle.BottomRight ? 1f : -1f;
                float delta = (dxProj * signX / pw + dyProj * signY / ph);
                float ratio = Math.Clamp(1f + delta * 1.4f, 0.1f, 3.0f);
                float nsx = Math.Clamp(_origScaleX * ratio, 0.1f, 3.0f);
                float nsy = Math.Clamp(_origScaleY * ratio, 0.1f, 3.0f);
                TransformScaleX = nsx;
                TransformScaleY = nsy;
                TransformChanged?.Invoke(this, new ViewportTransformEventArgs(TransformPosX, TransformPosY, nsx, nsy));
            }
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
            return;
        }

        // Dynamic hover cursors
        if (EnableTransformOverlay && !EnablePhotoInteraction)
        {
            var h = HitTestTransformHandle(pos);
            Cursor = h switch
            {
                TransformHandle.TopLeft or TransformHandle.BottomRight => new Cursor(StandardCursorType.TopLeftCorner),
                TransformHandle.TopRight or TransformHandle.BottomLeft => new Cursor(StandardCursorType.TopRightCorner),
                TransformHandle.Move => new Cursor(StandardCursorType.SizeAll),
                _ => Cursor.Default
            };
        }
        else if (EnablePhotoInteraction)
        {
            Cursor = new Cursor(StandardCursorType.Cross);
        }
        else
        {
            Cursor = Cursor.Default;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_panning)
        {
            _panning = false;
            e.Pointer.Capture(null);
        }
        else if (_draggingSplit)
        {
            _draggingSplit = false;
            e.Pointer.Capture(null);
        }
        else if (_activeHandle != TransformHandle.None)
        {
            _activeHandle = TransformHandle.None;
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
        int imgW = 0, imgH = 0;
        lock (_frameLock)
        {
            if (_frame != null)
            {
                imgW = _frame.Width;
                imgH = _frame.Height;
            }
        }

        var bounds = new Rect(0, 0, Bounds.Width, Bounds.Height);
        if (imgW > 0 && imgH > 0 && bounds.Width > 2 && bounds.Height > 2)
        {
            float pad = 22f;
            float availW = Math.Max(1f, (float)bounds.Width - pad * 2f);
            float availH = Math.Max(1f, (float)bounds.Height - pad * 2f);
            float baseScale = Math.Min(availW / imgW, availH / imgH);
            float scale = baseScale * (float)ViewportZoom;
            float dw = imgW * scale;
            float dh = imgH * scale;
            float dx = ((float)bounds.Width - dw) * 0.5f + _panX;
            float dy = ((float)bounds.Height - dh) * 0.5f + _panY;
            _lastDrawRect = SKRect.Create(dx, dy, dw, dh);
        }

        SKRect? gizmo = (EnableTransformOverlay && !EnablePhotoInteraction && _lastDrawRect.Width > 20)
            ? ComputeTransformGizmoRect()
            : null;

        context.Custom(new ViewportDrawOp(
            this,
            bounds,
            _lastDrawRect,
            ShowSafeAreas,
            EnablePhotoInteraction,
            _drawingStroke ? [.. _activeStrokePoints] : null,
            _drawingCrop ? SKRect.Create(
                Math.Min(_cropStart.X, _cropEnd.X),
                Math.Min(_cropStart.Y, _cropEnd.Y),
                Math.Abs(_cropEnd.X - _cropStart.X),
                Math.Abs(_cropEnd.Y - _cropStart.Y)) : null,
            gizmo,
            TransformRotationDeg,
            _dropOverlayLabel));
    }

    private sealed class ViewportDrawOp(
        SkiaViewportControl owner,
        Rect bounds,
        SKRect drawRect,
        bool showSafeAreas,
        bool showCheckerboard,
        List<(float X, float Y)>? liveStroke,
        SKRect? liveCrop,
        SKRect? transformGizmo,
        float transformRotationDeg,
        string? dropOverlayLabel) : ICustomDrawOperation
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
            using var bg = new SKPaint { Color = new SKColor(12, 14, 18) };
            canvas.DrawRect(0, 0, (float)bounds.Width, (float)bounds.Height, bg);

            lock (owner._frameLock)
            {
                var image = owner._frame;
                if (image != null && drawRect.Width > 1 && drawRect.Height > 1)
                {
                    if (showCheckerboard)
                    {
                        canvas.Save();
                        canvas.ClipRect(drawRect);
                        using var c1 = new SKPaint { Color = new SKColor(26, 29, 36) };
                        using var c2 = new SKPaint { Color = new SKColor(34, 38, 47) };
                        canvas.DrawRect(drawRect, c1);
                        const float cell = 14f;
                        for (float y = drawRect.Top; y < drawRect.Bottom; y += cell)
                        {
                            int row = (int)((y - drawRect.Top) / cell);
                            for (float x = drawRect.Left + (row % 2) * cell; x < drawRect.Right; x += cell * 2f)
                                canvas.DrawRect(x, y, cell, cell, c2);
                        }
                        canvas.Restore();
                    }
                    else
                    {
                        using var frameBg = new SKPaint { Color = new SKColor(14, 16, 21) };
                        canvas.DrawRect(drawRect, frameBg);
                    }

                    canvas.DrawImage(image, drawRect, new SKSamplingOptions(SKFilterMode.Linear));

                    if (liveStroke is { Count: > 1 })
                    {
                        float sx = drawRect.Width / Math.Max(1, image.Width);
                        float sy = drawRect.Height / Math.Max(1, image.Height);
                        using var strokePaint = new SKPaint
                        {
                            Color = new SKColor(0, 198, 215, 220),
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

                    if (liveCrop is { Width: > 2, Height: > 2 } cr)
                    {
                        float sx = drawRect.Width / Math.Max(1, image.Width);
                        float sy = drawRect.Height / Math.Max(1, image.Height);
                        var mapped = SKRect.Create(drawRect.Left + cr.Left * sx, drawRect.Top + cr.Top * sy, cr.Width * sx, cr.Height * sy);
                        using var cropPaint = new SKPaint
                        {
                            Color = new SKColor(0, 198, 215),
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

                    // On-canvas interactive Transform Gizmo (rotated & clamped so handles never clip)
                    if (transformGizmo is { Width: > 10, Height: > 10 } gz)
                    {
                        var accent = Services.StudioThemeService.CurrentSkAccent;
                        canvas.Save();
                        if (MathF.Abs(transformRotationDeg) > 0.05f)
                            canvas.RotateDegrees(transformRotationDeg, gz.MidX, gz.MidY);

                        using var boxStroke = new SKPaint
                        {
                            Color = accent.WithAlpha(225),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 1.6f,
                            IsAntialias = true
                        };
                        canvas.DrawRect(gz, boxStroke);

                        // Center crosshair anchor
                        using var anchorPaint = new SKPaint { Color = accent.WithAlpha(190), StrokeWidth = 1.3f, IsAntialias = true };
                        canvas.DrawLine(gz.MidX - 7, gz.MidY, gz.MidX + 7, gz.MidY, anchorPaint);
                        canvas.DrawLine(gz.MidX, gz.MidY - 7, gz.MidX, gz.MidY + 7, anchorPaint);

                        // 4 corner resize handles (clamped slightly inside viewport bounds when scaled large)
                        using var handleFill = new SKPaint { Color = SKColors.White, IsAntialias = true };
                        using var handleBorder = new SKPaint { Color = accent, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, IsAntialias = true };
                        SKPoint[] corners =
                        [
                            new(Math.Clamp(gz.Left, 8f, (float)bounds.Width - 8f), Math.Clamp(gz.Top, 8f, (float)bounds.Height - 8f)),
                            new(Math.Clamp(gz.Right, 8f, (float)bounds.Width - 8f), Math.Clamp(gz.Top, 8f, (float)bounds.Height - 8f)),
                            new(Math.Clamp(gz.Left, 8f, (float)bounds.Width - 8f), Math.Clamp(gz.Bottom, 8f, (float)bounds.Height - 8f)),
                            new(Math.Clamp(gz.Right, 8f, (float)bounds.Width - 8f), Math.Clamp(gz.Bottom, 8f, (float)bounds.Height - 8f))
                        ];
                        foreach (var c in corners)
                        {
                            var hr = SKRect.Create(c.X - 5.5f, c.Y - 5.5f, 11, 11);
                            canvas.DrawRoundRect(hr, 3f, 3f, handleFill);
                            canvas.DrawRoundRect(hr, 3f, 3f, handleBorder);
                        }
                        canvas.Restore();
                    }

                    using var border = new SKPaint
                    {
                        Color = new SKColor(42, 46, 58),
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 1f
                    };
                    canvas.DrawRect(drawRect, border);
                }
            }

            // Luminous Drag & Drop Overlay inside Viewport
            if (!string.IsNullOrWhiteSpace(dropOverlayLabel))
            {
                var r = SKRect.Create(8, 8, Math.Max(10, (float)bounds.Width - 16), Math.Max(10, (float)bounds.Height - 16));
                using var tint = new SKPaint { Color = new SKColor(0, 198, 215, 36), IsAntialias = true };
                using var dash = new SKPaint
                {
                    Color = new SKColor(0, 224, 244),
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 2.4f,
                    IsAntialias = true,
                    PathEffect = SKPathEffect.CreateDash([8f, 5f], 0)
                };
                canvas.DrawRoundRect(r, 10, 10, tint);
                canvas.DrawRoundRect(r, 10, 10, dash);

                using var pillBg = new SKPaint { Color = new SKColor(12, 24, 32, 235), IsAntialias = true };
                using var font = new SKFont(SKTypeface.Default, 13f);
                using var txtPaint = new SKPaint { Color = new SKColor(225, 250, 255), IsAntialias = true };
                float tw = font.MeasureText(dropOverlayLabel);
                var pill = SKRect.Create(r.MidX - tw * 0.5f - 18, r.MidY - 18, tw + 36, 36);
                using var pillBorder = new SKPaint { Color = new SKColor(0, 198, 215), Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, IsAntialias = true };
                canvas.DrawRoundRect(pill, 8, 8, pillBg);
                canvas.DrawRoundRect(pill, 8, 8, pillBorder);
                canvas.DrawText(dropOverlayLabel, r.MidX - tw * 0.5f, r.MidY + 5, font, txtPaint);
            }

            canvas.Restore();
        }
    }
}
