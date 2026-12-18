using OpenCraft.Core.AI;
using OpenCraft.Core.Color;
using OpenCraft.Core.Hardware;
using OpenCraft.Core.Text;

namespace OpenCraft.Core.Workspace;

/// <summary>
/// Hydrates user workspace, drafts folder, and full Presets directories (Fonts, LUTs, Transitions, TextTemplates, HardwareProfiles, Export).
/// </summary>
public static class PresetDirectoryInitializer
{
    public static void EnsureInitialized(AppWorkspaceConfig config, string? appBaseDirOverride = null)
    {
        try
        {
            Directory.CreateDirectory(config.BaseDraftsFolder);
            Directory.CreateDirectory(Path.Combine(config.BaseDraftsFolder, ".Trash"));
            Directory.CreateDirectory(config.CacheFolder);
            Directory.CreateDirectory(config.ProxiesFolder);
            Directory.CreateDirectory(config.LogsFolder);
        }
        catch (UnauthorizedAccessException)
        {
            string fallback = Path.Combine(AppContext.BaseDirectory, "UserWorkspace");
            config.BaseDraftsFolder = Path.Combine(fallback, "Drafts");
            config.PresetsFolder = Path.Combine(fallback, "Presets");
            config.CacheFolder = Path.Combine(fallback, "Cache");
            config.ProxiesFolder = Path.Combine(fallback, "Proxies");
            config.LogsFolder = Path.Combine(fallback, "Logs");
            Directory.CreateDirectory(config.BaseDraftsFolder);
            Directory.CreateDirectory(Path.Combine(config.BaseDraftsFolder, ".Trash"));
            Directory.CreateDirectory(config.CacheFolder);
            Directory.CreateDirectory(config.ProxiesFolder);
            Directory.CreateDirectory(config.LogsFolder);
        }
        try { Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(config.PresetsFolder) ?? AppWorkspaceConfig.GetAppDataRoot(), "Plugins")); } catch { }

        string presets = config.PresetsFolder;
        string fontsDir = Path.Combine(presets, "Fonts");
        string lutsDir = Path.Combine(presets, "LUTs");
        string transitionsDir = Path.Combine(presets, "Transitions");
        string textDir = Path.Combine(presets, "TextTemplates");
        string hwDir = Path.Combine(presets, "HardwareProfiles");
        string exportDir = Path.Combine(presets, "Export");
        string aiDir = Path.Combine(presets, "AI");

        Directory.CreateDirectory(fontsDir);
        Directory.CreateDirectory(lutsDir);
        Directory.CreateDirectory(transitionsDir);
        Directory.CreateDirectory(textDir);
        Directory.CreateDirectory(hwDir);
        Directory.CreateDirectory(exportDir);
        Directory.CreateDirectory(aiDir);

        // Copy bundled Presets from application directory if available
        string baseDir = appBaseDirOverride ?? AppContext.BaseDirectory;
        string[] candidateBundleRoots =
        [
            Path.Combine(baseDir, "Presets"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "Resources", "Presets")),
            Path.Combine(Directory.GetCurrentDirectory(), "src", "OpenCraft.Desktop", "Presets")
        ];

        foreach (string bundleRoot in candidateBundleRoots)
        {
            if (!Directory.Exists(bundleRoot)) continue;
            CopyMissingFiles(bundleRoot, presets);
            break;
        }

        // Populate .cube LUTs, .json text presets, camera hardware profiles, and AI colorimetry config
        BuiltInLuts.ExportBuiltInLutsToDirectory(lutsDir);
        TextStyleSettings.ExportPresetsToDirectory(textDir);
        CameraProfileCatalog.EnsureProfileFile(hwDir);
        AiColorConfigStore.EnsureConfigFile(aiDir);
    }

    public static void CopyMissingFiles(string sourceDir, string targetDir)
    {
        if (!Directory.Exists(sourceDir)) return;
        foreach (string srcFile in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(sourceDir, srcFile);
            string dstFile = Path.Combine(targetDir, rel);
            string? dstParent = Path.GetDirectoryName(dstFile);
            if (!string.IsNullOrWhiteSpace(dstParent))
                Directory.CreateDirectory(dstParent);
            if (!File.Exists(dstFile))
                File.Copy(srcFile, dstFile, overwrite: false);
        }
    }
}
