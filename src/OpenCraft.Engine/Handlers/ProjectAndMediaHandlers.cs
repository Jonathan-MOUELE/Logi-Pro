using OpenCraft.Core;
using OpenCraft.Core.Serialization;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Engine.Commands;

namespace OpenCraft.Engine.Handlers;

internal static class ProjectAndMediaHandlers
{
    public static void Register(CommandRegistry registry)
    {
        registry.Register(
            "project.new",
            "project",
            "Crée un nouveau projet vierge (0 média) ou de démonstration.",
            """{"type":"object","properties":{"name":{"type":"string"},"aspectRatio":{"type":"string"},"fps":{"type":"number"},"withDemo":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                bool withDemo = args.GetBool("withDemo") ?? false;
                string name = args.GetString("name") ?? "Sans titre";
                var aspect = Enum.TryParse<AspectRatioPreset>(args.GetString("aspectRatio"), true, out var parsed)
                    ? parsed
                    : AspectRatioPreset.Landscape16x9;
                double fps = args.GetDouble("fps") ?? 30.0;

                var doc = withDemo
                    ? StudioSession.CreateDefaultStarterProject()
                    : StudioSession.CreateEmptyProject(name, aspect, fps);
                doc.Name = name;
                session.ReplaceProject(doc, clearHistory: false);
                return CommandResult.Ok($"Projet vierge '{doc.Name}' créé.", new { doc.Id, doc.Name, aspect = aspect.ToString(), fps });
            });

        registry.Register(
            "project.create_draft",
            "project",
            "Crée un dossier de projet complet dans le répertoire Drafts configuré.",
            """{"type":"object","properties":{"name":{"type":"string"},"baseFolder":{"type":"string"},"aspectRatio":{"type":"string"},"fps":{"type":"number"},"mode":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string name = args.GetString("name") ?? "Nouveau Projet";
                string baseFolder = args.GetString("baseFolder") ?? AppWorkspaceConfig.LoadOrDefault().BaseDraftsFolder;
                var aspect = Enum.TryParse<AspectRatioPreset>(args.GetString("aspectRatio"), true, out var parsed)
                    ? parsed
                    : AspectRatioPreset.Landscape16x9;
                double fps = args.GetDouble("fps") ?? 30.0;
                string mode = args.GetString("mode") ?? "Video";

                var (doc, folder) = ProjectLibraryService.CreateProjectDraft(baseFolder, name, aspect, fps, mode);
                session.ReplaceProject(doc, clearHistory: true);
                return CommandResult.Ok($"Projet '{doc.Name}' créé dans '{folder}'.", new { doc.Id, doc.Name, folder, doc.FilePath });
            });

        registry.Register(
            "project.list_drafts",
            "project",
            "Liste les dossiers projets présents dans le dossier Drafts.",
            """{"type":"object","properties":{"baseFolder":{"type":"string"}}}""",
            mutatesState: false,
            (_, args) =>
            {
                string baseFolder = args.GetString("baseFolder") ?? AppWorkspaceConfig.LoadOrDefault().BaseDraftsFolder;
                var list = ProjectLibraryService.ScanDrafts(baseFolder);
                return CommandResult.Ok($"{list.Count} projet(s) trouvé(s).", list);
            });

        registry.Register(
            "project.open",
            "project",
            "Charge un fichier projet .ocproj depuis le disque.",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? path = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(path))
                    return CommandResult.Fail("Paramètre 'filePath' requis.");
                var doc = ProjectSerializer.LoadFromFile(path);
                session.ReplaceProject(doc, clearHistory: false);
                return CommandResult.Ok($"Projet '{doc.Name}' ouvert.", new { doc.Name, path });
            });

        registry.Register(
            "project.save",
            "project",
            "Sauvegarde le projet actif au format .ocproj.",
            """{"type":"object","properties":{"filePath":{"type":"string"}}}""",
            mutatesState: false,
            (session, args) =>
            {
                string? path = args.GetString("filePath") ?? session.Project.FilePath;
                if (string.IsNullOrWhiteSpace(path))
                    return CommandResult.Fail("Aucun chemin de sauvegarde spécifié ('filePath').");
                ProjectSerializer.SaveToFile(session.Project, path);
                return CommandResult.Ok($"Projet sauvegardé dans '{path}'.", new { path });
            });

