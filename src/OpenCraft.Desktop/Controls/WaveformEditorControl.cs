using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using OpenCraft.Desktop.Services;

namespace OpenCraft.Desktop.Controls;

/// <summary>
/// Interactive waveform viewer with selection range drag, playhead scrub, zoom, and live theme accents.
/// </summary>
public sealed class WaveformEditorControl : Control
{
    public static readonly StyledProperty<(float Min, float Max)[]?> PeaksProperty =
        AvaloniaProperty.Register<WaveformEditorControl, (float Min, float Max)[]?>(nameof(Peaks));

    public static readonly StyledProperty<double> DurationSecondsProperty =
        AvaloniaProperty.Register<WaveformEditorControl, double>(nameof(DurationSeconds), 1.0);

    public static readonly StyledProperty<double> PlayheadSecondsProperty =
        AvaloniaProperty.Register<WaveformEditorControl, double>(nameof(PlayheadSeconds), 0.0);

    public static readonly StyledProperty<double> SelectionStartProperty =
        AvaloniaProperty.Register<WaveformEditorControl, double>(nameof(SelectionStart), 0.0);

    public static readonly StyledProperty<double> SelectionEndProperty =
        AvaloniaProperty.Register<WaveformEditorControl, double>(nameof(SelectionEnd), 0.0);

    private bool _selecting;
    private double _anchorSec;

    public (float Min, float Max)[]? Peaks { get => GetValue(PeaksProperty); set => SetValue(PeaksProperty, value); }
    public double DurationSeconds { get => GetValue(DurationSecondsProperty); set => SetValue(DurationSecondsProperty, value); }
    public double PlayheadSeconds { get => GetValue(PlayheadSecondsProperty); set => SetValue(PlayheadSecondsProperty, value); }
    public double SelectionStart { get => GetValue(SelectionStartProperty); set => SetValue(SelectionStartProperty, value); }
    public double SelectionEnd { get => GetValue(SelectionEndProperty); set => SetValue(SelectionEndProperty, value); }

    public event EventHandler<double>? SeekRequested;
    public event EventHandler<(double Start, double End)>? SelectionChanged;

    static WaveformEditorControl()
    {
        AffectsRender<WaveformEditorControl>(PeaksProperty, DurationSecondsProperty, PlayheadSecondsProperty, SelectionStartProperty, SelectionEndProperty);
    }

    public WaveformEditorControl()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Ibeam);
        StudioThemeService.ThemeChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual);
    }

    private double XToSec(double x) => Math.Clamp(x / Math.Max(1.0, Bounds.Width), 0.0, 1.0) * Math.Max(0.01, DurationSeconds);
    private double SecToX(double sec) => Math.Clamp(sec / Math.Max(0.01, DurationSeconds), 0.0, 1.0) * Bounds.Width;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        double sec = XToSec(e.GetPosition(this).X);
        _selecting = true;
        _anchorSec = sec;
        PlayheadSeconds = sec;
        SelectionStart = sec;
        SelectionEnd = sec;
        SeekRequested?.Invoke(this, sec);
        SelectionChanged?.Invoke(this, (sec, sec));
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_selecting) return;
        double sec = XToSec(e.GetPosition(this).X);
        SelectionStart = Math.Min(_anchorSec, sec);
        SelectionEnd = Math.Max(_anchorSec, sec);
        SelectionChanged?.Invoke(this, (SelectionStart, SelectionEnd));
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_selecting) return;
        _selecting = false;
        e.Pointer.Capture(null);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 4 || h < 4) return;

        var accent = StudioThemeService.CurrentAccentColor;
        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#0B0D14")), new Pen(new SolidColorBrush(Color.Parse("#22283A")), 1), new Rect(0, 0, w, h), 8, 8);

        // Center baseline & grid
        double mid = h * 0.5;
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), 1);
        ctx.DrawLine(gridPen, new Point(0, mid), new Point(w, mid));
        for (int i = 1; i < 8; i++)
            ctx.DrawLine(gridPen, new Point(w * i / 8.0, 0), new Point(w * i / 8.0, h));

        // Selection highlight
        if (SelectionEnd > SelectionStart + 0.005)
        {
            double sx0 = SecToX(SelectionStart), sx1 = SecToX(SelectionEnd);
            ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(55, accent.R, accent.G, accent.B)), null, new Rect(sx0, 0, Math.Max(2, sx1 - sx0), h));
        }

        // Waveform bars
        var peaks = Peaks;
        if (peaks is { Length: > 0 })
        {
            var barBrush = new SolidColorBrush(Color.FromArgb(225, accent.R, accent.G, accent.B));
            var pen = new Pen(barBrush, Math.Max(1.2, w / peaks.Length * 0.72));
            double amp = h * 0.44;
            for (int i = 0; i < peaks.Length; i++)
            {
                double x = (i + 0.5) * w / peaks.Length;
                double y0 = mid - Math.Clamp(peaks[i].Max, 0f, 1f) * amp;
                double y1 = mid - Math.Clamp(peaks[i].Min, -1f, 0f) * amp;
                if (y1 - y0 < 1.5) { y0 = mid - 0.75; y1 = mid + 0.75; }
                ctx.DrawLine(pen, new Point(x, y0), new Point(x, y1));
            }
        }

        // Playhead
        double px = SecToX(PlayheadSeconds);
        ctx.DrawLine(new Pen(Brushes.White, 1.8), new Point(px, 0), new Point(px, h));
    }
}

/// <summary>Real-time 32-band FFT spectrum bar visualizer.</summary>
public sealed class SpectrumVisualizerControl : Control
{
    public static readonly StyledProperty<float[]?> BarsProperty =
        AvaloniaProperty.Register<SpectrumVisualizerControl, float[]?>(nameof(Bars));

    public float[]? Bars { get => GetValue(BarsProperty); set => SetValue(BarsProperty, value); }

    static SpectrumVisualizerControl()
    {
        AffectsRender<SpectrumVisualizerControl>(BarsProperty);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 8 || h < 8) return;
        ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#0B0D14")), new Pen(new SolidColorBrush(Color.Parse("#22283A")), 1), new Rect(0, 0, w, h), 6, 6);
        var bars = Bars;
        if (bars is not { Length: > 0 }) return;
        var accent = StudioThemeService.CurrentAccentColor;
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(accent, 0), new GradientStop(Color.Parse("#38BDF8"), 1) }
        };
        double bw = (w - 8) / bars.Length;
        for (int i = 0; i < bars.Length; i++)
        {
            double bh = Math.Clamp(bars[i], 0.02f, 1f) * (h - 8);
            ctx.DrawRectangle(brush, null, new Rect(4 + i * bw, h - 4 - bh, Math.Max(2, bw - 2), bh), 2, 2);
        }
    }
}
