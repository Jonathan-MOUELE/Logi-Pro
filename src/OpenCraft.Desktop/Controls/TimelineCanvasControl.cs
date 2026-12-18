using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Time;
using OpenCraft.Core.Timeline;
using SkiaSharp;

namespace OpenCraft.Desktop.Controls;

public enum TimelineToolMode
{
    Select,
    Razor
}

/// <summary>
/// Interactive CapCut-style multi-track NLE timeline canvas rendered with SkiaSharp 3.
/// Supports zoom binding, magnetic snap, scrubbing, move, trim, razor split, and track lock/mute/visibility toggles.
/// </summary>
public sealed class TimelineCanvasControl : Control
{
    private const float HeaderWidth = 182f;
    private const float RulerHeight = 26f;
    private const float TrackHeight = 36f;
    private const float TrackGap = 3f;

    private TimelineModel? _timeline;
    private List<MediaAsset> _mediaBin = [];
    private double _scrollOffsetSeconds;
    private float _verticalScrollPx;

    private enum DragKind { None, Scrub, MoveClip, TrimLeft, TrimRight }
    private DragKind _dragKind = DragKind.None;
    private string? _dragClipId;
    private double _dragStartX;
    private double _origStartSec;
    private double _origDurSec;

    public static readonly StyledProperty<TimelineToolMode> ToolModeProperty =
        AvaloniaProperty.Register<TimelineCanvasControl, TimelineToolMode>(nameof(ToolMode), TimelineToolMode.Select);

    public static readonly StyledProperty<double> ZoomLevelProperty =
        AvaloniaProperty.Register<TimelineCanvasControl, double>(nameof(ZoomLevel), 88.0);

    public static readonly StyledProperty<bool> SnapEnabledProperty =
        AvaloniaProperty.Register<TimelineCanvasControl, bool>(nameof(SnapEnabled), true);

    public TimelineToolMode ToolMode
    {
        get => GetValue(ToolModeProperty);
        set => SetValue(ToolModeProperty, value);
    }

    public double ZoomLevel
    {
        get => GetValue(ZoomLevelProperty);
        set => SetValue(ZoomLevelProperty, Math.Clamp(value, 20.0, 400.0));
    }

    public bool SnapEnabled
    {
        get => GetValue(SnapEnabledProperty);
        set => SetValue(SnapEnabledProperty, value);
    }

    public event EventHandler<double>? PlayheadScrubbed;
    public event EventHandler<string?>? ClipSelected;
    public event EventHandler<(string ClipId, double NewStart)>? ClipMoved;
    public event EventHandler<(string ClipId, double NewStart, double NewDuration)>? ClipTrimmed;
    public event EventHandler<(string ClipId, double SplitSeconds)>? ClipSplitRequested;
    public event EventHandler? TrackStateToggled;

    static TimelineCanvasControl()
    {
        AffectsRender<TimelineCanvasControl>(ZoomLevelProperty, SnapEnabledProperty, ToolModeProperty);
    }

    public TimelineCanvasControl()
    {
        ClipToBounds = true;
    }

    public void UpdateTimeline(TimelineModel timeline, IReadOnlyList<MediaAsset> mediaBin)
    {
        _timeline = timeline;
        _mediaBin = [.. mediaBin];
        InvalidateVisual();
    }

    private double XToSeconds(double x) => Math.Max(0, _scrollOffsetSeconds + (x - HeaderWidth) / ZoomLevel);
    private double SecondsToX(double sec) => HeaderWidth + (sec - _scrollOffsetSeconds) * ZoomLevel;

