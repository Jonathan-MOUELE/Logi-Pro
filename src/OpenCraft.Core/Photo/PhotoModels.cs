using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;

namespace OpenCraft.Core.Photo;

public enum PhotoFilterPreset
{
    Natural,
    StudioPortrait,
    GoldenHour,
    CinemaTeal,
    EditorialBw,
    UrbanNeon
}

public enum PhotoLayerKind
{
    Raster,
    Image,
    Text,
    Adjustment,
    Shape
}

public sealed class StrokePoint
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Pressure { get; set; } = 1.0f;

    public StrokePoint() { }

    public StrokePoint(float x, float y, float pressure = 1.0f)
    {
        X = x;
        Y = y;
        Pressure = Math.Clamp(pressure, 0.05f, 1.0f);
    }

    public StrokePoint Clone() => new(X, Y, Pressure);
}

public sealed class BrushStroke
{
    public string ColorHex { get; set; } = "#FFFFFF";
    public float Size { get; set; } = 24f;
    public float Hardness { get; set; } = 0.8f;
    public float Opacity { get; set; } = 1.0f;
    public bool IsEraser { get; set; }
    public bool OnMask { get; set; }
    public List<StrokePoint> Points { get; set; } = [];

    public BrushStroke Clone() => new()
    {
        ColorHex = ColorHex,
        Size = Size,
        Hardness = Hardness,
        Opacity = Opacity,
        IsEraser = IsEraser,
        OnMask = OnMask,
        Points = Points.Select(p => p.Clone()).ToList()
    };
}

public sealed class PhotoLayer
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Calque";
    public PhotoLayerKind Kind { get; set; } = PhotoLayerKind.Raster;
    public bool Visible { get; set; } = true;
    public bool Locked { get; set; }
    public float Opacity { get; set; } = 1.0f;
    public BlendModeKind BlendMode { get; set; } = BlendModeKind.Normal;
    public float OffsetX { get; set; }
    public float OffsetY { get; set; }
    public float ScaleX { get; set; } = 1.0f;
    public float ScaleY { get; set; } = 1.0f;
    public float RotationDeg { get; set; }

    public string? SourceFilePath { get; set; }
    public string? ProceduralPreset { get; set; }

    // Text layer fields
    public string TextContent { get; set; } = "OpenCraft Studio";
    public string FontFamily { get; set; } = "Segoe UI";
    public float FontSize { get; set; } = 72f;
    public string TextColorHex { get; set; } = "#FFFFFF";
    public TextStyleSettings? TextStyle { get; set; }

    // Shape layer fields
    public string ShapeColorHex { get; set; } = "#E89B3C";

    // Adjustment layer grade
    public ColorGradeSettings AdjustmentGrade { get; set; } = new();

    // Non-destructive mask + raster brush strokes
    public bool HasMask { get; set; }
    public bool MaskEnabled { get; set; } = true;
    public List<BrushStroke> Strokes { get; set; } = [];

    public PhotoLayer Clone() => new()
    {
        Id = Id,
        Name = Name,
        Kind = Kind,
        Visible = Visible,
        Locked = Locked,
        Opacity = Opacity,
        BlendMode = BlendMode,
        OffsetX = OffsetX,
        OffsetY = OffsetY,
        ScaleX = ScaleX,
        ScaleY = ScaleY,
        RotationDeg = RotationDeg,
        SourceFilePath = SourceFilePath,
        ProceduralPreset = ProceduralPreset,
        TextContent = TextContent,
        FontFamily = FontFamily,
        FontSize = FontSize,
        TextColorHex = TextColorHex,
        TextStyle = TextStyle?.Clone(),
        ShapeColorHex = ShapeColorHex,
        AdjustmentGrade = AdjustmentGrade.Clone(),
        HasMask = HasMask,
        MaskEnabled = MaskEnabled,
        Strokes = Strokes.Select(s => s.Clone()).ToList()
    };
}

public sealed class CropRect
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }

    public CropRect() { }

    public CropRect(float x, float y, float width, float height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public CropRect Clone() => new(X, Y, Width, Height);
}

public sealed class PhotoDocument
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Composition Photo";
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public string BackgroundHex { get; set; } = "#181B22";
    public List<PhotoLayer> Layers { get; set; } = [];
    public string? ActiveLayerId { get; set; }
    public CropRect? Crop { get; set; }
    public ColorGradeSettings MasterGrade { get; set; } = new();
    public List<EffectNode> Effects { get; set; } = [];

    public PhotoLayer? GetActiveLayer() =>
        Layers.FirstOrDefault(l => l.Id == ActiveLayerId) ?? Layers.LastOrDefault();

    public PhotoDocument Clone() => new()
    {
        Id = Id,
        Name = Name,
        Width = Width,
        Height = Height,
        BackgroundHex = BackgroundHex,
        Layers = Layers.Select(l => l.Clone()).ToList(),
        ActiveLayerId = ActiveLayerId,
        Crop = Crop?.Clone(),
        MasterGrade = MasterGrade.Clone(),
        Effects = Effects.Select(e => e.Clone()).ToList()
    };
}
