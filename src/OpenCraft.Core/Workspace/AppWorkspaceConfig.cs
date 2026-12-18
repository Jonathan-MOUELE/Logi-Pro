using System.Text.Json;

namespace OpenCraft.Core.Workspace;

public sealed class HardwareSyncConfig
{
    public bool OscEnabled { get; set; }
    public int OscListenPort { get; set; } = 9000;
    public int OscFeedbackPort { get; set; } = 9001;
    public string OscFeedbackHost { get; set; } = "127.0.0.1";
    public bool RemoteDeckEnabled { get; set; }
    public int RemoteDeckPort { get; set; } = 17890;
    public bool MidiEnabled { get; set; }
    public int MidiDeviceIndex { get; set; }
    public string WatchFolderPath { get; set; } = string.Empty;
    public bool WatchFolderEnabled { get; set; }
    public bool AutoCopyMediaToProject { get; set; } = true;
}

/// <summary>
/// Persistent application-level configuration stored under %APPDATA%\OpenCraft Studio\config.json (or macOS Application Support).
/// </summary>
public sealed class AppWorkspaceConfig
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public string SchemaVersion { get; set; } = "4.0";
    public bool WorkspaceConfigured { get; set; }
    public string BaseDraftsFolder { get; set; } = GetDefaultBaseDraftsFolder();
    public string PresetsFolder { get; set; } = GetDefaultPresetsFolder();
    public string CacheFolder { get; set; } = GetDefaultSubFolder("Cache");
    public string ProxiesFolder { get; set; } = GetDefaultSubFolder("Proxies");
    public string LogsFolder { get; set; } = GetDefaultSubFolder("Logs");
    public int AutoSaveIntervalSeconds { get; set; } = 30;
    public bool AutoClearCache { get; set; } = true;
    public string DefaultPreviewQuality { get; set; } = "Half";
    public HardwareSyncConfig HardwareSync { get; set; } = new();

    public static string GetAppDataRoot()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(appData, "OpenCraft Studio");
    }

    public static string GetConfigFilePath() => Path.Combine(GetAppDataRoot(), "config.json");

    public static string GetDefaultBaseDraftsFolder()
    {
        var special = OperatingSystem.IsMacOS() ? Environment.SpecialFolder.MyVideos : Environment.SpecialFolder.MyDocuments;
        string root = Environment.GetFolderPath(special);
        if (string.IsNullOrWhiteSpace(root))
            root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(root, "OpenCraft Studio", "Drafts");
    }

    public static string GetDefaultPresetsFolder() => Path.Combine(GetAppDataRoot(), "Presets");
    public static string GetDefaultSubFolder(string name) => Path.Combine(GetAppDataRoot(), name);

    public static AppWorkspaceConfig LoadOrDefault(string? configPathOverride = null)
    {
        string path = configPathOverride ?? GetConfigFilePath();
        if (File.Exists(path))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<AppWorkspaceConfig>(File.ReadAllText(path), JsonOpts);
                if (loaded != null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.BaseDraftsFolder))
                        loaded.BaseDraftsFolder = GetDefaultBaseDraftsFolder();
                    if (string.IsNullOrWhiteSpace(loaded.PresetsFolder))
                        loaded.PresetsFolder = GetDefaultPresetsFolder();
                    if (string.IsNullOrWhiteSpace(loaded.CacheFolder))
                        loaded.CacheFolder = GetDefaultSubFolder("Cache");
                    if (string.IsNullOrWhiteSpace(loaded.ProxiesFolder))
                        loaded.ProxiesFolder = GetDefaultSubFolder("Proxies");
                    if (string.IsNullOrWhiteSpace(loaded.LogsFolder))
                        loaded.LogsFolder = GetDefaultSubFolder("Logs");
                    loaded.HardwareSync ??= new HardwareSyncConfig();
                    return loaded;
                }
            }
            catch { }
        }
        return new AppWorkspaceConfig();
    }

    public void Save(string? configPathOverride = null)
    {
        string path = configPathOverride ?? GetConfigFilePath();
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOpts));
    }
}
