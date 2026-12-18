using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
    PhotoFilter,
    PhotoLayer
}

public sealed record StudioDragPayload(
    StudioDragKind Kind,
    string Id,
    string Label,
    double DefaultDurationSeconds = 5.0);

/// <summary>
/// Unified Avalonia 12 Drag & Drop engine supporting both OS Explorer file/folder drops
/// and in-app CapCut-style drag-and-drop (Media, Transitions, Text, 3D LUTs, Effects, Motion, Photo Layers).
/// </summary>
public static class StudioDragDrop
{
    public static readonly DataFormat<StudioDragPayload> PayloadFormat =
        DataFormat.CreateInProcessFormat<StudioDragPayload>("opencraft.studio.payload");

    public static StudioDragPayload? ActivePayload { get; private set; }
    public static DateTime LastDragCompletedUtc { get; private set; } = DateTime.MinValue;

    public static bool WasJustDragging => (DateTime.UtcNow - LastDragCompletedUtc).TotalMilliseconds < 180;

    public static event EventHandler<StudioDragPayload?>? ActiveDragChanged;

    public static StudioDragPayload? TryGetPayload(IDataTransfer? transfer)
    {
        if (transfer == null) return null;
        if (transfer.Contains(PayloadFormat))
            return transfer.TryGetValue(PayloadFormat);
        return ActivePayload;
    }

    public static bool HasExternalFiles(IDataTransfer? transfer) =>
        transfer != null && transfer.Contains(DataFormat.File);

    public static List<string> ExtractLocalPaths(IDataTransfer? transfer)
    {
        var result = new List<string>();
        if (transfer == null) return result;
        var items = transfer.TryGetFiles();
        if (items == null) return result;

        foreach (var item in items)
        {
            if (item.TryGetLocalPath() is { } localPath && !string.IsNullOrWhiteSpace(localPath))
                result.Add(localPath);
        }
        return result;
    }

    // XAML Attached Properties: dnd:StudioDragDrop.DragKind, DragId, DragLabel
    public static readonly AttachedProperty<StudioDragKind> DragKindProperty =
        AvaloniaProperty.RegisterAttached<Control, StudioDragKind>("DragKind", typeof(StudioDragDrop), StudioDragKind.None);

    public static readonly AttachedProperty<string?> DragIdProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("DragId", typeof(StudioDragDrop));

    public static readonly AttachedProperty<string?> DragLabelProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("DragLabel", typeof(StudioDragDrop));

    public static void SetDragKind(Control element, StudioDragKind value) => element.SetValue(DragKindProperty, value);
    public static StudioDragKind GetDragKind(Control element) => element.GetValue(DragKindProperty);

    public static void SetDragId(Control element, string? value) => element.SetValue(DragIdProperty, value);
    public static string? GetDragId(Control element) => element.GetValue(DragIdProperty);

    public static void SetDragLabel(Control element, string? value) => element.SetValue(DragLabelProperty, value);
    public static string? GetDragLabel(Control element) => element.GetValue(DragLabelProperty);

    private sealed class DragTracker
    {
        public PointerPressedEventArgs? PressArgs;
        public Point PressPos;
        public bool IsDragging;
        public bool Attached;
    }

    private static readonly ConditionalWeakTable<Control, DragTracker> Trackers = new();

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
        var state = Trackers.GetOrCreateValue(ctrl);
        if (state.Attached) return;
        state.Attached = true;
        ctrl.Cursor = new Cursor(StandardCursorType.Hand);

        ctrl.AddHandler(InputElement.PointerPressedEvent, OnDragSourcePressed, RoutingStrategies.Tunnel);
        ctrl.AddHandler(InputElement.PointerMovedEvent, OnDragSourceMoved, RoutingStrategies.Tunnel);
        ctrl.AddHandler(InputElement.PointerReleasedEvent, OnDragSourceReleased, RoutingStrategies.Tunnel);
    }

    private static void OnDragSourcePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control ctrl) return;
        if (!e.GetCurrentPoint(ctrl).Properties.IsLeftButtonPressed) return;
        var state = Trackers.GetOrCreateValue(ctrl);
        state.PressArgs = e;
        state.PressPos = e.GetPosition(ctrl);
        state.IsDragging = false;
    }

    private static async void OnDragSourceMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not Control ctrl) return;
        if (!Trackers.TryGetValue(ctrl, out var state)) return;
        if (state.PressArgs == null || state.IsDragging) return;

        if (!e.GetCurrentPoint(ctrl).Properties.IsLeftButtonPressed)
        {
            state.PressArgs = null;
            return;
        }

        var pos = e.GetPosition(ctrl);
        double dx = pos.X - state.PressPos.X;
        double dy = pos.Y - state.PressPos.Y;
        if (dx * dx + dy * dy < 36.0) return; // 6px threshold preserves normal clicks

        var kind = GetDragKind(ctrl);
        string? id = GetDragId(ctrl);
        if (kind == StudioDragKind.None || string.IsNullOrWhiteSpace(id))
        {
            state.PressArgs = null;
            return;
        }

        string label = GetDragLabel(ctrl) ?? id;
        double defaultDur = kind == StudioDragKind.TextPreset ? 3.5 : 5.0;
        var payload = new StudioDragPayload(kind, id, label, defaultDur);
        var pressArgs = state.PressArgs;

        state.IsDragging = true;
        state.PressArgs = null;
        ActivePayload = payload;
        ActiveDragChanged?.Invoke(null, payload);

        try
        {
            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.Create(PayloadFormat, payload));
            transfer.Add(DataTransferItem.CreateText($"{kind}:{id}"));
            await DragDrop.DoDragDropAsync(pressArgs, transfer, DragDropEffects.Copy | DragDropEffects.Move);
        }
        catch
        {
            // Swallow platform cancellation exceptions cleanly
        }
        finally
        {
            state.IsDragging = false;
            ActivePayload = null;
            LastDragCompletedUtc = DateTime.UtcNow;
            ActiveDragChanged?.Invoke(null, null);
        }
    }

    private static void OnDragSourceReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Control ctrl && Trackers.TryGetValue(ctrl, out var state))
            state.PressArgs = null;
    }
}
