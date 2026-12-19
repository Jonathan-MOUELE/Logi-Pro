using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace OpenCraft.Desktop.Services;

public enum StudioDragKind
{
    None,
    Media,
    Transition,
    TextPreset,
    Lut,
    Effect,
    Motion,
    Sticker,
    PhotoFilter,
    PhotoLayer
}

public sealed record StudioDragPayload(
    StudioDragKind Kind,
    string Id,
    string Label,
    double DefaultDurationSeconds = 5.0,
    Bitmap? PreviewBitmap = null);

/// <summary>
/// High-reliability 60fps In-Window Floating Drag & Drop Manager + External OS Explorer Drop Extractor.
/// Avoids Win32 OLE modal loop failures on Avalonia Buttons/Controls while rendering a live floating
/// ghost card directly under the cursor across Timeline, Player, Color, Effects, and Photo workspaces.
/// </summary>
public static class StudioDragDrop
{
    private static Control? _pendingSource;
    private static Point _pressWindowPos;
    private static bool _isDragging;

    public static StudioDragPayload? ActivePayload { get; private set; }
    public static Point CurrentWindowPos { get; private set; }
    public static bool IsInAppDragging => _isDragging && ActivePayload != null;
    public static DateTime LastDragCompletedUtc { get; private set; } = DateTime.MinValue;
    public static bool WasJustDragging => (DateTime.UtcNow - LastDragCompletedUtc).TotalMilliseconds < 220;

    public static event EventHandler<(StudioDragPayload Payload, Point WindowPos)>? DragStarted;
    public static event EventHandler<(StudioDragPayload Payload, Point WindowPos)>? DragMoved;
    public static event EventHandler<(StudioDragPayload Payload, Point WindowPos, bool Cancelled)>? DragEnded;

    // XAML Attached Properties: dnd:StudioDragDrop.DragKind, DragId, DragLabel, DragPreview
    public static readonly AttachedProperty<StudioDragKind> DragKindProperty =
        AvaloniaProperty.RegisterAttached<Control, StudioDragKind>("DragKind", typeof(StudioDragDrop), StudioDragKind.None);

    public static readonly AttachedProperty<string?> DragIdProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("DragId", typeof(StudioDragDrop));

    public static readonly AttachedProperty<string?> DragLabelProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("DragLabel", typeof(StudioDragDrop));

    public static readonly AttachedProperty<Bitmap?> DragPreviewProperty =
        AvaloniaProperty.RegisterAttached<Control, Bitmap?>("DragPreview", typeof(StudioDragDrop));

    public static void SetDragKind(Control element, StudioDragKind value) => element.SetValue(DragKindProperty, value);
    public static StudioDragKind GetDragKind(Control element) => element.GetValue(DragKindProperty);

    public static void SetDragId(Control element, string? value) => element.SetValue(DragIdProperty, value);
    public static string? GetDragId(Control element) => element.GetValue(DragIdProperty);

    public static void SetDragLabel(Control element, string? value) => element.SetValue(DragLabelProperty, value);
    public static string? GetDragLabel(Control element) => element.GetValue(DragLabelProperty);

    public static void SetDragPreview(Control element, Bitmap? value) => element.SetValue(DragPreviewProperty, value);
    public static Bitmap? GetDragPreview(Control element) => element.GetValue(DragPreviewProperty);

    private sealed class AttachMarker { public bool Attached; }
    private static readonly ConditionalWeakTable<Control, AttachMarker> AttachedControls = new();

    static StudioDragDrop()
    {
        DragKindProperty.Changed.AddClassHandler<Control>((ctrl, args) =>
        {
            if (args.NewValue is StudioDragKind kind && kind != StudioDragKind.None)
                EnsureAttached(ctrl);
        });
    }

    private static void EnsureAttached(Control ctrl)
    {
        var marker = AttachedControls.GetOrCreateValue(ctrl);
        if (marker.Attached) return;
        marker.Attached = true;
        ctrl.Cursor = new Cursor(StandardCursorType.Hand);
        ctrl.AddHandler(InputElement.PointerPressedEvent, OnSourcePointerPressed, RoutingStrategies.Tunnel);
    }

