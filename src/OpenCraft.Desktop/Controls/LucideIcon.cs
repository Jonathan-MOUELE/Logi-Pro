using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace OpenCraft.Desktop.Controls;

/// <summary>
/// Vector icon control rendering crisp 24x24 Lucide (ISC license) stroke icons without emojis or external icon fonts.
/// </summary>
public sealed class LucideIcon : Control
{
    private static readonly ConcurrentDictionary<string, StreamGeometry> GeometryCache = new(StringComparer.OrdinalIgnoreCase);

    public static readonly StyledProperty<string> IconProperty =
        AvaloniaProperty.Register<LucideIcon, string>(nameof(Icon), "sparkles");

    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<LucideIcon, double>(nameof(Size), 16.0);

    public static readonly StyledProperty<double> StrokeWidthProperty =
        AvaloniaProperty.Register<LucideIcon, double>(nameof(StrokeWidth), 1.8);

    public static readonly StyledProperty<IBrush?> BrushProperty =
        AvaloniaProperty.Register<LucideIcon, IBrush?>(nameof(Brush));

    public string Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public double StrokeWidth
    {
        get => GetValue(StrokeWidthProperty);
        set => SetValue(StrokeWidthProperty, value);
    }

    public IBrush? Brush
    {
        get => GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    static LucideIcon()
    {
        AffectsMeasure<LucideIcon>(SizeProperty);
        AffectsRender<LucideIcon>(IconProperty, SizeProperty, StrokeWidthProperty, BrushProperty);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext context)
    {
        string pathData = GetLucidePath(Icon);
        var geom = GeometryCache.GetOrAdd(pathData, d => StreamGeometry.Parse(d));

        var brush = Brush ?? new SolidColorBrush(Color.FromRgb(229, 231, 235));
        double scale = Size / 24.0;
        var pen = new Pen(brush, StrokeWidth / Math.Max(0.1, scale), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawGeometry(null, pen, geom);
        }
    }

    private static string GetLucidePath(string? name) => (name?.Trim().ToLowerInvariant()) switch
    {
        "home" => "M 3 10 L 12 2 L 21 10 V 20 A 2 2 0 0 1 19 22 H 5 A 2 2 0 0 1 3 20 Z M 9 22 V 12 H 15 V 22",
        "film" => "M 4 2 H 20 A 2 2 0 0 1 22 4 V 20 A 2 2 0 0 1 20 22 H 4 A 2 2 0 0 1 2 20 V 4 A 2 2 0 0 1 4 2 Z M 7 2 V 22 M 17 2 V 22 M 2 12 H 22 M 2 7 H 7 M 2 17 H 7 M 17 17 H 22 M 17 7 H 22",
        "music" => "M 9 18 V 5 L 21 3 V 16 M 3 18 A 3 3 0 1 0 9 18 A 3 3 0 1 0 3 18 Z M 15 16 A 3 3 0 1 0 21 16 A 3 3 0 1 0 15 16 Z",
        "type" => "M 4 7 V 4 H 20 V 7 M 9 20 H 15 M 12 4 V 20",
        "sparkles" => "M 12 3 L 13.9 8.1 L 19 10 L 13.9 11.9 L 12 17 L 10.1 11.9 L 5 10 L 10.1 8.1 Z M 19 3 V 7 M 17 5 H 21 M 5 17 V 21 M 3 19 H 7",
        "blend" => "M 2 9 A 7 7 0 1 0 16 9 A 7 7 0 1 0 2 9 Z M 8 15 A 7 7 0 1 0 22 15 A 7 7 0 1 0 8 15 Z",
        "sliders" => "M 4 21 V 14 M 4 10 V 3 M 12 21 V 12 M 12 8 V 3 M 20 21 V 16 M 20 12 V 3 M 2 14 H 6 M 10 8 H 14 M 18 16 H 22",
        "palette" => "M 12 2 A 10 10 0 0 0 12 22 A 1.5 1.5 0 0 0 13.5 20.5 C 13.5 20.1 13.3 19.7 13.1 19.4 C 12.9 19.1 12.8 18.7 12.8 18.3 A 1.5 1.5 0 0 1 14.3 16.8 H 16.5 A 5.5 5.5 0 0 0 22 11.3 C 22 6.2 17.5 2 12 2 Z M 7.5 12 A 1 1 0 1 0 9.5 12 A 1 1 0 1 0 7.5 12 Z M 11 7.5 A 1 1 0 1 0 13 7.5 A 1 1 0 1 0 11 7.5 Z M 15.5 10.5 A 1 1 0 1 0 17.5 10.5 A 1 1 0 1 0 15.5 10.5 Z",
        "camera" => "M 23 19 A 2 2 0 0 1 21 21 H 3 A 2 2 0 0 1 1 19 V 8 A 2 2 0 0 1 3 6 H 7 L 9 3 H 15 L 17 6 H 21 A 2 2 0 0 1 23 8 Z M 9 13 A 3 3 0 1 0 15 13 A 3 3 0 1 0 9 13 Z",
        "video" => "M 2 6 H 14 A 2 2 0 0 1 16 8 V 16 A 2 2 0 0 1 14 18 H 2 A 2 2 0 0 1 0 16 V 8 A 2 2 0 0 1 2 6 Z M 22 8 L 16 12 L 22 16 Z",
        "download" => "M 21 15 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 15 M 7 10 L 12 15 L 17 10 M 12 15 V 3",
        "upload" => "M 21 15 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 15 M 17 8 L 12 3 L 7 8 M 12 3 V 15",
        "folder" => "M 22 19 A 2 2 0 0 1 20 21 H 4 A 2 2 0 0 1 2 19 V 5 A 2 2 0 0 1 4 3 H 9 L 11 6 H 20 A 2 2 0 0 1 22 8 Z",
        "save" => "M 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 H 16 L 21 8 V 19 A 2 2 0 0 1 19 21 Z M 17 21 V 13 H 7 V 21 M 7 3 V 8 H 15",
        "plus" => "M 12 5 V 19 M 5 12 H 19",
        "minus" => "M 5 12 H 19",
        "undo" => "M 3 7 V 13 H 9 M 21 17 A 9 9 0 0 0 6 10.3 L 3 13",
        "redo" => "M 21 7 V 13 H 15 M 3 17 A 9 9 0 0 1 18 10.3 L 21 13",
        "scissors" => "M 3 6 A 3 3 0 1 0 9 6 A 3 3 0 1 0 3 6 Z M 3 18 A 3 3 0 1 0 9 18 A 3 3 0 1 0 3 18 Z M 8.12 8.12 L 20 20 M 8.12 15.88 L 14.47 9.53 M 14.8 14.8 L 20 4",
        "trash" => "M 3 6 H 21 M 19 6 V 20 A 2 2 0 0 1 17 22 H 7 A 2 2 0 0 1 5 20 V 6 M 8 6 V 4 A 2 2 0 0 1 10 2 H 14 A 2 2 0 0 1 16 4 V 6",
        "pointer" => "M 3 3 L 10 21 L 13 13 L 21 10 Z",
        "play" => "M 6 3 L 20 12 L 6 21 Z",
        "pause" => "M 6 4 H 10 V 20 H 6 Z M 14 4 H 18 V 20 H 14 Z",
        "skip-back" => "M 19 20 L 9 12 L 19 4 Z M 5 19 V 5",
        "skip-forward" => "M 5 4 L 15 12 L 5 20 Z M 19 5 V 19",
        "maximize" => "M 8 3 H 5 A 2 2 0 0 0 3 5 V 8 M 21 8 V 5 A 2 2 0 0 0 19 3 H 16 M 16 21 H 19 A 2 2 0 0 0 21 19 V 16 M 3 16 V 19 A 2 2 0 0 0 5 21 H 8",
        "ratio" => "M 4 5 H 20 A 2 2 0 0 1 22 7 V 17 A 2 2 0 0 1 20 19 H 4 A 2 2 0 0 1 2 17 V 7 A 2 2 0 0 1 4 5 Z M 7 9 H 12 V 14 H 7 Z",
        "eye" => "M 2 12 C 4.5 7 8 5 12 5 C 16 5 19.5 7 22 12 C 19.5 17 16 19 12 19 C 8 19 4.5 17 2 12 Z M 9 12 A 3 3 0 1 0 15 12 A 3 3 0 1 0 9 12 Z",
        "lock" => "M 5 11 H 19 A 2 2 0 0 1 21 13 V 20 A 2 2 0 0 1 19 22 H 5 A 2 2 0 0 1 3 20 V 13 A 2 2 0 0 1 5 11 Z M 7 11 V 7 A 5 5 0 0 1 17 7 V 11",
        "volume" => "M 11 5 L 6 9 H 2 V 15 H 6 L 11 19 Z M 15.5 8.5 A 5 5 0 0 1 15.5 15.5 M 19 5 A 10 10 0 0 1 19 19",
        "magnet" => "M 6 15 V 9 A 6 6 0 0 1 18 9 V 15 M 6 15 H 10 V 9 A 2 2 0 0 1 14 9 V 15 H 18 M 6 12 H 10 M 14 12 H 18",
        "search" => "M 3 11 A 8 8 0 1 0 19 11 A 8 8 0 1 0 3 11 Z M 21 21 L 16.65 16.65",
        "settings" => "M 9 12 A 3 3 0 1 0 15 12 A 3 3 0 1 0 9 12 Z M 19.4 15 A 1.65 1.65 0 0 0 19.73 16.82 L 19.79 16.88 A 2 2 0 0 1 16.96 19.71 L 16.9 19.65 A 1.65 1.65 0 0 0 15.08 19.32 A 1.65 1.65 0 0 0 14 20.85 V 21 A 2 2 0 0 1 10 21 V 20.9 A 1.65 1.65 0 0 0 8.92 19.38 A 1.65 1.65 0 0 0 7.1 19.71 L 7.04 19.77 A 2 2 0 0 1 4.21 16.94 L 4.27 16.88 A 1.65 1.65 0 0 0 4.6 15.06 A 1.65 1.65 0 0 0 3.09 14 H 3 A 2 2 0 0 1 3 10 H 3.09 A 1.65 1.65 0 0 0 4.6 8.92 A 1.65 1.65 0 0 0 4.27 7.1 L 4.21 7.04 A 2 2 0 0 1 7.04 4.21 L 7.1 4.27 A 1.65 1.65 0 0 0 8.92 4.6 H 9 A 1.65 1.65 0 0 0 10 3.09 V 3 A 2 2 0 0 1 14 3 V 3.09 A 1.65 1.65 0 0 0 15.08 4.6 A 1.65 1.65 0 0 0 16.9 4.27 L 16.96 4.21 A 2 2 0 0 1 19.79 7.04 L 19.73 7.1 A 1.65 1.65 0 0 0 19.4 8.92 V 9 A 1.65 1.65 0 0 0 20.91 10 H 21 A 2 2 0 0 1 21 14 H 20.91 A 1.65 1.65 0 0 0 19.4 15 Z",
        "chevron-up" => "M 18 15 L 12 9 L 6 15",
        "chevron-down" => "M 6 9 L 12 15 L 18 9",
        "chevron-left" => "M 15 18 L 9 12 L 15 6",
        "chevron-right" => "M 9 18 L 15 12 L 9 6",
        "brush" => "M 9.06 11.9 L 17.13 3.83 A 2.12 2.12 0 0 1 20.17 6.87 L 12.1 14.94 M 7.07 14.94 C 5.4 14.94 4 16.3 4 18 C 4 19.3 2.8 20 2 20 C 2.9 21.2 4.5 22 6.5 22 C 9 22 11 20 11 17.5 C 11 16 9.3 14.94 7.07 14.94 Z",
        "eraser" => "M 7 21 H 20 M 5.4 11.6 L 13.4 3.6 A 2 2 0 0 1 16.2 3.6 L 20.4 7.8 A 2 2 0 0 1 20.4 10.6 L 11 20 H 6.6 L 3.6 17 A 2 2 0 0 1 3.6 14.2 Z M 8 9 L 15 16",
        "crop" => "M 6 2 V 16 A 2 2 0 0 0 8 18 H 22 M 18 22 V 8 A 2 2 0 0 0 16 6 H 2",
        "layers" => "M 12 2 L 2 7 L 12 12 L 22 7 Z M 2 17 L 12 22 L 22 17 M 2 12 L 12 17 L 22 12",
        "image" => "M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z M 7 9 A 2 2 0 1 0 11 9 A 2 2 0 1 0 7 9 Z M 21 15 L 16 10 L 5 21",
        "wand" => "M 15 4 V 2 M 15 16 V 14 M 8 9 H 10 M 20 9 H 22 M 17.8 11.8 L 19 13 M 17.8 6.2 L 19 5 M 3 21 L 12 12 M 12.2 6.2 L 11 5",
        "check" => "M 20 6 L 9 17 L 4 12",
        "x" => "M 18 6 L 6 18 M 6 6 L 18 18",
        "bookmark" => "M 19 21 L 12 16 L 5 21 V 5 A 2 2 0 0 1 7 3 H 17 A 2 2 0 0 1 19 5 Z",
        "columns" => "M 4 3 H 20 A 2 2 0 0 1 22 5 V 19 A 2 2 0 0 1 20 21 H 4 A 2 2 0 0 1 2 19 V 5 A 2 2 0 0 1 4 3 Z M 12 3 V 21",
        "grid" => "M 3 3 H 10 V 10 H 3 Z M 14 3 H 21 V 10 H 14 Z M 14 14 H 21 V 21 H 14 Z M 3 14 H 10 V 21 H 3 Z",
        "command" => "M 15 6 V 18 A 3 3 0 1 0 18 15 H 6 A 3 3 0 1 0 9 18 V 6 A 3 3 0 1 0 6 9 H 18 A 3 3 0 1 0 15 6 Z",
        "keyboard" => "M 4 4 H 20 A 2 2 0 0 1 22 6 V 18 A 2 2 0 0 1 20 20 H 4 A 2 2 0 0 1 2 18 V 6 A 2 2 0 0 1 4 4 Z M 6 8 H 6.01 M 10 8 H 10.01 M 14 8 H 14.01 M 18 8 H 18.01 M 8 12 H 8.01 M 12 12 H 12.01 M 16 12 H 16.01 M 7 16 H 17",
        "split-left" => "M 4 4 V 20 M 8 8 H 20 M 8 12 H 16 M 8 16 H 20",
        "split-right" => "M 20 4 V 20 M 4 8 H 16 M 8 12 H 16 M 4 16 H 16",
        "flame" => "M 12 2 C 12 2 17 7 17 12.5 A 5 5 0 0 1 7 12.5 C 7 10 8.5 8 8.5 8 C 8.5 8 9.5 10 11 10 C 11.5 7 12 2 12 2 Z",
        "refresh" => "M 3 12 A 9 9 0 0 1 18.36 5.64 L 21 8 M 21 3 V 8 H 16 M 21 12 A 9 9 0 0 1 5.64 18.36 L 3 16 M 3 21 V 16 H 8",
        "diamond" => "M 12 2 L 22 12 L 12 22 L 2 12 Z",
        "radio" => "M 4.9 19.1 C 1 15.2 1 8.8 4.9 4.9 M 7.8 16.2 C 5.5 13.9 5.5 10.1 7.8 7.8 M 16.2 7.8 C 18.5 10.1 18.5 13.9 16.2 16.2 M 19.1 4.9 C 23 8.8 23 15.2 19.1 19.1 M 10 12 A 2 2 0 1 0 14 12 A 2 2 0 1 0 10 12 Z",
        "cpu" => "M 6 4 H 18 A 2 2 0 0 1 20 6 V 18 A 2 2 0 0 1 18 20 H 6 A 2 2 0 0 1 4 18 V 6 A 2 2 0 0 1 6 4 Z M 9 9 H 15 V 15 H 9 Z M 9 1 V 4 M 15 1 V 4 M 9 20 V 23 M 15 20 V 23 M 20 9 H 23 M 20 14 H 23 M 1 9 H 4 M 1 14 H 4",
        "monitor" => "M 4 3 H 20 A 2 2 0 0 1 22 5 V 15 A 2 2 0 0 1 20 17 H 4 A 2 2 0 0 1 2 15 V 5 A 2 2 0 0 1 4 3 Z M 8 21 H 16 M 12 17 V 21",
        "hard-drive" => "M 22 12 H 2 M 5.45 5.11 L 2 12 V 18 A 2 2 0 0 0 4 20 H 20 A 2 2 0 0 0 22 18 V 12 L 18.55 5.11 A 2 2 0 0 0 16.76 4 H 7.24 A 2 2 0 0 0 5.45 5.11 Z M 6 16 H 6.01 M 10 16 H 10.01",
        "folder-plus" => "M 22 19 A 2 2 0 0 1 20 21 H 4 A 2 2 0 0 1 2 19 V 5 A 2 2 0 0 1 4 3 H 9 L 11 6 H 20 A 2 2 0 0 1 22 8 Z M 12 11 V 17 M 9 14 H 15",
        "copy" => "M 10 8 H 20 A 2 2 0 0 1 22 10 V 20 A 2 2 0 0 1 20 22 H 10 A 2 2 0 0 1 8 20 V 10 A 2 2 0 0 1 10 8 Z M 4 16 C 2.9 16 2 15.1 2 14 V 4 C 2 2.9 2.9 2 4 2 H 14 C 15.1 2 16 2.9 16 4",
        "rotate-ccw" => "M 3 12 A 9 9 0 1 0 9 4.5 L 3 8 M 3 3 V 8 H 8",
        "plug" => "M 12 22 V 17 M 9 8 V 2 M 15 8 V 2 M 18 8 V 13 A 4 4 0 0 1 14 17 H 10 A 4 4 0 0 1 6 13 V 8 Z",
        "external-link" => "M 18 13 V 19 A 2 2 0 0 1 16 21 H 5 A 2 2 0 0 1 3 19 V 8 A 2 2 0 0 1 5 6 H 11 M 15 3 H 21 V 9 M 10 14 L 21 3",
        "file-code" => "M 14 2 H 6 A 2 2 0 0 0 4 4 V 20 A 2 2 0 0 0 6 22 H 18 A 2 2 0 0 0 20 20 V 8 Z M 14 2 V 8 H 20 M 10 13 L 8 15 L 10 17 M 14 13 L 16 15 L 14 17",
        "subtitles" => "M 4 5 H 20 A 2 2 0 0 1 22 7 V 17 A 2 2 0 0 1 20 19 H 4 A 2 2 0 0 1 2 17 V 7 A 2 2 0 0 1 4 5 Z M 7 12 H 11 M 15 12 H 17 M 7 15 H 9 M 13 15 H 17",
        "wifi" => "M 5 12.55 A 11 11 0 0 1 19.08 12.55 M 1.42 9 A 16 16 0 0 1 22.58 9 M 8.53 16.11 A 6 6 0 0 1 15.47 16.11 M 12 20 H 12.01",
        "move" => "M 5 9 L 2 12 L 5 15 M 9 5 L 12 2 L 15 5 M 15 19 L 12 22 L 9 19 M 19 9 L 22 12 L 19 15 M 2 12 H 22 M 12 2 V 22",
        "grip" => "M 9 5 H 9.01 M 9 12 H 9.01 M 9 19 H 9.01 M 15 5 H 15.01 M 15 12 H 15.01 M 15 19 H 15.01",
        "star" => "M 12 2 L 15.09 8.26 L 22 9.27 L 17 14.14 L 18.18 21.02 L 12 17.77 L 5.82 21.02 L 7 14.14 L 2 9.27 L 8.91 8.26 Z",
        "share-2" => "M 15 5 A 3 3 0 1 0 21 5 A 3 3 0 1 0 15 5 Z M 3 12 A 3 3 0 1 0 9 12 A 3 3 0 1 0 3 12 Z M 15 19 A 3 3 0 1 0 21 19 A 3 3 0 1 0 15 19 Z M 8.59 13.51 L 15.42 17.49 M 15.41 6.51 L 8.59 10.49",
        "layout" => "M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z M 3 9 H 21 M 9 21 V 9",
        "audio-waveform" => "M 2 13 V 11 M 6 17 V 7 M 10 21 V 3 M 14 16 V 8 M 18 19 V 5 M 22 14 V 10",
        "mic" => "M 12 2 A 3 3 0 0 0 9 5 V 12 A 3 3 0 0 0 15 12 V 5 A 3 3 0 0 0 12 2 Z M 19 10 V 12 A 7 7 0 0 1 5 12 V 10 M 12 19 V 22 M 8 22 H 16",
        "volume-x" => "M 11 5 L 6 9 H 2 V 15 H 6 L 11 19 Z M 22 9 L 16 15 M 16 9 L 22 15",
        "disc" => "M 2 12 A 10 10 0 1 0 22 12 A 10 10 0 1 0 2 12 Z M 9 12 A 3 3 0 1 0 15 12 A 3 3 0 1 0 9 12 Z",
        "shield" => "M 12 22 C 12 22 20 18 20 12 V 5 L 12 2 L 4 5 V 12 C 4 18 12 22 12 22 Z",
        "smartphone" => "M 7 2 H 17 A 2 2 0 0 1 19 4 V 20 A 2 2 0 0 1 17 22 H 7 A 2 2 0 0 1 5 20 V 4 A 2 2 0 0 1 7 2 Z M 12 18 H 12.01",
        "arrow-up" => "M 12 19 V 5 M 5 12 L 12 5 L 19 12",
        "arrow-down" => "M 12 5 V 19 M 19 12 L 12 19 L 5 12",
        "heart" => "M 20.84 4.61 A 5.5 5.5 0 0 0 13.06 4.61 L 12 5.67 L 10.94 4.61 A 5.5 5.5 0 0 0 3.16 12.39 L 12 21.23 L 20.84 12.39 A 5.5 5.5 0 0 0 20.84 4.61 Z",
        "clock" => "M 2 12 A 10 10 0 1 0 22 12 A 10 10 0 1 0 2 12 Z M 12 6 V 12 L 16 14",
        "library" => "M 16 6 L 20 20 M 12 6 V 20 M 8 8 V 20 M 4 4 V 20",
        "activity" => "M 22 12 H 18 L 15 21 L 9 3 L 6 12 H 2",
        "square" => "M 5 5 H 19 V 19 H 5 Z",
        "circle" => "M 4 12 A 8 8 0 1 0 20 12 A 8 8 0 1 0 4 12 Z",
        "link" => "M 10 13 A 5 5 0 0 0 17.54 13.54 L 20.54 10.54 A 5 5 0 0 0 13.47 3.47 L 11.75 5.18 M 14 11 A 5 5 0 0 0 6.46 10.46 L 3.46 13.46 A 5 5 0 0 0 10.53 20.53 L 12.24 18.82",
        _ => "M 6 12 A 6 6 0 1 0 18 12 A 6 6 0 1 0 6 12 Z"
    };
}
