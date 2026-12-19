using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Time;
using OpenCraft.Core.Timeline;
using OpenCraft.Desktop.Services;
using OpenCraft.Rendering.Media;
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
/// Interactive DaVinci Resolve × CapCut multi-track NLE timeline canvas rendered with SkiaSharp 3.
/// Features: 60fps in-app & OS Drag & Drop with live ghost previews, video clip filmstrip thumbnails,
/// DaVinci colored markers, keyframe diamonds, cross-track clip drag, magnetic snap guide lines,
/// razor preview line, trim handles, and full right-click context menu.
/// </summary>
public sealed class TimelineCanvasControl : Control
{
    private const float HeaderWidth = 186f;
    private const float RulerHeight = 26f;
    private const float TrackHeight = 36f;
    private const float TrackGap = 3f;

    private TimelineModel? _rawTimeline;
    private TimelineModel? _timeline;
    private List<MediaAsset> _mediaBin = [];
    private double _scrollOffsetSeconds;
    private float _verticalScrollPx;

    private readonly ConcurrentDictionary<string, SKImage?> _filmstripCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _filmstripPending = new(StringComparer.OrdinalIgnoreCase);

    private int _lastTrackCount;

    private enum DragKind { None, Scrub, MoveClip, TrimLeft, TrimRight, VScroll }
    private DragKind _dragKind = DragKind.None;
    private double _vScrollDragStartY;
    private float _vScrollDragStartOffset;
    private string? _dragClipId;
    private string? _previewTargetTrackId;
    private double _dragStartX;
    private double _origStartSec;
    private double _origDurSec;
    private double? _activeSnapSec;

    private string? _hoveredClipId;
    private Point _lastHoverPos;
    private bool _pointerInside;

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

    public static readonly StyledProperty<bool> IsSimpleModeProperty =
        AvaloniaProperty.Register<TimelineCanvasControl, bool>(nameof(IsSimpleMode), true);

    public bool IsSimpleMode
    {
        get => GetValue(IsSimpleModeProperty);
        set => SetValue(IsSimpleModeProperty, value);
    }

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
    public event EventHandler<(string? TrackId, string Action)>? TrackActionRequested;

    static TimelineCanvasControl()
    {
        AffectsRender<TimelineCanvasControl>(ZoomLevelProperty, SnapEnabledProperty, ToolModeProperty, IsSimpleModeProperty);
        IsSimpleModeProperty.Changed.AddClassHandler<TimelineCanvasControl>((ctrl, _) =>
        {
            ctrl.RebuildProjectedTimeline();
            ctrl.ClampVerticalScroll();
            ctrl.InvalidateVisual();
        });
    }

