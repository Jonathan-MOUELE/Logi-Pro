using System.Text.Json;
using OpenCraft.Core.Photo;
using OpenCraft.Core.Serialization;
using OpenCraft.Core.Timeline;

namespace OpenCraft.Core.Workspace;

public sealed class DraftMetadata
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = "Sans titre";
    public string Mode { get; set; } = "Video";
    public string AspectRatio { get; set; } = AspectRatioPreset.Landscape16x9.ToString();
    public string RatioTag { get; set; } = "16:9";
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public double Fps { get; set; } = 30.0;
    public double DurationSeconds { get; set; }
    public int MediaCount { get; set; }
    public int ClipCount { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;
}

public sealed record ProjectDraftSummary(
    string Id,
    string Name,
    string FolderPath,
    string ProjectFilePath,
    string Mode,
    string RatioTag,
    string Resolution,
    double Fps,
    double DurationSeconds,
    int MediaCount,
    int ClipCount,
    long SizeBytes,
    DateTime ModifiedUtc,
    bool InTrash,
    string? ThumbnailPath = null);

/// <summary>
/// Manages real project draft folders under the user's configured BaseDraftsFolder (CapCut/DaVinci layout).
/// Every newly created project starts completely empty with zero sample media.
/// </summary>
public static class ProjectLibraryService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static ProjectDocument CreateEmptyProjectDocument(
        string name = "Sans titre",
        AspectRatioPreset aspect = AspectRatioPreset.Landscape16x9,
        double fps = 30.0,
        string? projectFolder = null)
    {
        var (w, h, _) = MediaFormats.GetResolution(aspect);
        string exportDir = !string.IsNullOrWhiteSpace(projectFolder)
            ? Path.Combine(projectFolder, "exports")
            : Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);

        return new ProjectDocument
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Sans titre" : name.Trim(),
            Timeline = new TimelineModel
            {
                AspectRatio = aspect,
                Width = w,
                Height = h,
                Fps = Math.Clamp(fps, 12.0, 120.0),
                PlayheadSeconds = 0.0,
                Tracks =
                [
                    new TimelineTrack { Id = "track_t1", Name = "T1 Titres", Kind = TrackKind.Text },
                    new TimelineTrack { Id = "track_v1", Name = "V1 Principal", Kind = TrackKind.Video },
                    new TimelineTrack { Id = "track_v2", Name = "V2 Incrustation", Kind = TrackKind.Video },
                    new TimelineTrack { Id = "track_adj", Name = "ADJ Étalonnage", Kind = TrackKind.Adjustment },
                    new TimelineTrack { Id = "track_a1", Name = "A1 Audio", Kind = TrackKind.Audio }
                ]
            },
            PhotoDocuments =
            [
                new PhotoDocument
                {
                    Id = "photo_01",
                    Name = "Canevas 1",
                    Width = w,
                    Height = h,
                    Layers = [new PhotoLayer { Id = "layer_base", Name = "Calque 1", Kind = PhotoLayerKind.Raster }],
                    ActiveLayerId = "layer_base"
                }
            ],
            ActivePhotoDocumentId = "photo_01",
            ExportSettings = new ExportSettings
            {
                OutputPath = Path.Combine(exportDir, $"{SanitizeFolderName(name)}.mp4"),
                Format = ExportFormat.Mp4,
                Width = w,
                Height = h,
                Fps = Math.Clamp(fps, 12.0, 120.0)
            }
        };
    }

    public static (ProjectDocument Document, string FolderPath) CreateProjectDraft(
        string baseDraftsFolder,
        string name,
        AspectRatioPreset aspect = AspectRatioPreset.Landscape16x9,
        double fps = 30.0,
        string mode = "Video")
    {
        Directory.CreateDirectory(baseDraftsFolder);
        string safeBase = SanitizeFolderName(name);
        string folderPath = GetUniqueFolderPath(baseDraftsFolder, safeBase);

        Directory.CreateDirectory(folderPath);
        Directory.CreateDirectory(Path.Combine(folderPath, "media"));
        Directory.CreateDirectory(Path.Combine(folderPath, "proxies"));
        Directory.CreateDirectory(Path.Combine(folderPath, "cache"));
        Directory.CreateDirectory(Path.Combine(folderPath, "autosave"));
        Directory.CreateDirectory(Path.Combine(folderPath, "exports"));

        var doc = CreateEmptyProjectDocument(name, aspect, fps, folderPath);
        string projectFile = Path.Combine(folderPath, "project.ocproj");
        doc.FilePath = projectFile;

        SaveDraft(doc, mode: mode, writeAutosaveBackup: false);
        return (doc, folderPath);
    }

    public static string SaveDraft(ProjectDocument doc, string mode = "Video", bool writeAutosaveBackup = false)
    {
        if (string.IsNullOrWhiteSpace(doc.FilePath))
            throw new InvalidOperationException("Le projet n'a pas encore de chemin de dossier défini.");

        string? folderPath = Path.GetDirectoryName(doc.FilePath);
        if (!string.IsNullOrWhiteSpace(folderPath))
        {
            Directory.CreateDirectory(folderPath);
            Directory.CreateDirectory(Path.Combine(folderPath, "media"));
            Directory.CreateDirectory(Path.Combine(folderPath, "autosave"));
            Directory.CreateDirectory(Path.Combine(folderPath, "exports"));
        }

        ProjectSerializer.SaveToFile(doc, doc.FilePath);

        if (!string.IsNullOrWhiteSpace(folderPath))
        {
            string metaPath = Path.Combine(folderPath, "draft_meta.json");
            DateTime createdUtc = DateTime.UtcNow;
            if (File.Exists(metaPath))
            {
                try
                {
                    var prev = JsonSerializer.Deserialize<DraftMetadata>(File.ReadAllText(metaPath), JsonOpts);
                    if (prev != null && prev.CreatedUtc != default) createdUtc = prev.CreatedUtc;
                }
                catch { }
            }

            var meta = new DraftMetadata
            {
                Id = doc.Id,
                Name = doc.Name,
                Mode = mode,
                AspectRatio = doc.Timeline.AspectRatio.ToString(),
                RatioTag = MediaFormats.GetRatioTag(doc.Timeline.AspectRatio),
                Width = doc.Timeline.Width,
                Height = doc.Timeline.Height,
                Fps = doc.Timeline.Fps,
                DurationSeconds = doc.Timeline.TotalDurationSeconds,
                MediaCount = doc.MediaBin.Count,
                ClipCount = doc.Timeline.Tracks.Sum(t => t.Clips.Count),
                CreatedUtc = createdUtc,
                ModifiedUtc = DateTime.UtcNow
            };
            string metaTmp = metaPath + ".tmp";
            File.WriteAllText(metaTmp, JsonSerializer.Serialize(meta, JsonOpts));
            File.Move(metaTmp, metaPath, overwrite: true);

            if (writeAutosaveBackup)
            {
                string autoDir = Path.Combine(folderPath, "autosave");
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string backup = Path.Combine(autoDir, $"autosave_{stamp}.ocproj");
                ProjectSerializer.SaveToFile(doc, backup);
                doc.FilePath = Path.Combine(folderPath, "project.ocproj");

                var oldBackups = new DirectoryInfo(autoDir).GetFiles("autosave_*.ocproj")
                    .OrderByDescending(f => f.CreationTimeUtc)
                    .Skip(10)
                    .ToList();
                foreach (var f in oldBackups)
                {
                    try { f.Delete(); } catch { }
                }
            }
        }

        return doc.FilePath;
    }

    public static string? SaveDraftThumbnail(ProjectDocument doc, byte[] pngBytes)
    {
        if (string.IsNullOrWhiteSpace(doc.FilePath) || pngBytes.Length == 0) return null;
        try
        {
            string? folderPath = Path.GetDirectoryName(doc.FilePath);
            if (string.IsNullOrWhiteSpace(folderPath)) return null;
            Directory.CreateDirectory(folderPath);
            string thumbPath = Path.Combine(folderPath, "thumbnail.png");
            string tmp = thumbPath + ".tmp";
            File.WriteAllBytes(tmp, pngBytes);
            File.Move(tmp, thumbPath, overwrite: true);
            return thumbPath;
        }
        catch
        {
            return null;
        }
    }

    private static string? FindDraftThumbnailPath(string draftDir)
    {
        string explicitThumb = Path.Combine(draftDir, "thumbnail.png");
        if (File.Exists(explicitThumb)) return explicitThumb;
        string jpgThumb = Path.Combine(draftDir, "thumbnail.jpg");
        if (File.Exists(jpgThumb)) return jpgThumb;

        string mediaDir = Path.Combine(draftDir, "media");
        if (Directory.Exists(mediaDir))
        {
            try
            {
                string? img = Directory.EnumerateFiles(mediaDir)
                    .FirstOrDefault(f => MediaFormats.ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()));
                if (!string.IsNullOrEmpty(img)) return img;
            }
            catch { }
        }
        return null;
    }

    public static List<ProjectDraftSummary> ScanDrafts(string baseDraftsFolder)
    {
        var results = new List<ProjectDraftSummary>();
        if (string.IsNullOrWhiteSpace(baseDraftsFolder) || !Directory.Exists(baseDraftsFolder))
            return results;

        ScanDirectory(baseDraftsFolder, inTrash: false, results);

        string trashDir = Path.Combine(baseDraftsFolder, ".Trash");
        if (Directory.Exists(trashDir))
            ScanDirectory(trashDir, inTrash: true, results);

        return results.OrderByDescending(r => r.ModifiedUtc).ToList();
    }

    private static void ScanDirectory(string root, bool inTrash, List<ProjectDraftSummary> sink)
    {
        foreach (string dir in Directory.EnumerateDirectories(root))
        {
            string dirName = Path.GetFileName(dir);
            if (dirName.StartsWith('.')) continue;

            string projectFile = Path.Combine(dir, "project.ocproj");
            if (!File.Exists(projectFile))
            {
                string? anyOcproj = Directory.EnumerateFiles(dir, "*.ocproj", SearchOption.TopDirectoryOnly).FirstOrDefault();
                if (anyOcproj == null) continue;
                projectFile = anyOcproj;
            }

            DraftMetadata? meta = null;
            string metaPath = Path.Combine(dir, "draft_meta.json");
            if (File.Exists(metaPath))
            {
                try { meta = JsonSerializer.Deserialize<DraftMetadata>(File.ReadAllText(metaPath), JsonOpts); } catch { }
            }

            if (meta == null)
            {
                try
                {
                    var doc = ProjectSerializer.LoadFromFile(projectFile);
                    meta = new DraftMetadata
                    {
                        Id = doc.Id,
                        Name = doc.Name,
                        RatioTag = MediaFormats.GetRatioTag(doc.Timeline.AspectRatio),
                        Width = doc.Timeline.Width,
                        Height = doc.Timeline.Height,
                        Fps = doc.Timeline.Fps,
                        DurationSeconds = doc.Timeline.TotalDurationSeconds,
                        MediaCount = doc.MediaBin.Count,
                        ClipCount = doc.Timeline.Tracks.Sum(t => t.Clips.Count),
                        ModifiedUtc = File.GetLastWriteTimeUtc(projectFile)
                    };
                }
                catch
                {
                    meta = new DraftMetadata
                    {
                        Id = dirName,
                        Name = dirName,
                        ModifiedUtc = Directory.GetLastWriteTimeUtc(dir)
                    };
                }
            }

            long bytes = CalculateDirectorySize(dir);
            string? thumbPath = FindDraftThumbnailPath(dir);
            sink.Add(new ProjectDraftSummary(
                meta.Id,
                meta.Name,
                dir,
                projectFile,
                meta.Mode,
                meta.RatioTag,
                $"{meta.Width}×{meta.Height}",
                meta.Fps,
                meta.DurationSeconds,
                meta.MediaCount,
                meta.ClipCount,
                bytes,
                meta.ModifiedUtc,
                inTrash,
                thumbPath));
        }
    }

    public static ProjectDraftSummary? DuplicateDraft(string sourceFolderPath, string baseDraftsFolder)
    {
        if (!Directory.Exists(sourceFolderPath)) return null;
        string origName = Path.GetFileName(sourceFolderPath);
        string destFolder = GetUniqueFolderPath(baseDraftsFolder, origName + "_copie");
        CopyDirectoryRecursive(sourceFolderPath, destFolder);

        string projFile = Path.Combine(destFolder, "project.ocproj");
        if (File.Exists(projFile))
        {
            var doc = ProjectSerializer.LoadFromFile(projFile);
            doc.Id = Guid.NewGuid().ToString("N")[..8];
            doc.Name += " (Copie)";
            doc.FilePath = projFile;
            SaveDraft(doc);
        }

        return ScanDrafts(baseDraftsFolder).FirstOrDefault(d => d.FolderPath.Equals(destFolder, StringComparison.OrdinalIgnoreCase));
    }

    public static void MoveToTrash(string folderPath, string baseDraftsFolder)
    {
        if (!Directory.Exists(folderPath)) return;
        string trashRoot = Path.Combine(baseDraftsFolder, ".Trash");
        Directory.CreateDirectory(trashRoot);
        string dst = GetUniqueFolderPath(trashRoot, Path.GetFileName(folderPath));
        Directory.Move(folderPath, dst);
    }

    public static void RestoreFromTrash(string trashedFolderPath, string baseDraftsFolder)
    {
        if (!Directory.Exists(trashedFolderPath)) return;
        Directory.CreateDirectory(baseDraftsFolder);
        string dst = GetUniqueFolderPath(baseDraftsFolder, Path.GetFileName(trashedFolderPath));
        Directory.Move(trashedFolderPath, dst);
    }

    public static void DeleteDraftPermanently(string folderPath)
    {
        if (Directory.Exists(folderPath))
            Directory.Delete(folderPath, recursive: true);
    }

    public static string SanitizeFolderName(string? name)
    {
        string raw = string.IsNullOrWhiteSpace(name) ? "Sans_titre" : name.Trim();
        char[] invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim('.', ' ');
        return string.IsNullOrWhiteSpace(cleaned) ? "Sans_titre" : cleaned;
    }

    private static string GetUniqueFolderPath(string parent, string baseName)
    {
        string candidate = Path.Combine(parent, baseName);
        int i = 2;
        while (Directory.Exists(candidate))
        {
            candidate = Path.Combine(parent, $"{baseName}_{i}");
            i++;
        }
        return candidate;
    }

    private static long CalculateDirectorySize(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length);
        }
        catch { return 0; }
    }

    private static void CopyDirectoryRecursive(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (string file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(dest, Path.GetFileName(file)), overwrite: true);
        foreach (string sub in Directory.GetDirectories(source))
            CopyDirectoryRecursive(sub, Path.Combine(dest, Path.GetFileName(sub)));
    }
}