    private static void OnSourcePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control ctrl) return;
        if (!e.GetCurrentPoint(ctrl).Properties.IsLeftButtonPressed) return;
        var top = TopLevel.GetTopLevel(ctrl);
        if (top == null) return;

        _pendingSource = ctrl;
        _pressWindowPos = e.GetPosition(top);
        _isDragging = false;
    }

    /// <summary>
    /// Called from MainWindow Tunnel PointerMoved to drive smooth 60fps in-window drag & drop.
    /// Returns true if an in-app drag is active and handled the pointer event.
    /// </summary>
    public static bool HandleWindowPointerMoved(Window window, PointerEventArgs e)
    {
        var winPos = e.GetPosition(window);
        CurrentWindowPos = winPos;

        if (_isDragging && ActivePayload != null)
        {
            if (!e.GetCurrentPoint(window).Properties.IsLeftButtonPressed)
            {
                FinishDrag(winPos, cancelled: false);
                return true;
            }
            DragMoved?.Invoke(null, (ActivePayload, winPos));
            return true;
        }

        if (_pendingSource != null)
        {
            if (!e.GetCurrentPoint(window).Properties.IsLeftButtonPressed)
            {
                _pendingSource = null;
                return false;
            }

            double dx = winPos.X - _pressWindowPos.X;
            double dy = winPos.Y - _pressWindowPos.Y;
            if (dx * dx + dy * dy < 25.0) return false; // 5px drag threshold preserves single clicks

            var src = _pendingSource;
            _pendingSource = null;

            var kind = GetDragKind(src);
            string? id = GetDragId(src);
            if (kind == StudioDragKind.None || string.IsNullOrWhiteSpace(id)) return false;

            string label = GetDragLabel(src) ?? id;
            Bitmap? preview = GetDragPreview(src);
            double dur = kind is StudioDragKind.TextPreset or StudioDragKind.Sticker ? 3.5 : 5.0;

            // Break any Button capture so releasing after drag never triggers Button.Command
            e.Pointer.Capture(null);

            ActivePayload = new StudioDragPayload(kind, id, label, dur, preview);
            _isDragging = true;
            DragStarted?.Invoke(null, (ActivePayload, winPos));
            DragMoved?.Invoke(null, (ActivePayload, winPos));
            return true;
        }

        return false;
    }

    public static bool HandleWindowPointerReleased(Window window, PointerReleasedEventArgs e)
    {
        _pendingSource = null;
        if (!_isDragging || ActivePayload == null) return false;

        var winPos = e.GetPosition(window);
        FinishDrag(winPos, cancelled: false);
        return true;
    }

    public static bool CancelIfDragging()
    {
        _pendingSource = null;
        if (!_isDragging || ActivePayload == null) return false;
        FinishDrag(CurrentWindowPos, cancelled: true);
        return true;
    }

    private static void FinishDrag(Point winPos, bool cancelled)
    {
        var payload = ActivePayload;
        _isDragging = false;
        ActivePayload = null;
        LastDragCompletedUtc = DateTime.UtcNow;
        if (payload != null)
            DragEnded?.Invoke(null, (payload, winPos, cancelled));
    }

    public static bool HasExternalFiles(IDataTransfer? transfer)
    {
        if (transfer == null) return false;
        if (transfer.Contains(DataFormat.File)) return true;
        if (transfer.TryGetFiles()?.Any() == true) return true;
        return false;
    }

    public static List<string> ExtractLocalPaths(IDataTransfer? transfer)
    {
        var result = new List<string>();
        if (transfer == null) return result;
        var items = transfer.TryGetFiles();
        if (items != null)
        {
            foreach (var item in items)
            {
                string? raw = item.TryGetLocalPath();
                if (string.IsNullOrWhiteSpace(raw) && item.Path is { IsFile: true } uri)
                    raw = uri.LocalPath;
                if (string.IsNullOrWhiteSpace(raw)) continue;

                // macOS Finder/Photos sometimes passes URL-escaped paths (%20, accented UTF-8)
                string normalized = raw;
                if (!File.Exists(normalized) && !Directory.Exists(normalized))
                {
                    string unescaped = Uri.UnescapeDataString(raw);
                    if (File.Exists(unescaped) || Directory.Exists(unescaped))
                        normalized = unescaped;
                }
                result.Add(normalized);
            }
        }
        return result;
    }

    public static string GetKindBadge(StudioDragKind kind) => kind switch
    {
        StudioDragKind.Media => "MÉDIA",
        StudioDragKind.TextPreset => "TITRE",
        StudioDragKind.Transition => "TRANSITION",
        StudioDragKind.Lut => "FILTRE LUT",
        StudioDragKind.Effect => "EFFET GPU",
        StudioDragKind.Motion => "ANIMATION",
        StudioDragKind.Sticker => "STICKER",
        StudioDragKind.PhotoFilter => "FILTRE PHOTO",
        StudioDragKind.PhotoLayer => "CALQUE",
        _ => "ÉLÉMENT"
    };
}