    public TimelineCanvasControl()
    {
        ClipToBounds = true;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnNativeDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnNativeDragLeave);
        AddHandler(DragDrop.DropEvent, OnNativeDrop);
        StudioThemeService.ThemeChanged += (_, _) => Dispatcher.UIThread.Post(InvalidateVisual);
    }

    public void UpdateTimeline(TimelineModel timeline, IReadOnlyList<MediaAsset> mediaBin)
    {
        bool addedTrack = _lastTrackCount > 0 && timeline.Tracks.Count > _lastTrackCount;
        _rawTimeline = timeline;
        RebuildProjectedTimeline();
        _mediaBin = [.. mediaBin];
        _lastTrackCount = timeline.Tracks.Count;

        if (addedTrack)
            ScrollToBottom();
        else
            ClampVerticalScroll();

        EnsureFilmstripThumbnails();
        InvalidateVisual();
    }

    /// <summary>Zero-allocation playhead update at 60fps during active playback (skips track rebuild & thumbnail scan).</summary>
    public void UpdatePlayheadOnly(double playheadSeconds)
    {
        if (_rawTimeline != null) _rawTimeline.PlayheadSeconds = playheadSeconds;
        if (_timeline != null) _timeline.PlayheadSeconds = playheadSeconds;
        InvalidateVisual();
    }

    private void RebuildProjectedTimeline()
    {
        if (_rawTimeline == null) { _timeline = null; return; }
        if (!IsSimpleMode)
        {
            _timeline = _rawTimeline;
            return;
        }

        // Mode Simple CapCut: display primary T1 + V1 + A1 plus any track that already contains clips
        var picked = new List<TimelineTrack>(4);
        var seenKind = new HashSet<TrackKind>();
        foreach (var tr in _rawTimeline.Tracks)
        {
            bool isPrimaryEssential = (tr.Kind is TrackKind.Text or TrackKind.Video or TrackKind.Audio) && seenKind.Add(tr.Kind);
            if (isPrimaryEssential || tr.Clips.Count > 0)
                picked.Add(tr);
        }
        if (picked.Count == 0) picked.AddRange(_rawTimeline.Tracks);

        _timeline = new TimelineModel
        {
            Width = _rawTimeline.Width,
            Height = _rawTimeline.Height,
            Fps = _rawTimeline.Fps,
            AspectRatio = _rawTimeline.AspectRatio,
            PlayheadSeconds = _rawTimeline.PlayheadSeconds,
            SelectedClipId = _rawTimeline.SelectedClipId,
            Tracks = picked,
            Markers = _rawTimeline.Markers
        };
    }

    public void ScrollToBottom()
    {
        if (_timeline == null) return;
        float contentH = _timeline.Tracks.Count * (TrackHeight + TrackGap);
        float viewH = Math.Max(1f, (float)Bounds.Height - RulerHeight);
        _verticalScrollPx = Math.Max(0f, contentH - viewH + 14f);
        InvalidateVisual();
    }

    private void ClampVerticalScroll()
    {
        if (_timeline == null) { _verticalScrollPx = 0f; return; }
        float contentH = _timeline.Tracks.Count * (TrackHeight + TrackGap);
        float viewH = Math.Max(1f, (float)Bounds.Height - RulerHeight);
        float maxScroll = Math.Max(0f, contentH - viewH + 14f);
        _verticalScrollPx = Math.Clamp(_verticalScrollPx, 0f, maxScroll);
    }

    private void EnsureFilmstripThumbnails()
    {
        foreach (var asset in _mediaBin)
        {
            if (asset.Kind == MediaKind.Audio) continue;
            if (_filmstripCache.ContainsKey(asset.Id) || !_filmstripPending.TryAdd(asset.Id, 1)) continue;
            var copy = asset;
            _ = Task.Run(() =>
            {
                try
                {
                    byte[] png = ThumbnailPreviewGenerator.RenderMediaThumbnailPng(copy);
                    var img = SKImage.FromEncodedData(png);
                    _filmstripCache[copy.Id] = img;
                    Dispatcher.UIThread.Post(InvalidateVisual, DispatcherPriority.Background);
                }
                catch
                {
                    _filmstripCache[copy.Id] = null;
                }
                finally
                {
                    _filmstripPending.TryRemove(copy.Id, out _);
                }
            });
        }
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
        foreach (var m in _timeline.Markers)
        {
            if (Math.Abs(candidateSec - m.TimeSeconds) < minDelta)
            {
                minDelta = Math.Abs(candidateSec - m.TimeSeconds);
                best = m.TimeSeconds;
                snapped = true;
            }
        }
        foreach (var t in _timeline.Tracks)
        {
            foreach (var c in t.Clips)
            {
                if (c.Id == ignoreClipId) continue;
                if (Math.Abs(candidateSec - c.StartSeconds) < minDelta) { minDelta = Math.Abs(candidateSec - c.StartSeconds); best = c.StartSeconds; snapped = true; }
                if (Math.Abs(candidateSec - c.EndSeconds) < minDelta) { minDelta = Math.Abs(candidateSec - c.EndSeconds); best = c.EndSeconds; snapped = true; }
            }
        }

        if (snapped) snappedGuide = Math.Max(0, best);
        return Math.Max(0, best);
    }

    // --- 60fps In-App Drag Target API (called directly by MainWindow) ---
    public void UpdateInAppDrag(Point localPos, StudioDragPayload payload)
    {
        if (_timeline == null) return;
        double rawSec = localPos.X > HeaderWidth ? XToSeconds(localPos.X) : _timeline.PlayheadSeconds;
        double snappedSec = ApplySnap(rawSec, null, out _activeSnapSec);
        int trackIdx = localPos.Y > RulerHeight ? YToTrackIndex(localPos.Y) : FindDefaultTrackIndex(payload.Kind);
        var (_, hitClip, edge) = HitTestClip(localPos);

        bool targetsClip = payload.Kind is StudioDragKind.Transition or StudioDragKind.Lut or StudioDragKind.Effect or StudioDragKind.Motion;
        if (payload.Kind is StudioDragKind.TextPreset or StudioDragKind.Sticker)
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
        if (payload.Kind == StudioDragKind.Transition && hitClip == null)
        {
            // CapCut-style seam snapping: find nearest video clip edge on the hovered or main video track
            var vTrack = (trackIdx >= 0 && trackIdx < _timeline.Tracks.Count && _timeline.Tracks[trackIdx].Kind == TrackKind.Video)
                ? _timeline.Tracks[trackIdx]
                : _timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Video && t.Clips.Count > 0);
            if (vTrack != null && vTrack.Clips.Count > 0)
            {
                TimelineClip? bestClip = null;
                string bestEdge = "in";
                double bestDist = double.MaxValue;
                foreach (var c in vTrack.Clips)
                {
                    double dIn = Math.Abs(rawSec - c.StartSeconds);
                    double dOut = Math.Abs(rawSec - c.EndSeconds);
                    if (dIn < bestDist) { bestDist = dIn; bestClip = c; bestEdge = "in"; }
                    if (dOut < bestDist) { bestDist = dOut; bestClip = c; bestEdge = "out"; }
                }
                if (bestClip != null)
                {
                    targetClipId = bestClip.Id;
                    edge = bestEdge;
                    snappedSec = bestEdge == "in" ? bestClip.StartSeconds : bestClip.EndSeconds;
                    _activeSnapSec = snappedSec;
                }
            }
        }
        _dropPreview = new DropPreviewState(payload.Label, payload.Kind, trackIdx, snappedSec, dur, targetClipId, edge);
        InvalidateVisual();
    }

    public void CommitInAppDrag(Point localPos, StudioDragPayload payload)
    {
        if (_timeline == null) { ClearDragPreview(); return; }
        UpdateInAppDrag(localPos, payload);
        var preview = _dropPreview;
        ClearDragPreview();

        double dropSec = preview?.StartSec ?? _timeline.PlayheadSeconds;
        int trackIdx = preview?.TrackIndex ?? FindDefaultTrackIndex(payload.Kind);
        string? trackId = trackIdx >= 0 && trackIdx < _timeline.Tracks.Count ? _timeline.Tracks[trackIdx].Id : null;
        var (_, hitClip, edge) = HitTestClip(localPos);
        string? clipId = preview?.HighlightClipId ?? hitClip?.Id ?? _timeline.SelectedClipId;

        AssetDropped?.Invoke(this, new TimelineAssetDropEventArgs(payload, trackId, clipId, dropSec, preview?.TransitionEdge ?? edge));
    }

    // --- Bulletproof External OS Explorer File Drop API ---
    public void HandleExternalDragOver(Point localPos, IReadOnlyList<string> paths)
    {
        if (_timeline == null || paths.Count == 0) return;
        double rawSec = localPos.X > HeaderWidth ? XToSeconds(localPos.X) : _timeline.PlayheadSeconds;
        double snappedSec = ApplySnap(rawSec, null, out _activeSnapSec);
        int trackIdx = localPos.Y > RulerHeight ? YToTrackIndex(localPos.Y) : FindTrackIndexByKind(TrackKind.Video, 0);
        if (trackIdx >= 0 && trackIdx < _timeline.Tracks.Count && _timeline.Tracks[trackIdx].Kind == TrackKind.Text)
            trackIdx = FindTrackIndexByKind(TrackKind.Video, trackIdx);

        string label = paths.Count == 1 ? Path.GetFileName(paths[0]) : $"{paths.Count} fichiers";
        _dropPreview = new DropPreviewState(label, StudioDragKind.Media, trackIdx, snappedSec, 5.0, null, "in");
        InvalidateVisual();
    }

    public void HandleExternalDrop(Point localPos, IReadOnlyList<string> paths)
    {
        HandleExternalDragOver(localPos, paths);
        var preview = _dropPreview;
        ClearDragPreview();

        if (_timeline == null || paths.Count == 0) return;
        double dropSec = preview?.StartSec ?? _timeline.PlayheadSeconds;
        int trackIdx = preview?.TrackIndex ?? FindTrackIndexByKind(TrackKind.Video, 0);
        string? trackId = trackIdx >= 0 && trackIdx < _timeline.Tracks.Count ? _timeline.Tracks[trackIdx].Id : null;
        ExternalFilesDropped?.Invoke(this, new TimelineExternalDropEventArgs(paths, trackId, dropSec));
    }

    public void ClearDragPreview()
    {
        if (_dropPreview == null && _activeSnapSec == null) return;
        _dropPreview = null;
        _activeSnapSec = null;
        InvalidateVisual();
    }

    private void OnNativeDragOver(object? sender, DragEventArgs e)
    {
        if (!StudioDragDrop.HasExternalFiles(e.DataTransfer)) return;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
        HandleExternalDragOver(e.GetPosition(this), StudioDragDrop.ExtractLocalPaths(e.DataTransfer));
    }

    private void OnNativeDragLeave(object? sender, DragEventArgs e) => ClearDragPreview();

    private void OnNativeDrop(object? sender, DragEventArgs e)
    {
        var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
        if (paths.Count == 0) { ClearDragPreview(); return; }
        e.Handled = true;
        HandleExternalDrop(e.GetPosition(this), paths);
    }

    private int FindDefaultTrackIndex(StudioDragKind kind)
    {
        if (_timeline == null || _timeline.Tracks.Count == 0) return 0;
        var wanted = kind is StudioDragKind.TextPreset or StudioDragKind.Sticker ? TrackKind.Text : TrackKind.Video;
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
        if (_timeline == null || StudioDragDrop.IsInAppDragging) return;

        var pos = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;

        if (props.IsRightButtonPressed)
        {
            if (pos.X < HeaderWidth && pos.Y > RulerHeight)
            {
                int ti = (int)((pos.Y - RulerHeight + _verticalScrollPx) / (TrackHeight + TrackGap));
                var hitTr = ti >= 0 && ti < _timeline.Tracks.Count ? _timeline.Tracks[ti] : null;
                ShowTrackContextMenu(hitTr);
                e.Handled = true;
                return;
            }
            var (_, hitClip, _) = HitTestClip(pos);
            if (hitClip != null)
            {
                ClipSelected?.Invoke(this, hitClip.Id);
                ShowClipContextMenu(hitClip);
                e.Handled = true;
            }
            return;
        }

        // Interactive vertical scrollbar drag on right edge
        float contentH = _timeline.Tracks.Count * (TrackHeight + TrackGap);
        float viewH = Math.Max(1f, (float)Bounds.Height - RulerHeight);
        if (contentH > viewH + 2f && pos.X >= Bounds.Width - 14 && pos.Y > RulerHeight)
        {
            _dragKind = DragKind.VScroll;
            _vScrollDragStartY = pos.Y;
            _vScrollDragStartOffset = _verticalScrollPx;
            e.Pointer.Capture(this);
            return;
        }

        // Track header interactive buttons (Lock / Visible / Mute)
        if (pos.X < HeaderWidth && pos.Y > RulerHeight)
        {
            int ti = (int)((pos.Y - RulerHeight + _verticalScrollPx) / (TrackHeight + TrackGap));
            if (ti >= 0 && ti < _timeline.Tracks.Count)
            {
                var tr = _timeline.Tracks[ti];
                if (pos.X >= 118 && pos.X < 138) tr.Locked = !tr.Locked;
                else if (pos.X >= 138 && pos.X < 158) tr.Visible = !tr.Visible;
                else if (pos.X >= 158 && pos.X < 180) tr.Muted = !tr.Muted;
                TrackStateToggled?.Invoke(this, EventArgs.Empty);
                InvalidateVisual();
            }
            return;
        }

        if (pos.X < HeaderWidth) return;

        double clickSec = XToSeconds(pos.X);

        // Ruler click: jump to clicked marker or scrub playhead
        if (pos.Y <= RulerHeight)
        {
            foreach (var marker in _timeline.Markers)
            {
                double mx = SecondsToX(marker.TimeSeconds);
                if (Math.Abs(pos.X - mx) <= 8)
                {
                    PlayheadScrubbed?.Invoke(this, marker.TimeSeconds);
                    return;
                }
            }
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
        menu.Items.Add(MakeItem("Insérer un arrêt sur image (Freeze)", "freeze"));
        menu.Items.Add(MakeItem(clip.Reversed ? "Rétablir lecture normale" : "Inverser la lecture (Reverse)", "reverse"));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeItem("Poser un marqueur ici (M)", "marker"));
        menu.Items.Add(MakeItem("Réinitialiser position & échelle", "reset_transform"));
        menu.Items.Add(MakeItem("Effacer les transitions", "clear_transitions"));
        menu.Items.Add(new Separator());
        menu.Items.Add(MakeItem("Suppression propagée — Ripple (Shift+Suppr)", "ripple_delete"));
        menu.Items.Add(MakeItem("Supprimer le clip (Suppr)", "delete"));
        menu.Open(this);
    }

    private void ShowTrackContextMenu(TimelineTrack? track)
    {
        var menu = new ContextMenu();
        MenuItem MakeItem(string header, string action)
        {
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => TrackActionRequested?.Invoke(this, (track?.Id, action));
            return mi;
        }
        menu.Items.Add(MakeItem("+ Ajouter une piste Vidéo", "add_video"));
        menu.Items.Add(MakeItem("+ Ajouter une piste Texte / Sticker", "add_text"));
        menu.Items.Add(MakeItem("+ Ajouter une piste Audio", "add_audio"));
        menu.Items.Add(MakeItem("+ Ajouter une piste Réglage", "add_adjustment"));
        if (track != null && _timeline != null && _timeline.Tracks.Count > 1)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(MakeItem($"Supprimer la piste « {track.Name} »", "delete_track"));
        }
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

        if (_dragKind == DragKind.VScroll)
        {
            float contentH = _timeline.Tracks.Count * (TrackHeight + TrackGap);
            float viewH = Math.Max(1f, (float)Bounds.Height - RulerHeight);
            float maxScroll = Math.Max(0f, contentH - viewH + 14f);
            float ratio = contentH / viewH;
            _verticalScrollPx = Math.Clamp(_vScrollDragStartOffset + (float)(pos.Y - _vScrollDragStartY) * ratio, 0f, maxScroll);
            InvalidateVisual();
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
            this,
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
        TimelineCanvasControl owner,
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

            using var bgPaint = new SKPaint { Color = new SKColor(13, 15, 20) };
            canvas.DrawRect(0, 0, w, h, bgPaint);

            using var rulerBg = new SKPaint { Color = new SKColor(18, 20, 27) };
            canvas.DrawRect(0, 0, w, RulerHeight, rulerBg);

            using var tickPaint = new SKPaint { Color = new SKColor(62, 68, 84), StrokeWidth = 1f };
            using var minorTick = new SKPaint { Color = new SKColor(34, 38, 49), StrokeWidth = 1f };
            using var rulerFont = new SKFont(SKTypeface.Default, 10f);
            using var rulerTxt = new SKPaint { Color = new SKColor(136, 146, 166), IsAntialias = true };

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
                canvas.DrawText(tc, x + 4, 16, rulerFont, rulerTxt);
            }

            // DaVinci Colored Timeline Markers on Ruler
            if (timeline != null && timeline.Markers.Count > 0)
            {
                using var mFont = new SKFont(SKTypeface.Default, 9f);
                foreach (var marker in timeline.Markers)
                {
                    float mx = HeaderWidth + (float)((marker.TimeSeconds - scrollOffsetSec) * pixelsPerSecond);
                    if (mx < HeaderWidth || mx > w) continue;
                    var mc = SKColor.TryParse(marker.ColorHex, out var parsedM) ? parsedM : new SKColor(0, 209, 224);
                    using var mFill = new SKPaint { Color = mc, IsAntialias = true };
                    using var mPath = new SKPath();
                    mPath.MoveTo(mx - 5, 2);
                    mPath.LineTo(mx + 5, 2);
                    mPath.LineTo(mx + 5, 11);
                    mPath.LineTo(mx, 16);
                    mPath.LineTo(mx - 5, 11);
                    mPath.Close();
                    canvas.DrawPath(mPath, mFill);

                    using var mLine = new SKPaint { Color = mc.WithAlpha(65), StrokeWidth = 1f };
                    canvas.DrawLine(mx, RulerHeight, mx, h, mLine);
                    canvas.DrawText(marker.Label, mx + 7, 11, mFont, mFill);
                }
            }

            using var headerBg = new SKPaint { Color = new SKColor(17, 19, 26) };
            canvas.DrawRect(0, RulerHeight, HeaderWidth, h - RulerHeight, headerBg);
            using var divPaint = new SKPaint { Color = new SKColor(32, 36, 48), StrokeWidth = 1f };
            canvas.DrawLine(HeaderWidth, 0, HeaderWidth, h, divPaint);
            canvas.DrawLine(0, RulerHeight, w, RulerHeight, divPaint);

            if (timeline != null)
            {
                var mediaMap = mediaBin.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
                using var trackFont = new SKFont(SKTypeface.Default, 11.5f);
                using var clipFont = new SKFont(SKTypeface.Default, 10.8f);
                using var smallFont = new SKFont(SKTypeface.Default, 9.2f);
                using var whiteTxt = new SKPaint { Color = new SKColor(238, 242, 248), IsAntialias = true };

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
                            ? new SKColor(12, 46, 58)
                            : (ti % 2 == 0 ? new SKColor(15, 17, 23) : new SKColor(18, 20, 27))
                    };
                    canvas.DrawRect(HeaderWidth, ty, w - HeaderWidth, TrackHeight, lanePaint);

                    // Subtle lane hairline separator
                    using var laneSep = new SKPaint { Color = new SKColor(25, 29, 39), StrokeWidth = 1f };
                    canvas.DrawLine(0, ty + TrackHeight, w, ty + TrackHeight, laneSep);

                    SKColor kindColor = track.Kind switch
                    {
                        TrackKind.Audio => new SKColor(16, 185, 129),
                        TrackKind.Text => new SKColor(244, 114, 182),
                        TrackKind.Adjustment => new SKColor(245, 158, 11),
                        _ => new SKColor(0, 209, 224)
                    };
                    // Left colored accent stripe per track type (DaVinci style)
                    using var accentBar = new SKPaint { Color = kindColor };
                    canvas.DrawRect(0, ty + 2, 3, TrackHeight - 4, accentBar);

                    DrawTrackGlyph(canvas, track.Kind, 12, ty + 15, kindColor);

                    canvas.Save();
                    canvas.ClipRect(SKRect.Create(28, ty, 84, TrackHeight));
                    canvas.DrawText(track.Name, 30, ty + 25, trackFont, whiteTxt);
                    canvas.Restore();

                    DrawHeaderToggleGlyph(canvas, "lock", 120, ty + 16, track.Locked ? new SKColor(0, 209, 224) : new SKColor(102, 110, 128));
                    DrawHeaderToggleGlyph(canvas, "eye", 140, ty + 16, track.Visible ? new SKColor(184, 192, 208) : new SKColor(70, 76, 90));
                    DrawHeaderToggleGlyph(canvas, "mute", 160, ty + 16, track.Muted ? new SKColor(244, 63, 94) : new SKColor(145, 154, 170));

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

                if (crossTrackGhostClip != null && dragTargetTrackId != null)
                {
                    int targetIdx = timeline.Tracks.FindIndex(t => t.Id == dragTargetTrackId);
                    if (targetIdx >= 0)
                    {
                        float ty = RulerHeight + targetIdx * (TrackHeight + TrackGap) - verticalScrollPx;
                        DrawClipBlock(canvas, crossTrackGhostClip, timeline.Tracks[targetIdx].Kind, ty, w, mediaMap, clipFont, smallFont, whiteTxt, isCrossTrackGhost: true);
                    }
                }

                // Live drag-and-drop ghost clip rectangle
                if (dropPreview != null && dropPreview.HighlightClipId == null && dropPreview.TrackIndex >= 0 && dropPreview.TrackIndex < timeline.Tracks.Count)
                {
                    float ty = RulerHeight + dropPreview.TrackIndex * (TrackHeight + TrackGap) - verticalScrollPx;
                    float gx0 = Math.Max(HeaderWidth, HeaderWidth + (float)((dropPreview.StartSec - scrollOffsetSec) * pixelsPerSecond));
                    float gw = Math.Max(56f, (float)(dropPreview.DurationSec * pixelsPerSecond));
                    var ghostRect = SKRect.Create(gx0, ty + 3, Math.Min(gw, w - gx0 - 4), TrackHeight - 6);

                    SKColor ghostFill = dropPreview.Kind == StudioDragKind.TextPreset
                        ? new SKColor(236, 72, 153, 130)
                        : new SKColor(0, 209, 224, 120);
                    SKColor ghostStroke = dropPreview.Kind == StudioDragKind.TextPreset
                        ? new SKColor(244, 114, 182)
                        : new SKColor(0, 238, 255);

                    using var gf = new SKPaint { Color = ghostFill, IsAntialias = true };
                    using var gs = new SKPaint { Color = ghostStroke, Style = SKPaintStyle.Stroke, StrokeWidth = 2.2f, IsAntialias = true, PathEffect = SKPathEffect.CreateDash([6f, 4f], 0) };
                    canvas.DrawRoundRect(ghostRect, 6, 6, gf);
                    canvas.DrawRoundRect(ghostRect, 6, 6, gs);

                    string dropTc = RationalTime.FormatSecondsAsTimecode(dropPreview.StartSec, fps)[3..];
                    canvas.Save();
                    canvas.ClipRect(ghostRect);
                    canvas.DrawText($"+ {dropPreview.Label}  ({dropTc})", gx0 + 8, ty + 25, clipFont, whiteTxt);
                    canvas.Restore();
                }

                if (timeline.Tracks.All(t => t.Clips.Count == 0) && dropPreview == null)
                {
                    using var hintFont = new SKFont(SKTypeface.Default, 11.5f);
                    using var hintPaint = new SKPaint { Color = new SKColor(92, 102, 122), IsAntialias = true };
                    canvas.DrawText("Glissez vos vidéos, photos, musiques, titres ou effets directement sur ces pistes — Touche M : Marqueur", HeaderWidth + 24, RulerHeight + 104, hintFont, hintPaint);
                }

                canvas.Restore();

                if (snapGuideSec.HasValue)
                {
                    float sx = HeaderWidth + (float)((snapGuideSec.Value - scrollOffsetSec) * pixelsPerSecond);
                    if (sx >= HeaderWidth && sx <= w)
                    {
                        using var snapPaint = new SKPaint
                        {
                            Color = new SKColor(0, 238, 255, 230),
                            StrokeWidth = 1.6f,
                            PathEffect = SKPathEffect.CreateDash([4f, 3f], 0)
                        };
                        canvas.DrawLine(sx, RulerHeight, sx, h, snapPaint);
                    }
                }

                if (razorHoverPos is { } rp && rp.X >= HeaderWidth && rp.Y > RulerHeight)
                {
                    using var razorPaint = new SKPaint { Color = new SKColor(244, 63, 94, 220), StrokeWidth = 1.6f, PathEffect = SKPathEffect.CreateDash([4f, 3f], 0) };
                    canvas.DrawLine((float)rp.X, RulerHeight, (float)rp.X, h, razorPaint);
                }

                    // Vertical scrollbar indicator when tracks exceed viewport height
                    float totalTracksH = timeline.Tracks.Count * (TrackHeight + TrackGap);
                    float visibleTrackH = Math.Max(1f, h - RulerHeight);
                    if (totalTracksH > visibleTrackH + 2f)
                    {
                        float sbX = w - 9f;
                        using var sbTrack = new SKPaint { Color = new SKColor(22, 26, 38, 190) };
                        canvas.DrawRoundRect(SKRect.Create(sbX, RulerHeight + 3, 6f, visibleTrackH - 6), 3, 3, sbTrack);
                        float thumbH = Math.Max(22f, (visibleTrackH / totalTracksH) * (visibleTrackH - 6));
                        float maxScr = Math.Max(1f, totalTracksH - visibleTrackH + 14f);
                        float thumbY = RulerHeight + 3 + Math.Clamp(verticalScrollPx / maxScr, 0f, 1f) * (visibleTrackH - 6 - thumbH);
                        var accent = StudioThemeService.CurrentSkAccent;
                        using var sbThumb = new SKPaint { Color = accent.WithAlpha(215), IsAntialias = true };
                        canvas.DrawRoundRect(SKRect.Create(sbX, thumbY, 6f, thumbH), 3, 3, sbThumb);
                    }

                    // DaVinci/CapCut Playhead with luminous needle
                    float playX = HeaderWidth + (float)((timeline.PlayheadSeconds - scrollOffsetSec) * pixelsPerSecond);
                    if (playX >= HeaderWidth && playX <= w)
                    {
                        var phCol = StudioThemeService.CurrentSkAccent;
                        using var phPaint = new SKPaint { Color = phCol, StrokeWidth = 1.9f };
                        using var capPaint = new SKPaint { Color = phCol, IsAntialias = true };
                        canvas.DrawLine(playX, 10, playX, h, phPaint);
                        using var capPath = new SKPath();
                        capPath.MoveTo(playX - 6, 0);
                        capPath.LineTo(playX + 6, 0);
                        capPath.LineTo(playX + 6, 9);
                        capPath.LineTo(playX, 15);
                        capPath.LineTo(playX - 6, 9);
                        capPath.Close();
                        canvas.DrawPath(capPath, capPaint);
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
                TrackKind.Text => new SKColor(156, 52, 106),
                TrackKind.Audio => new SKColor(14, 118, 86),
                TrackKind.Adjustment => new SKColor(178, 110, 24),
                _ => SKColor.TryParse(clip.ColorHex, out var parsed) ? parsed.WithAlpha(225) : new SKColor(28, 92, 166)
            };
            if (isCrossTrackGhost) baseCol = baseCol.WithAlpha(180);

            canvas.Save();
            using var clipRRect = new SKRoundRect(clipRect, 5, 5);
            canvas.ClipRoundRect(clipRRect, antialias: true);

            // Base vertical gradient
            using (var fillPaint = new SKPaint { IsAntialias = true })
            {
                fillPaint.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(drawX, ty + 3),
                    new SKPoint(drawX, ty + TrackHeight - 3),
                    [baseCol, new SKColor((byte)(baseCol.Red * 0.65), (byte)(baseCol.Green * 0.65), (byte)(baseCol.Blue * 0.65), baseCol.Alpha)],
                    SKShaderTileMode.Clamp);
                canvas.DrawRect(clipRect, fillPaint);
            }

            // Filmstrip thumbnail tiles for Video / Image clips
            if (trackKind == TrackKind.Video && !string.IsNullOrEmpty(clip.AssetId) &&
                owner._filmstripCache.TryGetValue(clip.AssetId, out var thumbImg) && thumbImg != null && drawW > 24)
            {
                float tileH = TrackHeight - 6;
                float tileW = Math.Max(32f, tileH * (16f / 9f));
                using var imgPaint = new SKPaint { Color = new SKColor(255, 255, 255, isCrossTrackGhost ? (byte)130 : (byte)185) };
                for (float tx = drawX; tx < drawX + drawW; tx += tileW)
                {
                    var dst = SKRect.Create(tx, ty + 3, tileW, tileH);
                    canvas.DrawImage(thumbImg, dst, new SKSamplingOptions(SKFilterMode.Linear), imgPaint);
                }
                using var scrim = new SKPaint { Color = new SKColor(10, 14, 22, 95) };
                canvas.DrawRect(clipRect, scrim);
            }

            // Top label header bar
            using var topStrip = new SKPaint { Color = new SKColor(8, 10, 16, 125) };
            canvas.DrawRect(SKRect.Create(drawX, ty + 3, drawW, 16), topStrip);

            // Audio waveform peaks
            if (mediaMap.TryGetValue(clip.AssetId, out var asset) && asset.AudioPeaks.Length > 0 && drawW > 30)
            {
                using var wavePaint = new SKPaint { Color = new SKColor(220, 255, 245, 110), StrokeWidth = 2f };
                int bars = Math.Min(asset.AudioPeaks.Length, (int)(drawW / 5));
                for (int bi = 0; bi < bars; bi++)
                {
                    float px = drawX + 6 + bi * ((drawW - 12) / Math.Max(1, bars));
                    float amp = asset.AudioPeaks[bi % asset.AudioPeaks.Length] * 14f;
                    canvas.DrawLine(px, ty + TrackHeight - 5, px, ty + TrackHeight - 5 - amp, wavePaint);
                }
            }

            // Live Keyframe Diamonds along bottom strip of clip
            var kfTimes = clip.TransformKeyframes.Values.SelectMany(t => t.Keyframes.Select(k => k.TimeSeconds))
                .Concat(clip.Effects.SelectMany(fx => fx.Keyframes.Values.SelectMany(t => t.Keyframes.Select(k => k.TimeSeconds))))
                .Distinct();
            using var kfFill = new SKPaint { Color = new SKColor(251, 191, 36), IsAntialias = true };
            foreach (double kt in kfTimes)
            {
                float kx = HeaderWidth + (float)((clip.StartSeconds + kt - scrollOffsetSec) * pixelsPerSecond);
                if (kx < drawX + 4 || kx > drawX + drawW - 4) continue;
                float ky = ty + TrackHeight - 9;
                using var d = new SKPath();
                d.MoveTo(kx, ky - 3.5f);
                d.LineTo(kx + 3.5f, ky);
                d.LineTo(kx, ky + 3.5f);
                d.LineTo(kx - 3.5f, ky);
                d.Close();
                canvas.DrawPath(d, kfFill);
            }

            bool isDropTarget = dropPreview != null && dropPreview.HighlightClipId == clip.Id;
            if (isDropTarget && dropPreview != null)
            {
                if (dropPreview.Kind == StudioDragKind.Transition)
                {
                    float edgeX = dropPreview.TransitionEdge == "out" ? drawX + drawW - 14 : drawX + 2;
                    using var glow = new SKPaint { Color = new SKColor(0, 238, 255, 240), IsAntialias = true };
                    canvas.DrawRoundRect(SKRect.Create(edgeX, ty + 3, 12, TrackHeight - 6), 4, 4, glow);
                }
                else
                {
                    using var overlay = new SKPaint { Color = new SKColor(0, 209, 224, 88), IsAntialias = true };
                    canvas.DrawRect(clipRect, overlay);
                }
            }

            // Clip Title + Pro Status Tags (FX / LUT / Speed / Reverse / Freeze / Ramp)
            string tags = "";
            if (clip.IsFrozen) tags += " • FREEZE";
            if (clip.Reversed) tags += " • REV";
            if (clip.SpeedRamp != SpeedRampPreset.Constant) tags += $" • {clip.SpeedRamp}";
            else if (Math.Abs(clip.Speed - 1.0) > 0.02) tags += $" • {clip.Speed:F1}x";
            int activeFx = clip.Effects.Count(e => e.Enabled);
            int activeFlt = clip.Filters.Count(f => f.Enabled);
            if (activeFx > 0) tags += $" • {activeFx} FX";
            if (activeFlt > 0) tags += $" • {activeFlt} FLT";
            if (!string.IsNullOrWhiteSpace(clip.ColorGrade.LutId)) tags += " • LUT";
            canvas.DrawText($"{clip.Name}{tags}", drawX + 8, ty + 14.5f, clipFont, whiteTxt);

            if (isDropTarget && dropPreview != null)
            {
                using var dropTag = new SKPaint { Color = new SKColor(224, 252, 255), IsAntialias = true };
                string verb = dropPreview.Kind == StudioDragKind.Transition
                    ? (dropPreview.TransitionEdge == "out" ? "Sortie: " : "Entrée: ")
                    : "+ ";
                canvas.DrawText($"{verb}{dropPreview.Label}", drawX + 8, ty + 31, smallFont, dropTag);
            }

            canvas.Restore();

            bool selected = clip.Id == timeline?.SelectedClipId;
            bool hovered = clip.Id == hoveredClipId;

            using var borderPaint = new SKPaint
            {
                Color = isDropTarget ? new SKColor(0, 240, 255)
                    : selected ? new SKColor(0, 218, 236)
                    : hovered ? new SKColor(255, 255, 255, 145)
                    : new SKColor(255, 255, 255, 48),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = isDropTarget ? 2.6f : selected ? 2.2f : hovered ? 1.5f : 1f,
                IsAntialias = true
            };
            canvas.DrawRoundRect(clipRect, 5, 5, borderPaint);

            if ((selected || hovered) && drawW >= 26)
            {
                using var handlePaint = new SKPaint { Color = selected ? StudioThemeService.CurrentSkAccent : new SKColor(235, 240, 248, 200), IsAntialias = true };
                canvas.DrawRoundRect(SKRect.Create(drawX + 1.5f, ty + 12, 3.5f, TrackHeight - 24), 2, 2, handlePaint);
                canvas.DrawRoundRect(SKRect.Create(drawX + drawW - 5f, ty + 12, 3.5f, TrackHeight - 24), 2, 2, handlePaint);
            }

            // CapCut-style Inline Seam Transition Bowtie Badges (bridging directly across clip junctions on the same track line)
            if (clip.TransitionIn.Type != TransitionType.None && cx0 >= HeaderWidth - 4 && cx0 <= w + 4)
                DrawCapCutTransitionBowtie(canvas, cx0, ty + TrackHeight * 0.5f, isSelected: selected);
            if (clip.TransitionOut.Type != TransitionType.None && (cx0 + cw) >= HeaderWidth - 4 && (cx0 + cw) <= w + 4)
                DrawCapCutTransitionBowtie(canvas, cx0 + cw, ty + TrackHeight * 0.5f, isSelected: selected);
        }

        private static void DrawCapCutTransitionBowtie(SKCanvas canvas, float seamX, float midY, bool isSelected)
        {
            var accent = StudioThemeService.CurrentSkAccent;
            var pill = SKRect.Create(seamX - 11f, midY - 9f, 22f, 18f);
            using var bg = new SKPaint { Color = isSelected ? accent : new SKColor(20, 26, 38, 245), IsAntialias = true };
            using var brd = new SKPaint { Color = isSelected ? SKColors.White : accent, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, IsAntialias = true };
            canvas.DrawRoundRect(pill, 4f, 4f, bg);
            canvas.DrawRoundRect(pill, 4f, 4f, brd);

            using var glyph = new SKPaint { Color = SKColors.White, IsAntialias = true };
            using var leftTri = new SKPath();
            leftTri.MoveTo(seamX - 6f, midY - 4.5f);
            leftTri.LineTo(seamX - 0.5f, midY);
            leftTri.LineTo(seamX - 6f, midY + 4.5f);
            leftTri.Close();
            using var rightTri = new SKPath();
            rightTri.MoveTo(seamX + 6f, midY - 4.5f);
            rightTri.LineTo(seamX + 0.5f, midY);
            rightTri.LineTo(seamX + 6f, midY + 4.5f);
            rightTri.Close();
            canvas.DrawPath(leftTri, glyph);
            canvas.DrawPath(rightTri, glyph);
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
