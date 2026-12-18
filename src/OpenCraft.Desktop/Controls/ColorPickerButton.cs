using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace OpenCraft.Desktop.Controls;

/// <summary>Cercle chromatique (anneau de teinte + carrÃ© saturation/luminositÃ©).</summary>
public sealed class ColorWheelPicker : Control
{
    public static readonly StyledProperty<Color> SelectedColorProperty =
        AvaloniaProperty.Register<ColorWheelPicker, Color>(nameof(SelectedColor), Color.FromRgb(0, 198, 215), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    private double _h, _s = 1, _v = 1;
    private enum Drag { None, Ring, Square }
    private Drag _drag;
    private bool _internal;

    public Color SelectedColor
    {
        get => GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, value);
    }

    public event EventHandler<Color>? ColorEdited;

    static ColorWheelPicker()
    {
        AffectsRender<ColorWheelPicker>(SelectedColorProperty);
        SelectedColorProperty.Changed.AddClassHandler<ColorWheelPicker>((c, _) => c.OnColorChangedExternally());
    }

    public ColorWheelPicker()
    {
        Width = 188;
        Height = 188;
        Cursor = new Cursor(StandardCursorType.Cross);
        ToHsv(SelectedColor, out _h, out _s, out _v);
    }

    private void OnColorChangedExternally()
    {
        if (_internal) return;
        ToHsv(SelectedColor, out double h, out double s, out double v);
        if (s > 0.001 && v > 0.001) _h = h;
        _s = s;
        _v = v;
    }

    private double Outer => Math.Min(Bounds.Width, Bounds.Height) / 2 - 2;
    private double Inner => Outer - 20;
    private Point Center => new(Bounds.Width / 2, Bounds.Height / 2);
    private double SqHalf => Inner * 0.70;

    public override void Render(DrawingContext ctx)
    {
        var c = Center;
        double ro = Outer, ri = Inner;
        if (ro < 20) return;

        var stops = new GradientStops();
        for (int i = 0; i <= 12; i++)
            stops.Add(new GradientStop(FromHsv(i * 30.0, 1, 1), i / 12.0));
        var conic = new ConicGradientBrush { Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative), Angle = 90, GradientStops = stops };

        var ring = new EllipseGeometry(new Rect(c.X - (ro + ri) / 2, c.Y - (ro + ri) / 2, ro + ri, ro + ri));
        ctx.DrawGeometry(null, new Pen(conic, ro - ri), ring);

