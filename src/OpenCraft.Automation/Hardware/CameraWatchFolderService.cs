using OpenCraft.Core.Timeline;

namespace OpenCraft.Automation.Hardware;

public sealed record CameraCardFile(string FileName, string FullPath, string CameraSource, long SizeBytes);

/// <summary>
/// Monitors a tethered camera/capture watch folder and scans removable SD/CFexpress/Blackmagic/Sony camera cards.
/// </summary>
public sealed class CameraWatchFolderService : IDisposable
{
    private FileSystemWatcher? _watcher;

    public bool IsWatching => _watcher?.EnableRaisingEvents == true;
    public string? WatchedFolder { get; private set; }

    public event Action<string>? MediaArrived;
    public event Action<string>? StatusChanged;

    public void StartWatch(string folderPath)
    {
        StopWatch();
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            StatusChanged?.Invoke("Dossier de surveillance introuvable.");
            return;
        }

        WatchedFolder = folderPath;
        _watcher = new FileSystemWatcher(folderPath)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size
        };
        _watcher.Created += (_, e) => OnCandidateFile(e.FullPath);
        _watcher.EnableRaisingEvents = true;
        StatusChanged?.Invoke($"Surveillance active : {folderPath}");
    }

    public void StopWatch()
    {
        if (_watcher != null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }
        StatusChanged?.Invoke("Surveillance arrêtée");
    }

    private void OnCandidateFile(string fullPath)
    {
        if (!IsSupportedMediaExtension(fullPath)) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(700);
            if (File.Exists(fullPath))
                MediaArrived?.Invoke(fullPath);
        });
    }

    public static List<CameraCardFile> ScanCameraCards()
    {
        var results = new List<CameraCardFile>();
        var roots = new List<(string Root, string Label)>();

        if (OperatingSystem.IsWindows())
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                if (!d.IsReady || d.DriveType != DriveType.Removable) continue;
                roots.Add((d.RootDirectory.FullName, d.VolumeLabel is { Length: > 0 } lbl ? lbl : d.Name));
            }
        }
        else if (OperatingSystem.IsMacOS() && Directory.Exists("/Volumes"))
        {
            foreach (string vol in Directory.EnumerateDirectories("/Volumes"))
                roots.Add((vol, Path.GetFileName(vol)));
        }

        string[] subFolders = ["DCIM", Path.Combine("PRIVATE", "M4ROOT", "CLIP"), "BMD", "CLIP"];
        foreach (var (root, label) in roots)
        {
            foreach (string sub in subFolders)
            {
                string dir = Path.Combine(root, sub);
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (string file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
                    {
                        if (!IsSupportedMediaExtension(file)) continue;
                        var fi = new FileInfo(file);
                        results.Add(new CameraCardFile(fi.Name, fi.FullName, label, fi.Length));
                    }
                }
                catch { }
            }
        }
        return results;
    }

    private static bool IsSupportedMediaExtension(string path)
    {
        var kind = MediaFormats.InferMediaKind(path);
        string ext = Path.GetExtension(path);
        if (string.IsNullOrEmpty(ext)) return false;
        return kind is MediaKind.Video or MediaKind.Image or MediaKind.Audio;
    }

    public void Dispose() => StopWatch();
}
