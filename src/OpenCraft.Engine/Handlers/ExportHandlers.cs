using OpenCraft.Core;
using OpenCraft.Engine.Commands;

namespace OpenCraft.Engine.Handlers;

internal static class ExportHandlers
{
    public static void Register(CommandRegistry registry)
    {
        registry.Register(
            "export.frame_png",
            "export",
            "Exporte une image PNG de la timeline à l'instant spécifié (ou tête de lecture).",
            """{"type":"object","required":["outputPath"],"properties":{"outputPath":{"type":"string"},"timeSeconds":{"type":"number"},"width":{"type":"integer"},"height":{"type":"integer"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                if (session.RenderExportService == null)
                    return CommandResult.Fail("Service de rendu non enregistré.");

                string? outPath = args.GetString("outputPath");
                if (string.IsNullOrWhiteSpace(outPath))
                    return CommandResult.Fail("Paramètre 'outputPath' requis.");

                double t = args.GetDouble("timeSeconds") ?? session.Project.Timeline.PlayheadSeconds;
                int? w = args.GetInt("width");
                int? h = args.GetInt("height");
                var res = session.RenderExportService.ExportTimelineFramePng(session.Project, t, outPath, w, h);
                return res.Success
                    ? CommandResult.Ok(res.Message, new { res.OutputPath, res.BytesWritten })
                    : CommandResult.Fail(res.Message);
            });

        registry.Register(
            "export.photo",
            "export",
            "Exporte le document photo actif en PNG, JPEG ou WebP.",
            """{"type":"object","required":["outputPath"],"properties":{"outputPath":{"type":"string"},"documentId":{"type":"string"},"format":{"type":"string","enum":["Png","Jpeg","WebP"]},"quality":{"type":"integer"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                if (session.RenderExportService == null)
                    return CommandResult.Fail("Service de rendu non enregistré.");

                string? outPath = args.GetString("outputPath");
                if (string.IsNullOrWhiteSpace(outPath))
                    return CommandResult.Fail("Paramètre 'outputPath' requis.");

                var fmt = Enum.TryParse<ExportFormat>(args.GetString("format"), true, out var parsed)
                    ? parsed
                    : ExportFormat.Png;
                int quality = Math.Clamp(args.GetInt("quality") ?? 95, 1, 100);
                var res = session.RenderExportService.ExportPhoto(session.Project, args.GetString("documentId"), outPath, fmt, quality);
                return res.Success
                    ? CommandResult.Ok(res.Message, new { res.OutputPath, res.BytesWritten })
                    : CommandResult.Fail(res.Message);
            });

        registry.Register(
            "export.video",
            "export",
            "Lance le rendu vidéo (MP4/MOV/WebM via FFmpeg ou Séquence PNG native).",
            """{"type":"object","properties":{"outputPath":{"type":"string"},"format":{"type":"string","enum":["Mp4","Mov","WebM","PngSequence","Png","Jpeg","WebP"]},"width":{"type":"integer"},"height":{"type":"integer"},"fps":{"type":"number"},"bitrateKbps":{"type":"integer"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                if (session.RenderExportService == null)
                    return CommandResult.Fail("Service de rendu non enregistré.");

                var settings = session.Project.ExportSettings.Clone();
                if (args.GetString("outputPath") is { } op) settings.OutputPath = op;
                if (Enum.TryParse<ExportFormat>(args.GetString("format"), true, out var fmt)) settings.Format = fmt;
                if (args.GetInt("width") is { } w) settings.Width = Math.Clamp(w, 64, 7680);
                if (args.GetInt("height") is { } h) settings.Height = Math.Clamp(h, 64, 4320);
                if (args.GetDouble("fps") is { } fps) settings.Fps = Math.Clamp(fps, 1, 120);
                if (args.GetInt("bitrateKbps") is { } br) settings.BitrateKbps = Math.Clamp(br, 500, 200000);

                var res = session.RenderExportService.ExportVideoAsync(session.Project, settings).GetAwaiter().GetResult();
                return res.Success
                    ? CommandResult.Ok(res.Message, new { res.OutputPath, res.BytesWritten })
                    : CommandResult.Fail(res.Message);
            });
    }
}
