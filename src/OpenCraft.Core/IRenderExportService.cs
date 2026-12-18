namespace OpenCraft.Core;

public sealed record ExportExecutionResult(bool Success, string Message, string? OutputPath = null, long BytesWritten = 0);

/// <summary>
/// Abstraction implemented by OpenCraft.Rendering so headless Engine/CLI/MCP commands can trigger renders without violating layer dependencies.
/// </summary>
public interface IRenderExportService
{
    ExportExecutionResult ExportTimelineFramePng(ProjectDocument project, double timeSeconds, string outputPath, int? width = null, int? height = null);
    ExportExecutionResult ExportPhoto(ProjectDocument project, string? documentId, string outputPath, ExportFormat format, int quality = 95);
    Task<ExportExecutionResult> ExportVideoAsync(ProjectDocument project, ExportSettings settings, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
}
