using OpenCraft.Core.Photo;
using OpenCraft.Core.Timeline;

namespace OpenCraft.Core;

public enum ExportFormat
{
    Mp4,
    Mov,
    WebM,
    Png,
    Jpeg,
    WebP,
    PngSequence
}

public sealed class ExportSettings
{
    public string OutputPath { get; set; } = "opencraft_render.mp4";
    public ExportFormat Format { get; set; } = ExportFormat.Mp4;
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public double Fps { get; set; } = 30.0;
    public string VideoCodec { get; set; } = "libx264";
    public int BitrateKbps { get; set; } = 18000;
    public int Quality { get; set; } = 95;
    public double? StartSeconds { get; set; }
    public double? EndSeconds { get; set; }

    public ExportSettings Clone() => new()
    {
        OutputPath = OutputPath,
        Format = Format,
        Width = Width,
        Height = Height,
        Fps = Fps,
        VideoCodec = VideoCodec,
        BitrateKbps = BitrateKbps,
        Quality = Quality,
        StartSeconds = StartSeconds,
        EndSeconds = EndSeconds
    };
}

public sealed class ProjectDocument
{
    public string SchemaVersion { get; set; } = "1.0";
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Nouveau Projet OpenCraft";
    public string? FilePath { get; set; }
    public List<MediaAsset> MediaBin { get; set; } = [];
    public TimelineModel Timeline { get; set; } = new();
    public List<PhotoDocument> PhotoDocuments { get; set; } = [];
    public string? ActivePhotoDocumentId { get; set; }
    public ExportSettings ExportSettings { get; set; } = new();
    public List<string> CustomLutPaths { get; set; } = [];

    public PhotoDocument? GetActivePhotoDocument() =>
        PhotoDocuments.FirstOrDefault(d => d.Id == ActivePhotoDocumentId) ?? PhotoDocuments.FirstOrDefault();

    public ProjectDocument Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        Id = Id,
        Name = Name,
        FilePath = FilePath,
        MediaBin = MediaBin.Select(m => m.Clone()).ToList(),
        Timeline = Timeline.Clone(),
        PhotoDocuments = PhotoDocuments.Select(p => p.Clone()).ToList(),
        ActivePhotoDocumentId = ActivePhotoDocumentId,
        ExportSettings = ExportSettings.Clone(),
        CustomLutPaths = [.. CustomLutPaths]
    };
}