    private double ApplySnap(double candidateSec, string ignoreClipId)
    {
        if (!SnapEnabled || _timeline == null) return Math.Max(0, candidateSec);
        double thresholdSec = 10.0 / Math.Max(20.0, ZoomLevel);
        double best = candidateSec;
        double minDelta = thresholdSec;

        if (Math.Abs(candidateSec - _timeline.PlayheadSeconds) < minDelta)
        {
            minDelta = Math.Abs(candidateSec - _timeline.PlayheadSeconds);
            best = _timeline.PlayheadSeconds;
        }
        if (Math.Abs(candidateSec) < minDelta) best = 0;

        foreach (var t in _timeline.Tracks)
        {
            foreach (var c in t.Clips)
            {
                if (c.Id == ignoreClipId) continue;
                if (Math.Abs(candidateSec - c.StartSeconds) < minDelta) { minDelta = Math.Abs(candidateSec - c.StartSeconds); best = c.StartSeconds; }
                if (Math.Abs(candidateSec - c.EndSeconds) < minDelta) { minDelta = Math.Abs(candidateSec - c.EndSeconds); best = c.EndSeconds; }
            }
        }
        return Math.Max(0, best);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            double factor = e.Delta.Y > 0 ? 1.15 : 0.87;
            ZoomLevel = Math.Clamp(ZoomLevel * factor, 20.0, 400.0);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) || Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y))
        {
            double delta = Math.Abs(e.Delta.X) > 0 ? e.Delta.X : e.Delta.Y;
            _scrollOffsetSeconds = Math.Max(0, _scrollOffsetSeconds - delta * 0.75);
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_timeline != null)
        {
            float contentH = _timeline.Tracks.Count * (TrackHeight + TrackGap);
            float viewH = Math.Max(1f, (float)Bounds.Height - RulerHeight);
            float maxScroll = Math.Max(0f, contentH - viewH + 12f);
            _verticalScrollPx = Math.Clamp(_verticalScrollPx - (float)e.Delta.Y * 28f, 0f, maxScroll);
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_timeline == null) return;

        var pos = e.GetPosition(this);

        // Track header interactive buttons (Lock / Visible / Mute)
        if (pos.X < HeaderWidth && pos.Y > RulerHeight)
        {
            int ti = (int)((pos.Y - RulerHeight + _verticalScrollPx) / (TrackHeight + TrackGap));
            if (ti >= 0 && ti < _timeline.Tracks.Count)
            {
                var tr = _timeline.Tracks[ti];
                if (pos.X >= 114 && pos.X < 134) tr.Locked = !tr.Locked;
                else if (pos.X >= 134 && pos.X < 154) tr.Visible = !tr.Visible;
                else if (pos.X >= 154 && pos.X < 176) tr.Muted = !tr.Muted;
                TrackStateToggled?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
            }
            return;
        }

        if (pos.X < HeaderWidth) return;

        double clickSec = XToSeconds(pos.X);
        if (pos.Y <= RulerHeight)
        {
            _dragKind = DragKind.Scrub;
            e.Pointer.Capture(this);
            PlayheadScrubbed?.Invoke(this, clickSec);
            return;
        }

        int trackIdx = (int)((pos.Y - RulerHeight + _verticalScrollPx) / (TrackHeight + TrackGap));
        if (trackIdx >= 0 && trackIdx < _timeline.Tracks.Count)
        {
            var track = _timeline.Tracks[trackIdx];
            if (!track.Locked)
            {
                foreach (var clip in track.Clips)
                {
                    double x0 = SecondsToX(clip.StartSeconds);
                    double x1 = SecondsToX(clip.EndSeconds);
                    if (pos.X >= x0 - 4 && pos.X <= x1 + 4)
                    {
                        ClipSelected?.Invoke(this, clip.Id);

                        if (ToolMode == TimelineToolMode.Razor)
                        {
                            ClipSplitRequested?.Invoke(this, (clip.Id, clickSec));
                            return;
                        }

                        _dragClipId = clip.Id;
                        _dragStartX = pos.X;
                        _origStartSec = clip.StartSeconds;
                        _origDurSec = clip.DurationSeconds;

                        if (Math.Abs(pos.X - x0) <= 8) _dragKind = DragKind.TrimLeft;
                        else if (Math.Abs(pos.X - x1) <= 8) _dragKind = DragKind.TrimRight;
                        else _dragKind = DragKind.MoveClip;

                        e.Pointer.Capture(this);
                        return;
                    }
                }
            }
        }

        _dragKind = DragKind.Scrub;
        e.Pointer.Capture(this);
        PlayheadScrubbed?.Invoke(this, clickSec);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_timeline == null || _dragKind == DragKind.None) return;

        var pos = e.GetPosition(this);
        if (_dragKind == DragKind.Scrub)
        {
            PlayheadScrubbed?.Invoke(this, XToSeconds(pos.X));
            return;
        }

        var clip = _timeline.FindClip(_dragClipId, out _);
        if (clip == null) return;

        double deltaSec = (pos.X - _dragStartX) / ZoomLevel;
        switch (_dragKind)
        {
            case DragKind.MoveClip:
                clip.StartSeconds = ApplySnap(_origStartSec + deltaSec, clip.Id);
                InvalidateVisual();
                break;
            case DragKind.TrimLeft:
                double clampedDelta = Math.Clamp(deltaSec, -_origStartSec, _origDurSec - 0.2);
                clip.StartSeconds = _origStartSec + clampedDelta;
                clip.DurationSeconds = _origDurSec - clampedDelta;
                InvalidateVisual();
                break;
            case DragKind.TrimRight:
                clip.DurationSeconds = Math.Max(0.2, _origDurSec + deltaSec);
                InvalidateVisual();
                break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragKind == DragKind.None) return;

        var kind = _dragKind;
        string? clipId = _dragClipId;
        _dragKind = DragKind.None;
        _dragClipId = null;
        e.Pointer.Capture(null);

        if (_timeline == null || string.IsNullOrEmpty(clipId)) return;
        var clip = _timeline.FindClip(clipId, out _);
        if (clip == null) return;

        if (kind == DragKind.MoveClip)
        {
            double targetStart = clip.StartSeconds;
            clip.StartSeconds = _origStartSec;
            ClipMoved?.Invoke(this, (clipId, targetStart));
        }
        else if (kind is DragKind.TrimLeft or DragKind.TrimRight)
        {
            double targetStart = clip.StartSeconds;
            double targetDur = clip.DurationSeconds;
            clip.StartSeconds = _origStartSec;
            clip.DurationSeconds = _origDurSec;
            ClipTrimmed?.Invoke(this, (clipId, targetStart, targetDur));
        }
    }

    public override void Render(DrawingContext context)
    {
        context.Custom(new TimelineDrawOp(
            new Rect(0, 0, Bounds.Width, Bounds.Height),
            _timeline,
            _mediaBin,
            ZoomLevel,
            _scrollOffsetSeconds,
            _verticalScrollPx));
    }

    private sealed class TimelineDrawOp(
        Rect bounds,
        TimelineModel? timeline,
        List<MediaAsset> mediaBin,
        double pixelsPerSecond,
        double scrollOffsetSec,
        float verticalScrollPx) : ICustomDrawOperation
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

            using var bgPaint = new SKPaint { Color = new SKColor(20, 21, 25) };
            canvas.DrawRect(0, 0, w, h, bgPaint);

            using var rulerBg = new SKPaint { Color = new SKColor(22, 23, 27) };
            canvas.DrawRect(0, 0, w, RulerHeight, rulerBg);

            using var tickPaint = new SKPaint { Color = new SKColor(68, 72, 84), StrokeWidth = 1f };
            using var minorTick = new SKPaint { Color = new SKColor(42, 45, 54), StrokeWidth = 1f };
            using var rulerFont = new SKFont(SKTypeface.Default, 10f);
            using var rulerTxt = new SKPaint { Color = new SKColor(145, 150, 165), IsAntialias = true };

            double fps = timeline?.Fps ?? 30.0;
            double visibleSec = (w - HeaderWidth) / pixelsPerSecond;
            int stepSec = pixelsPerSecond < 45 ? 5 : pixelsPerSecond < 90 ? 2 : 1;

            for (int s = 0; s <= (int)Math.Ceiling(scrollOffsetSec + visibleSec) + stepSec; s += stepSec)
            {
                float x = HeaderWidth + (float)((s - scrollOffsetSec) * pixelsPerSecond);
                if (x < HeaderWidth || x > w) continue;
                canvas.DrawLine(x, RulerHeight - 10, x, RulerHeight, tickPaint);
                for (int m = 1; m < 4; m++)
                {
                    float mx = x + (float)(m * (stepSec / 4.0) * pixelsPerSecond);
                    if (mx < w) canvas.DrawLine(mx, RulerHeight - 5, mx, RulerHeight, minorTick);
                }
                string tc = RationalTime.FormatSecondsAsTimecode(s, fps)[3..]; // MM:SS:FF
                canvas.DrawText(tc, x + 4, 15, rulerFont, rulerTxt);
            }

            using var headerBg = new SKPaint { Color = new SKColor(24, 26, 32) };
            canvas.DrawRect(0, RulerHeight, HeaderWidth, h - RulerHeight, headerBg);
            using var divPaint = new SKPaint { Color = new SKColor(39, 41, 48), StrokeWidth = 1f };
            canvas.DrawLine(HeaderWidth, 0, HeaderWidth, h, divPaint);
            canvas.DrawLine(0, RulerHeight, w, RulerHeight, divPaint);

            if (timeline != null)
            {
                var mediaMap = mediaBin.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
                using var trackFont = new SKFont(SKTypeface.Default, 11.5f);
                using var clipFont = new SKFont(SKTypeface.Default, 11f);
                using var whiteTxt = new SKPaint { Color = new SKColor(235, 238, 244), IsAntialias = true };

                canvas.Save();
                canvas.ClipRect(SKRect.Create(0, RulerHeight, w, Math.Max(1f, h - RulerHeight)));

                for (int ti = 0; ti < timeline.Tracks.Count; ti++)
                {
                    var track = timeline.Tracks[ti];
                    float ty = RulerHeight + ti * (TrackHeight + TrackGap) - verticalScrollPx;
                    if (ty + TrackHeight < RulerHeight) continue;
                    if (ty > h) break;

                    using var lanePaint = new SKPaint { Color = ti % 2 == 0 ? new SKColor(21, 22, 27) : new SKColor(24, 25, 31) };
                    canvas.DrawRect(HeaderWidth, ty, w - HeaderWidth, TrackHeight, lanePaint);

                    SKColor kindColor = track.Kind switch
                    {
                        TrackKind.Audio => new SKColor(16, 185, 129),
                        TrackKind.Text => new SKColor(244, 114, 182),
                        TrackKind.Adjustment => new SKColor(245, 158, 11),
                        _ => new SKColor(0, 198, 215)
                    };
                    DrawTrackGlyph(canvas, track.Kind, 12, ty + 12, kindColor);

                    canvas.Save();
                    canvas.ClipRect(SKRect.Create(28, ty, 82, TrackHeight));
                    canvas.DrawText(track.Name, 30, ty + 22, trackFont, whiteTxt);
                    canvas.Restore();

                    DrawHeaderToggleGlyph(canvas, "lock", 118, ty + 13, track.Locked ? new SKColor(0, 198, 215) : new SKColor(110, 116, 130));
                    DrawHeaderToggleGlyph(canvas, "eye", 138, ty + 13, track.Visible ? new SKColor(180, 186, 200) : new SKColor(75, 80, 92));
                    DrawHeaderToggleGlyph(canvas, "mute", 158, ty + 13, track.Muted ? new SKColor(239, 68, 68) : new SKColor(150, 156, 170));

                    // Clips
                    foreach (var clip in track.Clips)
                    {
                        float cx0 = HeaderWidth + (float)((clip.StartSeconds - scrollOffsetSec) * pixelsPerSecond);
                        float cw = (float)(clip.DurationSeconds * pixelsPerSecond);
                        if (cx0 + cw < HeaderWidth || cx0 > w) continue;

                        float drawX = Math.Max(HeaderWidth, cx0);
                        float drawW = Math.Max(8f, (cx0 + cw) - drawX);
                        var clipRect = SKRect.Create(drawX, ty + 4, drawW, TrackHeight - 8);

                        SKColor baseCol = track.Kind switch
                        {
                            TrackKind.Text => new SKColor(148, 56, 98),
                            TrackKind.Audio => new SKColor(15, 106, 78),
                            TrackKind.Adjustment => new SKColor(168, 104, 24),
                            _ => SKColor.TryParse(clip.ColorHex, out var parsed) ? parsed.WithAlpha(215) : new SKColor(32, 88, 148)
                        };

                        using var fillPaint = new SKPaint { Color = baseCol, IsAntialias = true };
                        canvas.DrawRoundRect(clipRect, 5, 5, fillPaint);

                        // Top header bar strip on clip (CapCut style)
                        using var topStrip = new SKPaint { Color = new SKColor(0, 0, 0, 70) };
                        canvas.DrawRoundRect(SKRect.Create(drawX, ty + 4, drawW, 16), 4, 4, topStrip);

                        if (mediaMap.TryGetValue(clip.AssetId, out var asset) && asset.AudioPeaks.Length > 0 && drawW > 30)
                        {
                            using var wavePaint = new SKPaint { Color = new SKColor(255, 255, 255, 85), StrokeWidth = 2f };
                            int bars = Math.Min(asset.AudioPeaks.Length, (int)(drawW / 5));
                            for (int bi = 0; bi < bars; bi++)
                            {
                                float px = drawX + 6 + bi * ((drawW - 12) / Math.Max(1, bars));
                                float amp = asset.AudioPeaks[bi % asset.AudioPeaks.Length] * 13f;
                                canvas.DrawLine(px, ty + TrackHeight - 9, px, ty + TrackHeight - 9 - amp, wavePaint);
                            }
                        }

                        if (clip.TransitionIn.Type != TransitionType.None)
                        {
                            using var trPaint = new SKPaint { Color = new SKColor(0, 198, 215, 210), IsAntialias = true };
                            canvas.DrawRoundRect(SKRect.Create(drawX + 2, ty + 22, 10, 14), 2, 2, trPaint);
                        }

                        bool selected = clip.Id == timeline.SelectedClipId;
                        using var borderPaint = new SKPaint
                        {
                            Color = selected ? new SKColor(0, 216, 232) : new SKColor(255, 255, 255, 45),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = selected ? 2.2f : 1f,
                            IsAntialias = true
                        };
                        canvas.DrawRoundRect(clipRect, 5, 5, borderPaint);

                        canvas.Save();
                        canvas.ClipRect(clipRect);
                        string fxTag = clip.Effects.Count > 0 ? $" +{clip.Effects.Count}" : "";
                        canvas.DrawText($"{clip.Name}{fxTag}", drawX + 6, ty + 16, clipFont, whiteTxt);
                        canvas.Restore();
                    }
                }

                canvas.Restore();

                // CapCut white vertical playhead line with rounded cap
                float playX = HeaderWidth + (float)((timeline.PlayheadSeconds - scrollOffsetSec) * pixelsPerSecond);
                if (playX >= HeaderWidth && playX <= w)
                {
                    using var phPaint = new SKPaint { Color = SKColors.White, StrokeWidth = 2f };
                    using var capPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };
                    canvas.DrawLine(playX, 0, playX, h, phPaint);
                    canvas.DrawRoundRect(SKRect.Create(playX - 5, 0, 10, 12), 3, 3, capPaint);
                }
            }

            canvas.Restore();
        }

        private static void DrawTrackGlyph(SKCanvas canvas, TrackKind kind, float x, float y, SKColor color)
        {
            using var p = new SKPaint { Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
            switch (kind)
            {
                case TrackKind.Text:
                    canvas.DrawLine(x, y + 1, x + 10, y + 1, p);
                    canvas.DrawLine(x + 5, y + 1, x + 5, y + 11, p);
                    break;
                case TrackKind.Audio:
                    canvas.DrawCircle(x + 3, y + 9, 2.2f, p);
                    canvas.DrawLine(x + 5, y + 9, x + 5, y + 2, p);
                    canvas.DrawLine(x + 5, y + 2, x + 10, y + 1, p);
                    break;
                case TrackKind.Adjustment:
                    canvas.DrawLine(x, y + 3, x + 10, y + 3, p);
                    canvas.DrawLine(x, y + 9, x + 10, y + 9, p);
                    canvas.DrawCircle(x + 3, y + 3, 1.5f, p);
                    canvas.DrawCircle(x + 7, y + 9, 1.5f, p);
                    break;
                default:
                    canvas.DrawRoundRect(x, y + 1, 11, 9, 2, 2, p);
                    canvas.DrawLine(x + 3, y + 1, x + 3, y + 10, p);
                    break;
            }
        }

        private static void DrawHeaderToggleGlyph(SKCanvas canvas, string kind, float x, float y, SKColor color)
        {
            using var p = new SKPaint { Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = 1.3f, IsAntialias = true };
            switch (kind)
            {
                case "lock":
                    canvas.DrawRoundRect(x, y + 4, 9, 6, 1.5f, 1.5f, p);
                    canvas.DrawArc(SKRect.Create(x + 2, y + 1, 5, 6), 180, 180, false, p);
                    break;
                case "eye":
                    canvas.DrawOval(x + 5, y + 5, 5, 3.2f, p);
                    canvas.DrawCircle(x + 5, y + 5, 1.3f, p);
                    break;
                case "mute":
                    canvas.DrawRect(x + 1, y + 3, 3, 4, p);
                    canvas.DrawLine(x + 4, y + 3, x + 8, y + 1, p);
                    canvas.DrawLine(x + 4, y + 7, x + 8, y + 9, p);
                    canvas.DrawLine(x + 8, y + 1, x + 8, y + 9, p);
                    break;
            }
        }
    }
}