        // square SV
        double sh = SqHalf;
        var sq = new Rect(c.X - sh, c.Y - sh, sh * 2, sh * 2);
        var hue = FromHsv(_h, 1, 1);
        ctx.DrawRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(hue, 1) }
        }, null, sq, 6, 6);
        ctx.DrawRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Colors.Black, 1) }
        }, null, sq, 6, 6);
        ctx.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1), sq, 6, 6);

        // ring handle
        double mid = (ro + ri) / 2;
        double a = (_h - 90) * Math.PI / 180.0;
        var hp = new Point(c.X + Math.Cos(a) * mid, c.Y + Math.Sin(a) * mid);
        DrawHandle(ctx, hp, FromHsv(_h, 1, 1));

        // square handle
        var sp = new Point(sq.Left + _s * sq.Width, sq.Top + (1 - _v) * sq.Height);
        DrawHandle(ctx, sp, FromHsv(_h, _s, _v));
    }

    private static void DrawHandle(DrawingContext ctx, Point p, Color fill)
    {
        ctx.DrawEllipse(new SolidColorBrush(fill), new Pen(Brushes.White, 2.2), p, 7.5, 7.5);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), 1), p, 9.6, 9.6);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        var c = Center;
        double dist = Math.Sqrt((p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y));
        if (dist >= Inner - 2 && dist <= Outer + 6) _drag = Drag.Ring;
        else if (Math.Abs(p.X - c.X) <= SqHalf + 8 && Math.Abs(p.Y - c.Y) <= SqHalf + 8) _drag = Drag.Square;
        else return;
        e.Pointer.Capture(this);
        e.Handled = true;
        Apply(p);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag != Drag.None) Apply(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag != Drag.None)
        {
            _drag = Drag.None;
            e.Pointer.Capture(null);
        }
    }

    private void Apply(Point p)
    {
        var c = Center;
        if (_drag == Drag.Ring)
        {
            double ang = Math.Atan2(p.Y - c.Y, p.X - c.X) * 180.0 / Math.PI + 90.0;
            _h = (ang % 360.0 + 360.0) % 360.0;
        }
        else if (_drag == Drag.Square)
        {
            double sh = SqHalf;
            _s = Math.Clamp((p.X - (c.X - sh)) / (sh * 2), 0, 1);
            _v = 1 - Math.Clamp((p.Y - (c.Y - sh)) / (sh * 2), 0, 1);
        }
        Commit();
    }

    public void SetHsv(double h, double s, double v)
    {
        _h = h; _s = s; _v = v;
        Commit();
    }

    private void Commit()
    {
        _internal = true;
        var col = FromHsv(_h, _s, _v);
        SelectedColor = col;
        _internal = false;
        ColorEdited?.Invoke(this, col);
        InvalidateVisual();
    }

    public static Color FromHsv(double h, double s, double v)
    {
        h = (h % 360.0 + 360.0) % 360.0;
        double c = v * s, x = c * (1 - Math.Abs(h / 60.0 % 2 - 1)), m = v - c;
        double r, g, b;
        if (h < 60) (r, g, b) = (c, x, 0);
        else if (h < 120) (r, g, b) = (x, c, 0);
        else if (h < 180) (r, g, b) = (0, c, x);
        else if (h < 240) (r, g, b) = (0, x, c);
        else if (h < 300) (r, g, b) = (x, 0, c);
        else (r, g, b) = (c, 0, x);
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static void ToHsv(Color col, out double h, out double s, out double v)
    {
        double r = col.R / 255.0, g = col.G / 255.0, b = col.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        v = max;
        s = max <= 0 ? 0 : d / max;
        if (d <= 1e-9) h = 0;
        else if (max == r) h = 60 * (((g - b) / d) % 6);
        else if (max == g) h = 60 * ((b - r) / d + 2);
        else h = 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
    }
}

