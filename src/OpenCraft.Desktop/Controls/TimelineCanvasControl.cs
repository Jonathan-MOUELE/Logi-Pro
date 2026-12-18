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
using OpenCraft.Desktop.Services;
using SkiaSharp;

namespace OpenCraft.Desktop.Controls;

public enum TimelineToolMode
{
    Select,
    Razor
}

public sealed record TimelineAssetDropEventArgs(
    StudioDragPayload Payload,
    string? TargetTrackId,
    string? TargetClipId,
    double DropSeconds,
    string TransitionEdge);

public sealed record TimelineExternalDropEventArgs(
    IReadOnlyList<string> Paths,
    string? TargetTrackId,
    double DropSeconds);

/// <summary>
/// Interactive CapCut/DaVinci multi-track NLE timeline canvas rendered with SkiaSharp 3.
/// Supports full OS + in-app Drag & Drop with live ghost previews, cross-track clip dragging,
/// magnetic snap guide lines, edge trim handles, razor preview line, and clip context menu.
/// </summary>
public sealed class TimelineCanvasControl : Control
{
    private const float HeaderWidth = 182f;
    private const float RulerHeight = 26f;
    private const float TrackHeight = 38f;
    private const float TrackGap = 3f;

    private TimelineModel? _timeline;
    private List<MediaAsset> _mediaBin = [];
    private double _scrollOffsetSeconds;
    private float _verticalScrollPx;

    private enum DragKind { None, Scrub, MoveClip, TrimLeft, TrimRight }
    private DragKind _dragKind = DragKind.None;
    private string? _dragClipId;
    private string? _origTrackId;
    private string? _previewTargetTrackId;
    private double _dragStartX;
    private double _origStartSec;
    private double _origDurSec;
    private double? _activeSnapSec;

    // Hover & Razor state
    private string? _hoveredClipId;
    private Point _lastHoverPos;
    private bool _pointerInside;

    // Live Drag & Drop preview state (OS files or in-app assets)
    private sealed record DropPreviewState(
        string Label,
        StudioDragKind Kind,
        int TrackIndex,
        double StartSec,
        double DurationSec,
        string? HighlightClipId,
        string TransitionEdge);

    private DropPreviewState? _dropPreview;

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
    public event EventHandler<(string ClipId, double NewStart, string? TargetTrackId)>? ClipMoved;
    public event EventHandler<(string ClipId, double NewStart, double NewDuration)>? ClipTrimmed;
    public event EventHandler<(string ClipId, double SplitSeconds)>? ClipSplitRequested;
    public event EventHandler? TrackStateToggled;
    public event EventHandler<TimelineAssetDropEventArgs>? AssetDropped;
    public event EventHandler<TimelineExternalDropEventArgs>? ExternalFilesDropped;
    public event EventHandler<(string ClipId, string Action)>? ClipContextActionRequested;

    static TimelineCanvasControl()
    {
        AffectsRender<TimelineCanvasControl>(ZoomLevelProperty, SnapEnabledProperty, ToolModeProperty);
    }

