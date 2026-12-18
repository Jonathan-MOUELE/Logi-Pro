using OpenCraft.Core;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Media;
using SkiaSharp;

namespace OpenCraft.Rendering;

public sealed class RenderingExportService : IRenderExportService
{
    private readonly SkiaFrameCompositor _compositor;

    public RenderingExportService(SkiaFrameCompositor? compositor = null)
    {
        _compositor = compositor ?? new SkiaFrameCompositor();
    }

    public ExportExecutionResult ExportTimelineFramePng(ProjectDocument project, double timeSeconds, string outputPath, int? width = null, int? height = null)
    {
        try
        {
            using var frame = _compositor.RenderTimelineFrame(project, timeSeconds, width, height);
            return SaveEncodedImage(frame, outputPath, ExportFormat.Png, 100);
        }
        catch (Exception ex)
        {
            return new ExportExecutionResult(false, $"Erreur export image timeline : {ex.Message}");
        }
    }

    public ExportExecutionResult ExportPhoto(ProjectDocument project, string? documentId, string outputPath, ExportFormat format, int quality = 95)
    {
        var doc = string.IsNullOrWhiteSpace(documentId)
            ? project.GetActivePhotoDocument()
            : project.PhotoDocuments.FirstOrDefault(d => d.Id == documentId);

        if (doc == null)
            return new ExportExecutionResult(false, "Aucun document Photo actif.");

        try
        {
            using var img = _compositor.RenderPhotoDocument(doc);
            return SaveEncodedImage(img, outputPath, format, quality);
        }
        catch (Exception ex)
        {
            return new ExportExecutionResult(false, $"Erreur export photo : {ex.Message}");
        }
    }

    public Task<ExportExecutionResult> ExportVideoAsync(
        ProjectDocument project,
        ExportSettings settings,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (settings.Format is ExportFormat.Png or ExportFormat.Jpeg or ExportFormat.WebP)
        {
            using var frame = _compositor.RenderTimelineFrame(project, project.Timeline.PlayheadSeconds, settings.Width, settings.Height);
            return Task.FromResult(SaveEncodedImage(frame, settings.OutputPath, settings.Format, settings.Quality));
        }

        return FfmpegBridge.ExportVideoAsync(project, _compositor, settings, progress, cancellationToken);
    }

    private static ExportExecutionResult SaveEncodedImage(SKImage image, string outputPath, ExportFormat format, int quality)
    {
        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var skFormat = format switch
        {
            ExportFormat.Jpeg => SKEncodedImageFormat.Jpeg,
            ExportFormat.WebP => SKEncodedImageFormat.Webp,
            _ => SKEncodedImageFormat.Png
        };

        using var data = image.Encode(skFormat, Math.Clamp(quality, 1, 100));
        if (data == null)
            return new ExportExecutionResult(false, $"Échec d'encodage Skia ({skFormat}).");

        using var fs = File.Create(outputPath);
        data.SaveTo(fs);
        return new ExportExecutionResult(true, $"Image exportée : {outputPath} ({data.Size} octets)", outputPath, data.Size);
    }
}
