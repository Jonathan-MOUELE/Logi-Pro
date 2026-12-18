using OpenCraft.Core.Interchange;
using OpenCraft.Engine.Commands;

namespace OpenCraft.Engine.Handlers;

internal static class InterchangeHandlers
{
    public static void Register(CommandRegistry registry)
    {
        registry.Register(
            "interchange.export_edl",
            "interchange",
            "Exporte la timeline au format CMX 3600 EDL (.edl).",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path)) return CommandResult.Fail("'filePath' requis.");
                string content = TimelineInterchangeService.ExportEdl(session.Project);
                File.WriteAllText(path, content);
                return CommandResult.Ok($"EDL exporté vers '{path}'.", new { path });
            });

        registry.Register(
            "interchange.import_edl",
            "interchange",
            "Importe un fichier CMX 3600 EDL dans la timeline.",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return CommandResult.Fail("Fichier EDL introuvable.");
                int count = TimelineInterchangeService.ImportEdl(session.Project, File.ReadAllText(path));
                return CommandResult.Ok($"{count} coupe(s) EDL importée(s).", new { count, path });
            });

        registry.Register(
            "interchange.export_fcpxml",
            "interchange",
            "Exporte la timeline au format FCPXML 1.10 (DaVinci Resolve / Final Cut Pro).",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path)) return CommandResult.Fail("'filePath' requis.");
                File.WriteAllText(path, TimelineInterchangeService.ExportFcpxml(session.Project));
                return CommandResult.Ok($"FCPXML exporté vers '{path}'.", new { path });
            });

        registry.Register(
            "interchange.import_fcpxml",
            "interchange",
            "Importe un fichier FCPXML dans la timeline.",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return CommandResult.Fail("Fichier FCPXML introuvable.");
                int count = TimelineInterchangeService.ImportFcpxml(session.Project, File.ReadAllText(path));
                return CommandResult.Ok($"{count} clip(s) FCPXML importé(s).", new { count, path });
            });

        registry.Register(
            "interchange.export_otio",
            "interchange",
            "Exporte la timeline au format OpenTimelineIO (.otio).",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path)) return CommandResult.Fail("'filePath' requis.");
                File.WriteAllText(path, TimelineInterchangeService.ExportOtio(session.Project));
                return CommandResult.Ok($"OTIO exporté vers '{path}'.", new { path });
            });

        registry.Register(
            "interchange.import_otio",
            "interchange",
            "Importe un fichier OpenTimelineIO (.otio).",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return CommandResult.Fail("Fichier OTIO introuvable.");
                int count = TimelineInterchangeService.ImportOtio(session.Project, File.ReadAllText(path));
                return CommandResult.Ok($"{count} clip(s) OTIO importé(s).", new { count, path });
            });

        registry.Register(
            "interchange.export_srt",
            "interchange",
            "Exporte les titres/sous-titres de la timeline au format SubRip (.srt).",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path)) return CommandResult.Fail("'filePath' requis.");
                File.WriteAllText(path, TimelineInterchangeService.ExportSrt(session.Project));
                return CommandResult.Ok($"Sous-titres .srt exportés vers '{path}'.", new { path });
            });

        registry.Register(
            "interchange.import_srt",
            "interchange",
            "Importe un fichier de sous-titres .srt directement dans la piste Titres.",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return CommandResult.Fail("Fichier SRT introuvable.");
                int count = TimelineInterchangeService.ImportSrt(session.Project, File.ReadAllText(path));
                return CommandResult.Ok($"{count} sous-titre(s) .srt importé(s).", new { count, path });
            });
    }
}
