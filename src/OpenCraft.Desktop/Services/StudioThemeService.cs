using Avalonia;
using Avalonia.Media;
using SkiaSharp;

namespace OpenCraft.Desktop.Services;

public sealed record StudioThemeDefinition(
    string Id,
    string DisplayName,
    Color Accent,
    Color AccentLight,
    Color AccentDark,
    Color AccentTint,
    Color OnAccent,
    Color HeroEnd);

/// <summary>
/// Dynamic live RGB Theme Engine mixing Apple Silicon obsidian glass, Samsung One UI clarity,
/// DaVinci Resolve Pro density, CapCut speed, Adobe/Clipchamp polish.
/// Default: Crimson Pro (Red #FF2D46) + 1-click Cyber Blue (#2D8CFF), Emerald RGB (#10E88A), Neon Cyan (#00D1E0), or Custom RGB.
/// </summary>
public static class StudioThemeService
{
    public static IReadOnlyList<StudioThemeDefinition> Presets { get; } =
    [
        new("Crimson", "Rouge Crimson",
            Color.Parse("#FF2D46"), Color.Parse("#FF5C70"), Color.Parse("#CC1930"),
            Color.Parse("#2D1017"), Color.Parse("#FFFFFF"), Color.Parse("#8B1E4B")),
        new("CyberBlue", "Bleu Pro",
            Color.Parse("#2D8CFF"), Color.Parse("#60ABFF"), Color.Parse("#196AD6"),
            Color.Parse("#0F2138"), Color.Parse("#FFFFFF"), Color.Parse("#4F46E5")),
        new("EmeraldRgb", "Vert RGB",
            Color.Parse("#10E88A"), Color.Parse("#4CF2A9"), Color.Parse("#09B368"),
            Color.Parse("#0D2B20"), Color.Parse("#06100B"), Color.Parse("#0EA5E9")),
        new("NeonCyan", "Cyan Studio",
            Color.Parse("#00D1E0"), Color.Parse("#42E4F0"), Color.Parse("#009CA8"),
            Color.Parse("#0F2A34"), Color.Parse("#070A0F"), Color.Parse("#7C3AED"))
    ];

    public static Color CurrentAccentColor { get; private set; } = Color.Parse("#FF2D46");
    public static SKColor CurrentSkAccent => new(CurrentAccentColor.R, CurrentAccentColor.G, CurrentAccentColor.B, 255);
    public static string CurrentPresetId { get; private set; } = "Crimson";
    public static event EventHandler? ThemeChanged;

    public static void ApplyPreset(string presetId, byte customR = 255, byte customG = 45, byte customB = 70)
    {
        StudioThemeDefinition def;
        if (string.Equals(presetId, "CustomRgb", StringComparison.OrdinalIgnoreCase))
        {
            def = BuildCustom(customR, customG, customB);
        }
        else
        {
            def = Presets.FirstOrDefault(p => p.Id.Equals(presetId, StringComparison.OrdinalIgnoreCase)) ?? Presets[0];
        }

        CurrentPresetId = def.Id;
        CurrentAccentColor = def.Accent;

        var app = Application.Current;
        if (app != null)
        {
            app.Resources["SystemAccentColor"] = def.Accent;
            app.Resources["SystemAccentColorLight1"] = def.AccentLight;
            app.Resources["SystemAccentColorLight2"] = def.AccentLight;
            app.Resources["SystemAccentColorDark1"] = def.AccentDark;

            app.Resources["AccentBrush"] = new SolidColorBrush(def.Accent);
            app.Resources["AccentLightBrush"] = new SolidColorBrush(def.AccentLight);
            app.Resources["AccentDarkBrush"] = new SolidColorBrush(def.AccentDark);
            app.Resources["AccentTintBrush"] = new SolidColorBrush(def.AccentTint);
            app.Resources["AccentOnBrush"] = new SolidColorBrush(def.OnAccent);
            app.Resources["HeroGradientBrush"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(def.Accent, 0),
                    new GradientStop(def.HeroEnd, 1)
                }
            };

            app.Resources["SliderTrackValueFill"] = new SolidColorBrush(def.Accent);
            app.Resources["SliderTrackValueFillPointerOver"] = new SolidColorBrush(def.AccentLight);
            app.Resources["SliderTrackValueFillPressed"] = new SolidColorBrush(def.AccentDark);
            app.Resources["SliderThumbBackground"] = new SolidColorBrush(def.Accent);
            app.Resources["SliderThumbBackgroundPointerOver"] = new SolidColorBrush(def.AccentLight);
            app.Resources["SliderThumbBackgroundPressed"] = new SolidColorBrush(def.AccentDark);
            app.Resources["TabItemHeaderSelectedPipeFill"] = new SolidColorBrush(def.Accent);
            app.Resources["CheckBoxCheckBackgroundFillChecked"] = new SolidColorBrush(def.Accent);
            app.Resources["CheckBoxCheckBackgroundFillCheckedPointerOver"] = new SolidColorBrush(def.AccentLight);
            app.Resources["CheckBoxCheckGlyphForegroundChecked"] = new SolidColorBrush(def.OnAccent);
        }

        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    public static StudioThemeDefinition BuildCustom(byte r, byte g, byte b)
    {
        var accent = Color.FromRgb(r, g, b);
        var light = Color.FromRgb((byte)Math.Min(255, r + 42), (byte)Math.Min(255, g + 42), (byte)Math.Min(255, b + 42));
        var dark = Color.FromRgb((byte)(r * 0.78), (byte)(g * 0.78), (byte)(b * 0.78));
        var tint = Color.FromRgb((byte)(12 + r * 0.14), (byte)(14 + g * 0.14), (byte)(20 + b * 0.14));
        double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
        var onAccent = luma > 155 ? Color.Parse("#080A0F") : Color.Parse("#FFFFFF");
        var heroEnd = Color.FromRgb((byte)Math.Clamp((r + 90) % 255, 45, 220), (byte)Math.Clamp(g * 0.55, 25, 190), (byte)Math.Clamp(b * 0.9 + 55, 60, 235));
        return new("CustomRgb", "RGB Perso", accent, light, dark, tint, onAccent, heroEnd);
    }
}