    public TimelineCanvasControl()
    {
        ClipToBounds = true;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnTimelineDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnTimelineDragLeave);
        AddHandler(DragDrop.DropEvent, OnTimelineDrop);
    }

    public void UpdateTimeline(TimelineModel timeline, IReadOnlyList<MediaAsset> mediaBin)
    {
        _timeline = timeline;
        _mediaBin = [.. mediaBin];
        InvalidateVisual();
    }

    private double XToSeconds(double x) => Math.Max(0, _scrollOffsetSeconds + (x - HeaderWidth) / ZoomLevel);
    private double SecondsToX(double sec) => HeaderWidth + (sec - _scrollOffsetSeconds) * ZoomLevel;

    private int YToTrackIndex(double y)
    {
        if (_timeline == null || _timeline.Tracks.Count == 0) return -1;
        int idx = (int)((y - RulerHeight + _verticalScrollPx) / (TrackHeight + TrackGap));
        return Math.Clamp(idx, 0, _timeline.Tracks.Count - 1);
    }

    private (TimelineTrack? Track, TimelineClip? Clip, string Edge) HitTestClip(Point pos)
    {
        if (_timeline == null || pos.X < HeaderWidth || pos.Y <= RulerHeight)
            return (null, null, "in");
        int trackIdx = (int)((pos.Y - RulerHeight + _verticalScrollPx) / (TrackHeight + TrackGap));
        if (trackIdx < 0 || trackIdx >= _timeline.Tracks.Count)
            return (null, null, "in");

        var track = _timeline.Tracks[trackIdx];
        foreach (var clip in track.Clips)
        {
            double x0 = SecondsToX(clip.StartSeconds);
            double x1 = SecondsToX(clip.EndSeconds);
            if (pos.X >= x0 - 4 && pos.X <= x1 + 4)
            {
                string edge = (pos.X - x0) > (x1 - x0) * 0.5 ? "out" : "in";
                return (track, clip, edge);
            }
        }
        return (track, null, "in");
    }

    private double ApplySnap(double candidateSec, string? ignoreClipId, out double? snappedGuide)
    {
        snappedGuide = null;
        if (!SnapEnabled || _timeline == null) return Math.Max(0, candidateSec);

        double thresholdSec = 10.0 / Math.Max(20.0, ZoomLevel);
        double best = candidateSec;
        double minDelta = thresholdSec;
        bool snapped = false;

        if (Math.Abs(candidateSec - _timeline.PlayheadSeconds) < minDelta)
        {
            minDelta = Math.Abs(candidateSec - _timeline.PlayheadSeconds);
            best = _timeline.PlayheadSeconds;
            snapped = true;
        }
        if (Math.Abs(candidateSec) < minDelta)
        {
            minDelta = Math.Abs(candidateSec);
            best = 0;
            snapped = true;
        }

        foreach (var t in _timeline.Tracks)
        {
            foreach (var c in t.Clips)
            {
                if (c.Id == ignoreClipId) continue;
                if (Math.Abs(candidateSec - c.StartSeconds) < minDelta)
                {
                    minDelta = Math.Abs(candidateSec - c.StartSeconds);
                    best = c.StartSeconds;
                    snapped = true;
                }
                if (Math.Abs(candidateSec - c.EndSeconds) < minDelta)
                {
                    minDelta = Math.Abs(candidateSec - c.EndSeconds);
                    best = c.EndSeconds;
                    snapped = true;
                }
            }
        }

        if (snapped) snappedGuide = Math.Max(0, best);
        return Math.Max(0, best);
    }

    private void OnTimelineDragOver(object? sender, DragEventArgs e)
    {
        if (_timeline == null) return;
        var pos = e.GetPosition(this);
        var payload = StudioDragDrop.TryGetPayload(e.DataTransfer);
        bool hasFiles = StudioDragDrop.HasExternalFiles(e.DataTransfer);

        if (payload == null && !hasFiles)
        {
            e.DragEffects = DragDropEffects.None;
            _dropPreview = null;
            InvalidateVisual();
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;

        double rawSec = pos.X > HeaderWidth ? XToSeconds(pos.X) : _timeline.PlayheadSeconds;
        double snappedSec = ApplySnap(rawSec, null, out _activeSnapSec);
        int trackIdx = pos.Y > RulerHeight ? YToTrackIndex(pos.Y) : FindDefaultTrackIndex(payload?.Kind ?? StudioDragKind.Media);
        var (_, hitClip, edge) = HitTestClip(pos);

        if (payload != null)
        {
            bool targetsClip = payload.Kind is StudioDragKind.Transition or StudioDragKind.Lut or StudioDragKind.Effect or StudioDragKind.Motion;
            if (payload.Kind == StudioDragKind.TextPreset)
                trackIdx = FindTrackIndexByKind(TrackKind.Text, trackIdx);
            else if (payload.Kind == StudioDragKind.Media)
            {
                var asset = _mediaBin.FirstOrDefault(m => m.Id == payload.Id);
                if (asset?.Kind == MediaKind.Audio)
                    trackIdx = FindTrackIndexByKind(TrackKind.Audio, trackIdx);
                else if (trackIdx >= 0 && trackIdx < _timeline.Tracks.Count && _timeline.Tracks[trackIdx].Kind != TrackKind.Video)
                    trackIdx = FindTrackIndexByKind(TrackKind.Video, trackIdx);
            }

            double dur = payload.DefaultDurationSeconds;
            if (payload.Kind == StudioDragKind.Media)
            {
                var asset = _mediaBin.FirstOrDefault(m => m.Id == payload.Id);
                if (asset != null) dur = Math.Max(0.5, asset.DurationSeconds);
            }

            string? targetClipId = targetsClip ? (hitClip?.Id ?? _timeline.SelectedClipId) : null;
            _dropPreview = new DropPreviewState(payload.Label, payload.Kind, trackIdx, snappedSec, dur, targetClipId, edge);
        }
        else
        {
            var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
            string label = paths.Count == 1 ? Path.GetFileName(paths[0]) : $"{paths.Count} fichiers";
            if (trackIdx >= 0 && trackIdx < _timeline.Tracks.Count && _timeline.Tracks[trackIdx].Kind == TrackKind.Text)
                trackIdx = FindTrackIndexByKind(TrackKind.Video, trackIdx);
            _dropPreview = new DropPreviewState(label, StudioDragKind.Media, trackIdx, snappedSec, 5.0, null, "in");
        }

        InvalidateVisual();
    }

    private void OnTimelineDragLeave(object? sender, DragEventArgs e)
    {
        _dropPreview = null;
        _activeSnapSec = null;
        InvalidateVisual();
    }

    private void OnTimelineDrop(object? sender, DragEventArgs e)
    {
        var preview = _dropPreview;
        _dropPreview = null;
        _activeSnapSec = null;
        InvalidateVisual();

        if (_timeline == null) return;

        var pos = e.GetPosition(this);
        double dropSec = preview?.StartSec ?? ApplySnap(pos.X > HeaderWidth ? XToSeconds(pos.X) : _timeline.PlayheadSeconds, null, out _);
        int trackIdx = preview?.TrackIndex ?? YToTrackIndex(pos.Y);
        string? trackId = trackIdx >= 0 && trackIdx < _timeline.Tracks.Count ? _timeline.Tracks[trackIdx].Id : null;

        var payload = StudioDragDrop.TryGetPayload(e.DataTransfer);
        if (payload != null)
        {
            var (_, hitClip, edge) = HitTestClip(pos);
            string? clipId = preview?.HighlightClipId ?? hitClip?.Id ?? _timeline.SelectedClipId;
            e.Handled = true;
            AssetDropped?.Invoke(this, new TimelineAssetDropEventArgs(payload, trackId, clipId, dropSec, preview?.TransitionEdge ?? edge));
            return;
        }

        var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
        if (paths.Count > 0)
        {
            e.Handled = true;
            ExternalFilesDropped?.Invoke(this, new TimelineExternalDropEventArgs(paths, trackId, dropSec));
        }
    }

    private int FindDefaultTrackIndex(StudioDragKind kind)
    {
        if (_timeline == null || _timeline.Tracks.Count == 0) return 0;
        var wanted = kind == StudioDragKind.TextPreset ? TrackKind.Text : TrackKind.Video;
        return FindTrackIndexByKind(wanted, 0);
    }

    private int FindTrackIndexByKind(TrackKind kind, int fallback)
    {
        if (_timeline == null || _timeline.Tracks.Count == 0) return 0;
        if (fallback >= 0 && fallback < _timeline.Tracks.Count && _timeline.Tracks[fallback].Kind == kind)
            return fallback;
        int found = _timeline.Tracks.FindIndex(t => t.Kind == kind);
        return found >= 0 ? found : Math.Clamp(fallback, 0, _timeline.Tracks.Count - 1);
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

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerInside = false;
        _hoveredClipId = null;
        Cursor = Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_timeline == null) return;

        var pos = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;

        // Right-click context menu on clips
        if (props.IsRightButtonPressed)
        {
            var (_, hitClip, _) = HitTestClip(pos);
            if (hitClip != null)
            {
                ClipSelected?.Invoke(this, hitClip.Id);
                ShowClipContextMenu(hitClip);
                e.Handled = true;
            }
            return;
        }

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

        var (hitTrack, clip, _) = HitTestClip(pos);
        if (hitTrack != null && clip != null && !hitTrack.Locked)
        {
            ClipSelected?.Invoke(this, clip.Id);

            if (ToolMode == TimelineToolMode.Razor)
            {
                ClipSplitRequested?.Invoke(this, (clip.Id, clickSec));
                return;
            }

            double x0 = SecondsToX(clip.StartSeconds);
            double x1 = SecondsToX(clip.EndSeconds);
            _dragClipId = clip.Id;
            _origTrackId = hitTrack.Id;
            _previewTargetTrackId = hitTrack.Id;
            _dragStartX = pos.X;
            _origStartSec = clip.StartSeconds;
            _origDurSec = clip.DurationSeconds;

            if (Math.Abs(pos.X - x0) <= 8) _dragKind = DragKind.TrimLeft;
            else if (Math.Abs(pos.X - x1) <= 8) _dragKind = DragKind.TrimRight;
            else _dragKind = DragKind.MoveClip;

            e.Pointer.Capture(this);
            return;
        }

        _dragKind = DragKind.Scrub;
        e.Pointer.Capture(this);
        PlayheadScrubbed?.Invoke(this, clickSec);
    }

    private void ShowClipContextMenu(TimelineClip clip)
    {
        var menu = new ContextMenu();
        MenuItem MakeItem(string header, string action)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => ClipContextActionRequested?.Invoke(this, (clip.Id, action));
            return mi;
        }
        menu.Items.Add(MakeItem("Couper à la tête de lecture (Ctrl+B)", "split"));
        menu.Items.Add(MakeItem("Dupliquer le clip (Ctrl+D)", "duplicate"));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeItem("Réinitialiser position & échelle", "reset_transform"));
        menu.Items.Add(MakeItem("Supprimer les transitions", "clear_transitions"));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeItem("Supprimer le clip (Suppr)", "delete"));
        menu.Open(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_timeline == null) return;

        var pos = e.GetPosition(this);
        _lastHoverPos = pos;
        _pointerInside = true;

        if (_dragKind == DragKind.None)
        {
            UpdateHoverState(pos);
            return;
        }

        if (_dragKind == DragKind.Scrub)
        {
            PlayheadScrubbed?.Invoke(this, XToSeconds(pos.X));
            return;
        }

        var clip = _timeline.FindClip(_dragClipId, out var currentTrack);
        if (clip == null || currentTrack == null) return;

        double deltaSec = (pos.X - _dragStartX) / ZoomLevel;
        switch (_dragKind)
        {
            case DragKind.MoveClip:
                clip.StartSeconds = ApplySnap(_origStartSec + deltaSec, clip.Id, out _activeSnapSec);
                if (pos.Y > RulerHeight)
                {
                    int hoverTi = YToTrackIndex(pos.Y);
                    if (hoverTi >= 0 && hoverTi < _timeline.Tracks.Count)
                    {
                        var candidateTrack = _timeline.Tracks[hoverTi];
                        if (!candidateTrack.Locked && candidateTrack.Kind == currentTrack.Kind)
                            _previewTargetTrackId = candidateTrack.Id;
                    }
                }
                InvalidateVisual();
                break;

            case DragKind.TrimLeft:
            {
                double rawStart = Math.Clamp(_origStartSec + deltaSec, 0, _origStartSec + _origDurSec - 0.2);
                double snapped = ApplySnap(rawStart, clip.Id, out _activeSnapSec);
                double endSec = _origStartSec + _origDurSec;
                clip.StartSeconds = Math.Clamp(snapped, 0, endSec - 0.2);
                clip.DurationSeconds = Math.Max(0.2, endSec - clip.StartSeconds);
                InvalidateVisual();
                break;
            }

            case DragKind.TrimRight:
            {
                double rawEnd = Math.Max(_origStartSec + 0.2, _origStartSec + _origDurSec + deltaSec);
                double snappedEnd = ApplySnap(rawEnd, clip.Id, out _activeSnapSec);
                clip.DurationSeconds = Math.Max(0.2, snappedEnd - clip.StartSeconds);
                InvalidateVisual();
                break;
            }
        }
    }

    private void UpdateHoverState(Point pos)
    {
        if (pos.X >= HeaderWidth && pos.Y <= RulerHeight)
        {
            Cursor = new Cursor(StandardCursorType.SizeWestEast);
            if (_hoveredClipId != null) { _hoveredClipId = null; InvalidateVisual(); }
            return;
        }

        var (_, clip, _) = HitTestClip(pos);
        string? newHover = clip?.Id;
        bool changed = newHover != _hoveredClipId || ToolMode == TimelineToolMode.Razor;
        _hoveredClipId = newHover;

        if (clip != null)
        {
            if (ToolMode == TimelineToolMode.Razor)
                Cursor = new Cursor(StandardCursorType.Cross);
            else
            {
                double x0 = SecondsToX(clip.StartSeconds);
                double x1 = SecondsToX(clip.EndSeconds);
                Cursor = (Math.Abs(pos.X - x0) <= 8 || Math.Abs(pos.X - x1) <= 8)
                    ? new Cursor(StandardCursorType.SizeWestEast)
                    : new Cursor(StandardCursorType.Hand);
            }
        }
        else
        {
            Cursor = Cursor.Default;
        }

        if (changed) InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragKind == DragKind.None) return;

        var kind = _dragKind;
        string? clipId = _dragClipId;
        string? targetTrackId = _previewTargetTrackId;
        _dragKind = DragKind.None;
        _dragClipId = null;
        _previewTargetTrackId = null;
        _activeSnapSec = null;
        e.Pointer.Capture(null);
        InvalidateVisual();

        if (_timeline == null || string.IsNullOrEmpty(clipId)) return;
        var clip = _timeline.FindClip(clipId, out _);
        if (clip == null) return;

        if (kind == DragKind.MoveClip)
        {
            double targetStart = clip.StartSeconds;
            clip.StartSeconds = _origStartSec;
            ClipMoved?.Invoke(this, (clipId, targetStart, targetTrackId));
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
            _verticalScrollPx,
            _hoveredClipId,
            _activeSnapSec,
            _dropPreview,
            _dragKind == DragKind.MoveClip ? _dragClipId : null,
            _previewTargetTrackId,
            ToolMode == TimelineToolMode.Razor && _pointerInside ? _lastHoverPos : null));
    }

    private sealed class TimelineDrawOp(
        Rect bounds,
        TimelineModel? timeline,
        List<MediaAsset> mediaBin,
        double pixelsPerSecond,
        double scrollOffsetSec,
        float verticalScrollPx,
        string? hoveredClipId,
        double? snapGuideSec,
        DropPreviewState? dropPreview,
        string? draggingClipId,
        string? dragTargetTrackId,
        Point? razorHoverPos) : ICustomDrawOperation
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

            using var bgPaint = new SKPaint { Color = new SKColor(18, 19, 24) };
            canvas.DrawRect(0, 0, w, h, bgPaint);

            using var rulerBg = new SKPaint { Color = new SKColor(22, 24, 30) };
            canvas.DrawRect(0, 0, w, RulerHeight, rulerBg);

            using var tickPaint = new SKPaint { Color = new SKColor(68, 74, 88), StrokeWidth = 1f };
            using var minorTick = new SKPaint { Color = new SKColor(40, 44, 54), StrokeWidth = 1f };
            using var rulerFont = new SKFont(SKTypeface.Default, 10f);
            using var rulerTxt = new SKPaint { Color = new SKColor(145, 152, 168), IsAntialias = true };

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
                string tc = RationalTime.FormatSecondsAsTimecode(s, fps)[3..];
                canvas.DrawText(tc, x + 4, 15, rulerFont, rulerTxt);
            }

            using var headerBg = new SKPaint { Color = new SKColor(23, 25, 31) };
            canvas.DrawRect(0, RulerHeight, HeaderWidth, h - RulerHeight, headerBg);
            using var divPaint = new SKPaint { Color = new SKColor(38, 42, 52), StrokeWidth = 1f };
            canvas.DrawLine(HeaderWidth, 0, HeaderWidth, h, divPaint);
            canvas.DrawLine(0, RulerHeight, w, RulerHeight, divPaint);

            if (timeline != null)
            {
                var mediaMap = mediaBin.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
                using var trackFont = new SKFont(SKTypeface.Default, 11.5f);
                using var clipFont = new SKFont(SKTypeface.Default, 11f);
                using var smallFont = new SKFont(SKTypeface.Default, 9.5f);
                using var whiteTxt = new SKPaint { Color = new SKColor(236, 240, 246), IsAntialias = true };

                canvas.Save();
                canvas.ClipRect(SKRect.Create(0, RulerHeight, w, Math.Max(1f, h - RulerHeight)));

                TimelineClip? crossTrackGhostClip = null;

                for (int ti = 0; ti < timeline.Tracks.Count; ti++)
                {
                    var track = timeline.Tracks[ti];
                    float ty = RulerHeight + ti * (TrackHeight + TrackGap) - verticalScrollPx;
                    if (ty + TrackHeight < RulerHeight) continue;
                    if (ty > h) break;

                    bool isDropLane = (dropPreview != null && dropPreview.HighlightClipId == null && dropPreview.TrackIndex == ti)
                                      || (dragTargetTrackId != null && dragTargetTrackId == track.Id && draggingClipId != null);

                    using var lanePaint = new SKPaint
                    {
                        Color = isDropLane
                            ? new SKColor(14, 44, 54)
                            : (ti % 2 == 0 ? new SKColor(20, 21, 26) : new SKColor(23, 25, 31))
                    };
                    canvas.DrawRect(HeaderWidth, ty, w - HeaderWidth, TrackHeight, lanePaint);

                    SKColor kindColor = track.Kind switch
                    {
                        TrackKind.Audio => new SKColor(16, 185, 129),
                        TrackKind.Text => new SKColor(244, 114, 182),
                        TrackKind.Adjustment => new SKColor(245, 158, 11),
                        _ => new SKColor(0, 198, 215)
                    };
                    DrawTrackGlyph(canvas, track.Kind, 12, ty + 13, kindColor);

                    canvas.Save();
                    canvas.ClipRect(SKRect.Create(28, ty, 82, TrackHeight));
                    canvas.DrawText(track.Name, 30, ty + 23, trackFont, whiteTxt);
                    canvas.Restore();

                    DrawHeaderToggleGlyph(canvas, "lock", 118, ty + 14, track.Locked ? new SKColor(0, 198, 215) : new SKColor(110, 116, 130));
                    DrawHeaderToggleGlyph(canvas, "eye", 138, ty + 14, track.Visible ? new SKColor(180, 186, 200) : new SKColor(75, 80, 92));
                    DrawHeaderToggleGlyph(canvas, "mute", 158, ty + 14, track.Muted ? new SKColor(239, 68, 68) : new SKColor(150, 156, 170));

                    foreach (var clip in track.Clips)
                    {
                        bool movingToOtherTrack = clip.Id == draggingClipId && dragTargetTrackId != null && dragTargetTrackId != track.Id;
                        if (movingToOtherTrack)
                        {
                            crossTrackGhostClip = clip;
                            continue;
                        }
                        DrawClipBlock(canvas, clip, track.Kind, ty, w, mediaMap, clipFont, smallFont, whiteTxt);
                    }
                }

                // Draw cross-track dragged clip on its new target track
                if (crossTrackGhostClip != null && dragTargetTrackId != null)
                {
                    int targetIdx = timeline.Tracks.FindIndex(t => t.Id == dragTargetTrackId);
                    if (targetIdx >= 0)
                    {
                        float ty = RulerHeight + targetIdx * (TrackHeight + TrackGap) - verticalScrollPx;
                        DrawClipBlock(canvas, crossTrackGhostClip, timeline.Tracks[targetIdx].Kind, ty, w, mediaMap, clipFont, smallFont, whiteTxt, isCrossTrackGhost: true);
                    }
                }

                // Draw live in-app / OS drag-and-drop ghost clip rectangle
                if (dropPreview != null && dropPreview.HighlightClipId == null && dropPreview.TrackIndex >= 0 && dropPreview.TrackIndex < timeline.Tracks.Count)
                {
                    float ty = RulerHeight + dropPreview.TrackIndex * (TrackHeight + TrackGap) - verticalScrollPx;
                    float gx0 = Math.Max(HeaderWidth, HeaderWidth + (float)((dropPreview.StartSec - scrollOffsetSec) * pixelsPerSecond));
                    float gw = Math.Max(46f, (float)(dropPreview.DurationSec * pixelsPerSecond));
                    var ghostRect = SKRect.Create(gx0, ty + 3, Math.Min(gw, w - gx0 - 4), TrackHeight - 6);

                    SKColor ghostFill = dropPreview.Kind == StudioDragKind.TextPreset
                        ? new SKColor(236, 72, 153, 120)
                        : new SKColor(0, 198, 215, 110);
                    SKColor ghostStroke = dropPreview.Kind == StudioDragKind.TextPreset
                        ? new SKColor(244, 114, 182)
                        : new SKColor(0, 232, 248);

                    using var gf = new SKPaint { Color = ghostFill, IsAntialias = true };
                    using var gs = new SKPaint { Color = ghostStroke, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, IsAntialias = true, PathEffect = SKPathEffect.CreateDash([6f, 4f], 0) };
                    canvas.DrawRoundRect(ghostRect, 6, 6, gf);
                    canvas.DrawRoundRect(ghostRect, 6, 6, gs);

                    string dropTc = RationalTime.FormatSecondsAsTimecode(dropPreview.StartSec, fps)[3..];
                    canvas.Save();
                    canvas.ClipRect(ghostRect);
                    canvas.DrawText($"+ {dropPreview.Label} ({dropTc})", gx0 + 7, ty + 22, clipFont, whiteTxt);
                    canvas.Restore();
                }

                // Empty timeline subtle drop hint
                if (timeline.Tracks.All(t => t.Clips.Count == 0) && dropPreview == null)
                {
                    using var hintFont = new SKFont(SKTypeface.Default, 11.5f);
                    using var hintPaint = new SKPaint { Color = new SKColor(96, 106, 124), IsAntialias = true };
                    canvas.DrawText("Glissez-déposez vos vidéos, photos, musiques, titres ou effets directement sur ces pistes", HeaderWidth + 24, RulerHeight + 92, hintFont, hintPaint);
                }

                canvas.Restore();

                // Magnetic snap vertical guide line
                if (snapGuideSec.HasValue)
                {
                    float sx = HeaderWidth + (float)((snapGuideSec.Value - scrollOffsetSec) * pixelsPerSecond);
                    if (sx >= HeaderWidth && sx <= w)
                    {
                        using var snapPaint = new SKPaint
                        {
                            Color = new SKColor(0, 232, 248, 220),
                            StrokeWidth = 1.6f,
                            PathEffect = SKPathEffect.CreateDash([4f, 3f], 0)
                        };
                        canvas.DrawLine(sx, RulerHeight, sx, h, snapPaint);
                    }
                }

                // Razor hover cut preview line
                if (razorHoverPos is { } rp && rp.X >= HeaderWidth && rp.Y > RulerHeight)
                {
                    using var razorPaint = new SKPaint { Color = new SKColor(244, 63, 94, 210), StrokeWidth = 1.5f, PathEffect = SKPathEffect.CreateDash([4f, 3f], 0) };
                    canvas.DrawLine((float)rp.X, RulerHeight, (float)rp.X, h, razorPaint);
                }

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

        private void DrawClipBlock(
            SKCanvas canvas,
            TimelineClip clip,
            TrackKind trackKind,
            float ty,
            float w,
            Dictionary<string, MediaAsset> mediaMap,
            SKFont clipFont,
            SKFont smallFont,
            SKPaint whiteTxt,
            bool isCrossTrackGhost = false)
        {
            float cx0 = HeaderWidth + (float)((clip.StartSeconds - scrollOffsetSec) * pixelsPerSecond);
            float cw = (float)(clip.DurationSeconds * pixelsPerSecond);
            if (cx0 + cw < HeaderWidth || cx0 > w) return;

            float drawX = Math.Max(HeaderWidth, cx0);
            float drawW = Math.Max(10f, (cx0 + cw) - drawX);
            var clipRect = SKRect.Create(drawX, ty + 3, drawW, TrackHeight - 6);

            SKColor baseCol = trackKind switch
            {
                TrackKind.Text => new SKColor(156, 56, 104),
                TrackKind.Audio => new SKColor(15, 112, 82),
                TrackKind.Adjustment => new SKColor(172, 108, 26),
                _ => SKColor.TryParse(clip.ColorHex, out var parsed) ? parsed.WithAlpha(220) : new SKColor(32, 92, 158)
            };
            if (isCrossTrackGhost) baseCol = baseCol.WithAlpha(180);

            using (var fillPaint = new SKPaint { IsAntialias = true })
            {
                fillPaint.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(drawX, ty + 3),
                    new SKPoint(drawX, ty + TrackHeight - 3),
                    [baseCol, new SKColor((byte)(baseCol.Red * 0.72), (byte)(baseCol.Green * 0.72), (byte)(baseCol.Blue * 0.72), baseCol.Alpha)],
                    SKShaderTileMode.Clamp);
                canvas.DrawRoundRect(clipRect, 5, 5, fillPaint);
            }

            // Top header bar strip on clip
            using var topStrip = new SKPaint { Color = new SKColor(0, 0, 0, 65) };
            canvas.DrawRoundRect(SKRect.Create(drawX, ty + 3, drawW, 16), 4, 4, topStrip);

            if (mediaMap.TryGetValue(clip.AssetId, out var asset) && asset.AudioPeaks.Length > 0 && drawW > 30)
            {
                using var wavePaint = new SKPaint { Color = new SKColor(255, 255, 255, 90), StrokeWidth = 2f };
                int bars = Math.Min(asset.AudioPeaks.Length, (int)(drawW / 5));
                for (int bi = 0; bi < bars; bi++)
                {
                    float px = drawX + 6 + bi * ((drawW - 12) / Math.Max(1, bars));
                    float amp = asset.AudioPeaks[bi % asset.AudioPeaks.Length] * 13f;
                    canvas.DrawLine(px, ty + TrackHeight - 7, px, ty + TrackHeight - 7 - amp, wavePaint);
                }
            }

            // Transition In / Out badges
            if (clip.TransitionIn.Type != TransitionType.None)
            {
                using var trPaint = new SKPaint { Color = new SKColor(0, 212, 230, 220), IsAntialias = true };
                canvas.DrawRoundRect(SKRect.Create(drawX + 2, ty + 21, 9, 12), 2, 2, trPaint);
            }
            if (clip.TransitionOut.Type != TransitionType.None && drawW > 22)
            {
                using var trPaint = new SKPaint { Color = new SKColor(0, 212, 230, 220), IsAntialias = true };
                canvas.DrawRoundRect(SKRect.Create(drawX + drawW - 11, ty + 21, 9, 12), 2, 2, trPaint);
            }

            bool selected = clip.Id == timeline?.SelectedClipId;
            bool hovered = clip.Id == hoveredClipId;
            bool isDropTarget = dropPreview != null && dropPreview.HighlightClipId == clip.Id;

            using var borderPaint = new SKPaint
            {
                Color = isDropTarget ? new SKColor(0, 240, 255)
                    : selected ? new SKColor(0, 216, 232)
                    : hovered ? new SKColor(255, 255, 255, 130)
                    : new SKColor(255, 255, 255, 48),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = isDropTarget ? 2.6f : selected ? 2.2f : hovered ? 1.5f : 1f,
                IsAntialias = true
            };
            canvas.DrawRoundRect(clipRect, 5, 5, borderPaint);

            // Visible trim handles on selected or hovered clip
            if ((selected || hovered) && drawW >= 26)
            {
                using var handlePaint = new SKPaint { Color = selected ? new SKColor(0, 228, 245) : new SKColor(235, 240, 248, 190), IsAntialias = true };
                canvas.DrawRoundRect(SKRect.Create(drawX + 1.5f, ty + 11, 3.5f, TrackHeight - 22), 2, 2, handlePaint);
                canvas.DrawRoundRect(SKRect.Create(drawX + drawW - 5f, ty + 11, 3.5f, TrackHeight - 22), 2, 2, handlePaint);
            }

            // Transition / Effect / LUT live drop overlay on target clip
            if (isDropTarget && dropPreview != null)
            {
                if (dropPreview.Kind == StudioDragKind.Transition)
                {
                    float edgeX = dropPreview.TransitionEdge == "out" ? drawX + drawW - 14 : drawX + 2;
                    using var glow = new SKPaint { Color = new SKColor(0, 238, 255, 235), IsAntialias = true };
                    canvas.DrawRoundRect(SKRect.Create(edgeX, ty + 3, 12, TrackHeight - 6), 4, 4, glow);
                }
                else
                {
                    using var overlay = new SKPaint { Color = new SKColor(0, 198, 215, 75), IsAntialias = true };
                    canvas.DrawRoundRect(clipRect, 5, 5, overlay);
                }
            }

            canvas.Save();
            canvas.ClipRect(clipRect);
            string fxTag = clip.Effects.Count > 0 ? $" • {clip.Effects.Count} FX" : "";
            string lutTag = !string.IsNullOrWhiteSpace(clip.ColorGrade.LutId) ? " • LUT" : "";
            string speedTag = Math.Abs(clip.Speed - 1.0) > 0.02 ? $" • {clip.Speed:F1}x" : "";
            canvas.DrawText($"{clip.Name}{fxTag}{lutTag}{speedTag}", drawX + 8, ty + 15, clipFont, whiteTxt);

            if (isDropTarget && dropPreview != null)
            {
                using var dropTag = new SKPaint { Color = new SKColor(220, 252, 255), IsAntialias = true };
                string verb = dropPreview.Kind == StudioDragKind.Transition
                    ? (dropPreview.TransitionEdge == "out" ? "Sortie: " : "Entrée: ")
                    : "+ ";
                canvas.DrawText($"{verb}{dropPreview.Label}", drawX + 8, ty + 29, smallFont, dropTag);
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
