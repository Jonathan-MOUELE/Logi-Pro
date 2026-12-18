using OpenCraft.Core.Color;

namespace OpenCraft.Core.Photo;

/// <summary>
/// One-click photo looks shared by Photo Studio commands and gallery thumbnails.
/// </summary>
public static class PhotoFilterPresets
{
    public static string GetDisplayName(PhotoFilterPreset preset) => preset switch
    {
        PhotoFilterPreset.StudioPortrait => "Portrait Studio",
        PhotoFilterPreset.GoldenHour => "Heure Dorée",
        PhotoFilterPreset.CinemaTeal => "Cinéma Teal",
        PhotoFilterPreset.EditorialBw => "Noir & Blanc",
        PhotoFilterPreset.UrbanNeon => "Néon Urbain",
        _ => "Naturel"
    };

    public static void Apply(ColorGradeSettings g, PhotoFilterPreset preset)
    {
        g.Reset();
        switch (preset)
        {
            case PhotoFilterPreset.StudioPortrait:
                g.Exposure = 0.15f; g.Contrast = 0.12f; g.Highlights = -0.15f; g.Shadows = 0.18f;
                g.Temperature = 6f; g.Vibrance = 0.18f; g.VignetteAmount = 0.22f;
                break;
            case PhotoFilterPreset.GoldenHour:
                g.Exposure = 0.1f; g.Temperature = 24f; g.Tint = 4f; g.Contrast = 0.14f;
                g.Saturation = 1.12f; g.LutId = BuiltInLuts.Kodak2383Id; g.LutIntensity = 0.65f;
                break;
            case PhotoFilterPreset.CinemaTeal:
                g.Contrast = 0.18f; g.LutId = BuiltInLuts.TealOrangeId; g.LutIntensity = 0.85f; g.VignetteAmount = 0.3f;
                break;
            case PhotoFilterPreset.EditorialBw:
                g.Contrast = 0.25f; g.LutId = BuiltInLuts.NoirBwId; g.LutIntensity = 1.0f; g.FilmGrainAmount = 0.25f;
                break;
            case PhotoFilterPreset.UrbanNeon:
                g.Contrast = 0.22f; g.Highlights = -0.1f; g.LutId = BuiltInLuts.NeonCyberId; g.LutIntensity = 0.85f;
                break;
        }
    }
}