        registry.Register(
            "project.info",
            "project",
            "Retourne le résumé de l'état courant du projet (timeline, médias, photo).",
            """{"type":"object","properties":{}}""",
            mutatesState: false,
            (session, _) =>
            {
                var p = session.Project;
                return CommandResult.Ok("Info projet récupérée.", new
                {
                    p.Id,
                    p.Name,
                    p.FilePath,
                    MediaCount = p.MediaBin.Count,
                    TrackCount = p.Timeline.Tracks.Count,
                    ClipCount = p.Timeline.Tracks.Sum(t => t.Clips.Count),
                    p.Timeline.PlayheadSeconds,
                    p.Timeline.SelectedClipId,
                    PhotoDocCount = p.PhotoDocuments.Count,
                    ActivePhotoId = p.ActivePhotoDocumentId
                });
            });

        registry.Register(
            "project.undo",
            "project",
            "Annule la dernière modification.",
            """{"type":"object","properties":{}}""",
            mutatesState: false,
            (session, _) => session.Undo());

        registry.Register(
            "project.redo",
            "project",
            "Rétablit la dernière modification annulée.",
            """{"type":"object","properties":{}}""",
            mutatesState: false,
            (session, _) => session.Redo());

        registry.Register(
            "media.import",
            "media",
            "Importe un média vidéo, image ou audio dans le Media Bin.",
            """{"type":"object","required":["filePath"],"properties":{"filePath":{"type":"string"},"name":{"type":"string"},"kind":{"type":"string"},"width":{"type":"integer"},"height":{"type":"integer"},"fps":{"type":"number"},"durationSeconds":{"type":"number"},"hasAudio":{"type":"boolean"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? filePath = args.GetString("filePath");
                if (string.IsNullOrWhiteSpace(filePath))
                    return CommandResult.Fail("Paramètre 'filePath' requis.");

                MediaKind inferredKind = MediaFormats.InferMediaKind(filePath);

                if (Enum.TryParse<MediaKind>(args.GetString("kind"), true, out var parsedKind))
                    inferredKind = parsedKind;

                var asset = new MediaAsset
                {
                    Name = args.GetString("name") ?? Path.GetFileName(filePath),
                    FilePath = filePath,
                    Kind = inferredKind,
                    Width = args.GetInt("width") ?? 1920,
                    Height = args.GetInt("height") ?? 1080,
                    Fps = args.GetDouble("fps") ?? 30.0,
                    DurationSeconds = args.GetDouble("durationSeconds") ?? (inferredKind == MediaKind.Image ? 5.0 : 10.0),
                    HasAudio = args.GetBool("hasAudio") ?? (inferredKind is MediaKind.Video or MediaKind.Audio)
                };

                session.Project.MediaBin.Add(asset);
                return CommandResult.Ok($"Média '{asset.Name}' importé.", new { asset.Id, asset.Name, asset.Kind });
            });

        registry.Register(
            "media.add_procedural",
            "media",
            "Ajoute un média génératif HD (cinematic_landscape, skin_tone_portrait_chart, neon_cyber_motion, smpte_bars).",
            """{"type":"object","properties":{"preset":{"type":"string"},"name":{"type":"string"},"durationSeconds":{"type":"number"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string preset = args.GetString("preset") ?? "cinematic_landscape";
                string name = args.GetString("name") ?? $"Génératif ({preset})";
                double dur = Math.Clamp(args.GetDouble("durationSeconds") ?? 5.0, 0.5, 120.0);

                var asset = new MediaAsset
                {
                    Name = name,
                    Kind = MediaKind.ProceduralVideo,
                    ProceduralPreset = preset,
                    Width = 1920,
                    Height = 1080,
                    Fps = 30.0,
                    DurationSeconds = dur
                };
                session.Project.MediaBin.Add(asset);
                return CommandResult.Ok($"Média génératif '{name}' ajouté.", new { asset.Id, asset.Name, preset });
            });

        registry.Register(
            "media.remove",
            "media",
            "Supprime un média du Media Bin par ID.",
            """{"type":"object","required":["assetId"],"properties":{"assetId":{"type":"string"}}}""",
            mutatesState: true,
            (session, args) =>
            {
                string? assetId = args.GetString("assetId");
                int removed = session.Project.MediaBin.RemoveAll(m => m.Id == assetId);
                return removed > 0
                    ? CommandResult.Ok($"Média '{assetId}' supprimé.")
                    : CommandResult.Fail($"Média '{assetId}' introuvable.");
            });

        registry.Register(
            "media.list",
            "media",
            "Liste les médias présents dans le Media Bin.",
            """{"type":"object","properties":{}}""",
            mutatesState: false,
            (session, _) => CommandResult.Ok($"{session.Project.MediaBin.Count} média(s).", session.Project.MediaBin));
    }

    private static ProjectDocument CreateEmptyProject(string name)
        => StudioSession.CreateEmptyProject(name);
}
