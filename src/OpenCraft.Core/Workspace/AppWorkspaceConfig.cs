using System.Security.Cryptography;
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
    public bool RemoteDeckAllowLan { get; set; }
    public string RemoteDeckPin { get; set; } = GeneratePairingPin();
    public bool MidiEnabled { get; set; }
    public int MidiDeviceIndex { get; set; }
    public string WatchFolderPath { get; set; } = string.Empty;
    public bool WatchFolderEnabled { get; set; }
    public bool AutoCopyMediaToProject { get; set; } = true;

    public static string GeneratePairingPin()
    {
        int code = RandomNumberGenerator.GetInt32(100000, 1000000);
        return code.ToString();
    }
}

/// <summary>
/// Persistent application-level configuration stored under %APPDATA%\OpenCraft Studio\config.json (or macOS Application Support).
/// Atomic writes prevent corruption on sudden power loss or crash.
/// </summary>
public sealed class AppWorkspaceConfig
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public string SchemaVersion { get; set; } = "9.0";
    public bool WorkspaceConfigured { get; set; }
    public string BaseDraftsFolder { get; set; } = GetDefaultBaseDraftsFolder();
    public string PresetsFolder { get; set; } = GetDefaultPresetsFolder();
    public string CacheFolder { get; set; } = GetDefaultSubFolder("Cache");
    public string ProxiesFolder { get; set; } = GetDefaultSubFolder("Proxies");
    public string PluginsFolder { get; set; } = GetDefaultSubFolder("Plugins");
    public string LogsFolder { get; set; } = GetDefaultSubFolder("Logs");
    public int AutoSaveIntervalSeconds { get; set; } = 30;
    public bool AutoClearCache { get; set; } = true;
    public string DefaultPreviewQuality { get; set; } = "Half";

    // V8 Dynamic Studio Theme Engine (Default: Crimson Red per user preference, switchable to Blue / Green RGB / Cyan / Custom RGB)
    public string UiThemePreset { get; set; } = "Crimson";
    public byte CustomAccentR { get; set; } = 255;
    public byte CustomAccentG { get; set; } = 45;
    public byte CustomAccentB { get; set; } = 70;

    // V9 Resource Governor & UX Preferences (Zero RAM/disk/CPU overload across 4K Video + Photo + Audio)
    public bool SingleActiveHeavyModuleMode { get; set; } = true;
    public int MaxCacheRamMb { get; set; } = 1024;
    public int MaxDiskCacheMb { get; set; } = 512;
    public bool SimpleTimelineMode { get; set; } = true;
    public string EditLayoutPreset { get; set; } = "Default";
    public List<string> FavoriteStickerIds { get; set; } = [];
    public List<string> RecentStickerIds { get; set; } = [];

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
                    if (string.IsNullOrWhiteSpace(loaded.PluginsFolder))
                        loaded.PluginsFolder = GetDefaultSubFolder("Plugins");
                    if (string.IsNullOrWhiteSpace(loaded.LogsFolder))
                        loaded.LogsFolder = GetDefaultSubFolder("Logs");
                    if (string.IsNullOrWhiteSpace(loaded.UiThemePreset))
                        loaded.UiThemePreset = "Crimson";
                    loaded.HardwareSync ??= new HardwareSyncConfig();
                    loaded.FavoriteStickerIds ??= [];
                    loaded.RecentStickerIds ??= [];
                    if (loaded.MaxCacheRamMb < 256 || loaded.MaxCacheRamMb > 8192) loaded.MaxCacheRamMb = 1024;
                    if (loaded.MaxDiskCacheMb < 128 || loaded.MaxDiskCacheMb > 4096) loaded.MaxDiskCacheMb = 512;
                    if (string.IsNullOrWhiteSpace(loaded.EditLayoutPreset)) loaded.EditLayoutPreset = "Default";
                    if (string.IsNullOrWhiteSpace(loaded.HardwareSync.RemoteDeckPin))
                        loaded.HardwareSync.RemoteDeckPin = HardwareSyncConfig.GeneratePairingPin();
                    return loaded;
                }
            }
            catch
            {
                // Back up corrupted config so startup never crashes
                try
                {
                    string corruptBackup = path + $".corrupt_{DateTime.UtcNow:yyyyMMddHHmmss}.bak";
                    File.Copy(path, corruptBackup, overwrite: true);
                }
                catch { }
            }
        }
        return new AppWorkspaceConfig();
    }

    public void Save(string? configPathOverride = null)
    {
        string path = configPathOverride ?? GetConfigFilePath();
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
        File.Move(tmp, path, overwrite: true);
    }
}