/// <summary>
/// Pastille couleur qui ouvre un cercle chromatique + champ HEX + pastilles rapides.
/// Lier <see cref="Hex"/> (chaÃ®ne "#RRGGBB") ou <see cref="SelectedColor"/> en TwoWay.
/// </summary>
public sealed class ColorPickerButton : Button
{
    public static readonly StyledProperty<Color> SelectedColorProperty =
        AvaloniaProperty.Register<ColorPickerButton, Color>(nameof(SelectedColor), Color.FromRgb(0, 198, 215), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<string> HexProperty =
        AvaloniaProperty.Register<ColorPickerButton, string>(nameof(Hex), "#00C6D7", defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<double> SwatchSizeProperty =
        AvaloniaProperty.Register<ColorPickerButton, double>(nameof(SwatchSize), 24);

    private static readonly string[] Quick =
    [
        "#FFFFFF", "#000000", "#FF2D46", "#FF8A00", "#FFD60A", "#34C759",
        "#00D1E0", "#2D8CFF", "#7C3AED", "#FF4FD8", "#8E8E93", "#F5E6C8"
    ];

    private readonly Border _swatch = new() { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1.5), BorderBrush = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)) };
    private readonly ColorWheelPicker _wheel = new();
    private readonly TextBox _hexBox = new() { MinWidth = 96, FontSize = 12, PlaceholderText = "#RRGGBB" };
    private readonly Border _preview = new() { CornerRadius = new CornerRadius(6), Width = 26, Height = 26 };
    private bool _sync;

    public Color SelectedColor
    {
        get => GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, value);
    }

    public string Hex
    {
        get => GetValue(HexProperty);
        set => SetValue(HexProperty, value);
    }

    public double SwatchSize
    {
        get => GetValue(SwatchSizeProperty);
        set => SetValue(SwatchSizeProperty, value);
    }

    static ColorPickerButton()
    {
        SelectedColorProperty.Changed.AddClassHandler<ColorPickerButton>((b, _) => b.OnSelectedChanged());
        HexProperty.Changed.AddClassHandler<ColorPickerButton>((b, _) => b.OnHexChanged());
        SwatchSizeProperty.Changed.AddClassHandler<ColorPickerButton>((b, _) => b.UpdateSwatch());
    }

    public ColorPickerButton()
    {
        Padding = new Thickness(2);
        Background = Brushes.Transparent;
        BorderThickness = new Thickness(0);
        MinWidth = 0;
        MinHeight = 0;
        Content = _swatch;
        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, "Choisir une couleur (cercle chromatique)");
        UpdateSwatch();
        Flyout = BuildFlyout();
    }

    private Flyout BuildFlyout()
    {
        var quick = new WrapPanel { MaxWidth = 188, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var hex in Quick)
        {
            var col = Color.Parse(hex);
            var dot = new Button
            {
                Width = 24, Height = 24, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(2),
                CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(col),
                BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), BorderThickness = new Thickness(1)
            };
            dot.Click += (_, _) => SetColor(col);
            quick.Children.Add(dot);
        }

        _wheel.ColorEdited += (_, c) => SetColor(c, fromWheel: true);
        _hexBox.TextChanged += (_, _) =>
        {
            if (_sync) return;
            var t = _hexBox.Text?.Trim() ?? "";
            if (!t.StartsWith('#')) t = "#" + t;
            if (t.Length is 7 or 9 && Color.TryParse(t, out var c))
                SetColor(c, fromHex: true);
        };

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        row.Children.Add(_preview);
        row.Children.Add(_hexBox);

        var root = new StackPanel { Width = 200, Margin = new Thickness(6) };
        root.Children.Add(_wheel);
        root.Children.Add(row);
        root.Children.Add(quick);

        return new Flyout { Content = root, Placement = PlacementMode.BottomEdgeAlignedLeft };
    }

    private void SetColor(Color c, bool fromWheel = false, bool fromHex = false)
    {
        _sync = true;
        SelectedColor = Color.FromRgb(c.R, c.G, c.B);
        if (!fromWheel) _wheel.SelectedColor = SelectedColor;
        _sync = false;
        SyncVisuals(updateHexBox: !fromHex);
    }

    private void OnSelectedChanged()
    {
        if (_sync) { UpdateSwatch(); return; }
        _sync = true;
        Hex = ToHex(SelectedColor);
        _wheel.SelectedColor = SelectedColor;
        _sync = false;
        SyncVisuals(true);
    }

    private void OnHexChanged()
    {
        if (_sync) return;
        if (!string.IsNullOrWhiteSpace(Hex) && Color.TryParse(Hex, out var c))
        {
            _sync = true;
            SelectedColor = Color.FromRgb(c.R, c.G, c.B);
            _wheel.SelectedColor = SelectedColor;
            _sync = false;
            SyncVisuals(true);
        }
    }

    private void SyncVisuals(bool updateHexBox)
    {
        string hex = ToHex(SelectedColor);
        if (!string.Equals(Hex, hex, StringComparison.OrdinalIgnoreCase))
        {
            bool prev = _sync;
            _sync = true;
            Hex = hex;
            _sync = prev;
        }
        if (updateHexBox)
        {
            bool prev = _sync;
            _sync = true;
            _hexBox.Text = hex;
            _sync = prev;
        }
        UpdateSwatch();
    }

    private void UpdateSwatch()
    {
        _swatch.Width = SwatchSize;
        _swatch.Height = SwatchSize;
        _swatch.CornerRadius = new CornerRadius(SwatchSize / 2);
        _swatch.Background = new SolidColorBrush(SelectedColor);
        _preview.Background = new SolidColorBrush(SelectedColor);
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
