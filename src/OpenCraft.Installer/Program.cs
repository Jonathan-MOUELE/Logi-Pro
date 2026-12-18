using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace OpenCraft.Installer;

internal static class Program
{
    public const string AppDisplayName = "OpenCraft Studio";
    public const string AppVersion = "8.0.0";
    public const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenCraftStudio";

    [STAThread]
    private static int Main(string[] args)
    {
        bool silent = args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase) || a.Equals("--quiet", StringComparison.OrdinalIgnoreCase) || a.Equals("/S", StringComparison.OrdinalIgnoreCase));
        bool uninstall = args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase));
        bool noShortcuts = args.Any(a => a.Equals("--no-shortcuts", StringComparison.OrdinalIgnoreCase));
        bool noRegistry = args.Any(a => a.Equals("--no-registry", StringComparison.OrdinalIgnoreCase));

        string? installDir = GetOpt(args, "--install-dir");
        string? draftsDir = GetOpt(args, "--drafts-dir");
        string? configDir = GetOpt(args, "--config-dir");

        if (uninstall)
        {
            string targetDir = !string.IsNullOrWhiteSpace(installDir)
                ? installDir
                : GetInstalledLocation() ?? GetDefaultInstallDir();

            if (!silent)
            {
                var dr = MessageBox.Show(
                    $"Désinstaller {AppDisplayName} de :\n{targetDir}\n\n(Vos projets dans votre dossier Drafts seront conservés.)",
                    $"Désinstallation — {AppDisplayName}",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr != DialogResult.Yes) return 0;
            }

            try
            {
                PerformUninstall(targetDir);
                if (!silent)
                    MessageBox.Show($"{AppDisplayName} a été désinstallé.", AppDisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            catch (Exception ex)
            {
                if (!silent)
                    MessageBox.Show($"Erreur de désinstallation : {ex.Message}", AppDisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        if (silent)
        {
            string targetDir = installDir ?? GetDefaultInstallDir();
            string targetDrafts = draftsDir ?? GetDefaultDraftsDir();
            try
            {
                PerformInstall(targetDir, targetDrafts, createShortcuts: !noShortcuts, configDirOverride: configDir, writeRegistry: !noRegistry);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Install failed: {ex.Message}");
                return 1;
            }
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new InstallerForm(installDir ?? GetDefaultInstallDir(), draftsDir ?? GetDefaultDraftsDir()));
        return 0;
    }

    public static string GetDefaultInstallDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "OpenCraft Studio");

    public static string GetDefaultDraftsDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OpenCraft Studio", "Drafts");

    public static string? GetInstalledLocation()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallRegKey);
            return k?.GetValue("InstallLocation")?.ToString();
        }
        catch { return null; }
    }

    public static void PerformInstall(string installDir, string draftsDir, bool createShortcuts, IProgress<(int Percent, string Message)>? progress = null, string? configDirOverride = null, bool writeRegistry = true)
    {
        progress?.Report((4, "Préparation des dossiers studio V8..."));
        Directory.CreateDirectory(installDir);
        Directory.CreateDirectory(draftsDir);

        string presetsAppDir = Path.Combine(installDir, "Presets");
        Directory.CreateDirectory(presetsAppDir);
        Directory.CreateDirectory(Path.Combine(presetsAppDir, "Fonts"));
        Directory.CreateDirectory(Path.Combine(presetsAppDir, "LUTs"));
        Directory.CreateDirectory(Path.Combine(presetsAppDir, "Transitions"));
        Directory.CreateDirectory(Path.Combine(presetsAppDir, "TextTemplates"));
        Directory.CreateDirectory(Path.Combine(presetsAppDir, "HardwareProfiles"));
        Directory.CreateDirectory(Path.Combine(presetsAppDir, "Export"));
        Directory.CreateDirectory(Path.Combine(presetsAppDir, "AI"));

        progress?.Report((8, "Extraction d'OpenCraft Studio et des bibliothèques GPU..."));
        ExtractEmbeddedPayload(installDir, progress);

        string currentExe = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";
        string uninstallExe = Path.Combine(installDir, "Uninstall.exe");
        if (!string.IsNullOrWhiteSpace(currentExe) && File.Exists(currentExe) &&
            !string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(uninstallExe), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(currentExe, uninstallExe, overwrite: true);
        }

        progress?.Report((84, "Initialisation Drafts, 98 polices Google Fonts, 32 LUTs & profils Pro..."));
        string cliExe = Path.Combine(installDir, "opencraft-cli.exe");
        if (File.Exists(cliExe))
        {
            string cfgArg = !string.IsNullOrWhiteSpace(configDirOverride) ? $" --config-dir \"{configDirOverride}\"" : "";
            var psi = new ProcessStartInfo
            {
                FileName = cliExe,
                Arguments = $"init-workspace --drafts-dir \"{draftsDir}\"{cfgArg}",
                WorkingDirectory = installDir,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(15000);
        }
        else
        {
            WriteMinimalWorkspaceConfig(draftsDir);
        }

        long totalBytes = Directory.EnumerateFiles(installDir, "*", SearchOption.AllDirectories)
            .Sum(f => new FileInfo(f).Length);
        int estimatedKb = (int)Math.Max(1024, totalBytes / 1024);

        string mainExe = Path.Combine(installDir, "OpenCraftStudio.exe");

        if (writeRegistry)
        {
            progress?.Report((92, "Enregistrement dans Paramètres Windows > Applications & .ocproj..."));
            using (var key = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
            {
                key.SetValue("DisplayName", AppDisplayName);
                key.SetValue("DisplayVersion", AppVersion);
                key.SetValue("Publisher", "OpenCraft Studio (Open Source MIT)");
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", mainExe);
                key.SetValue("UninstallString", $"\"{uninstallExe}\" --uninstall");
                key.SetValue("QuietUninstallString", $"\"{uninstallExe}\" --uninstall --quiet");
                key.SetValue("EstimatedSize", estimatedKb, RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
            }

            using (var extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.ocproj"))
            {
                extKey.SetValue("", "OpenCraft.Project");
            }
            using (var progKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\OpenCraft.Project"))
            {
                progKey.SetValue("", "Projet OpenCraft Studio");
                using var iconKey = progKey.CreateSubKey("DefaultIcon");
                iconKey.SetValue("", $"\"{mainExe}\",0");
                using var cmdKey = progKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue("", $"\"{mainExe}\" \"%1\"");
            }
        }

        if (createShortcuts && File.Exists(mainExe))
        {
            progress?.Report((96, "Création des raccourcis Bureau & Menu Démarrer..."));
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppDisplayName}.lnk");
            string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppDisplayName);
            Directory.CreateDirectory(startMenuDir);
            CreateShortcut(desktopLnk, mainExe, installDir, "Suite de montage vidéo, photo & étalonnage");
            CreateShortcut(Path.Combine(startMenuDir, $"{AppDisplayName}.lnk"), mainExe, installDir, "Lancer OpenCraft Studio");
            CreateShortcut(Path.Combine(startMenuDir, $"Désinstaller {AppDisplayName}.lnk"), uninstallExe, installDir, "--uninstall", "Désinstaller OpenCraft Studio");
        }

        progress?.Report((100, "Installation terminée avec succès !"));
    }

    public static void PerformUninstall(string installDir)
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\.ocproj", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\OpenCraft.Project", throwOnMissingSubKey: false); } catch { }

        try
        {
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppDisplayName}.lnk");
            if (File.Exists(desktopLnk)) File.Delete(desktopLnk);

            string startMenuDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppDisplayName);
            if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, recursive: true);
        }
        catch { }

        if (Directory.Exists(installDir))
        {
            string currentExe = Environment.ProcessPath ?? "";
            foreach (string sub in Directory.GetDirectories(installDir))
            {
                try { Directory.Delete(sub, recursive: true); } catch { }
            }
            foreach (string file in Directory.GetFiles(installDir))
            {
                if (!string.IsNullOrEmpty(currentExe) &&
                    string.Equals(Path.GetFullPath(file), Path.GetFullPath(currentExe), StringComparison.OrdinalIgnoreCase))
                    continue;
                try { File.Delete(file); } catch { }
            }

            // Deferred self-cleanup of installDir + running Uninstall.exe after process exits
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/C ping -n 2 127.0.0.1 >nul & rmdir /S /Q \"{installDir}\"",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch { }
        }
    }

    private static void ExtractEmbeddedPayload(string installDir, IProgress<(int Percent, string Message)>? progress)
    {
        var asm = Assembly.GetExecutingAssembly();
        using Stream? stream = asm.GetManifestResourceStream("OpenCraftPayload.zip");
        if (stream == null)
            throw new InvalidOperationException("Archive d'installation OpenCraftPayload.zip absente de l'exécutable.");

        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        int total = Math.Max(1, archive.Entries.Count);
        int done = 0;
        string fullInstall = Path.GetFullPath(installDir);
        string fullInstallWithSep = fullInstall.EndsWith(Path.DirectorySeparatorChar) ? fullInstall : fullInstall + Path.DirectorySeparatorChar;

        foreach (var entry in archive.Entries)
        {
            string dest = Path.GetFullPath(Path.Combine(fullInstall, entry.FullName));
            if (!dest.StartsWith(fullInstallWithSep, StringComparison.OrdinalIgnoreCase) &&
                !dest.Equals(fullInstall, StringComparison.OrdinalIgnoreCase)) continue;

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(dest);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, overwrite: true);
            }
            done++;
            int pct = 8 + (int)((done / (double)total) * 72.0);
            if (done % 2 == 0 || done == total)
                progress?.Report((pct, $"Extraction : {entry.Name} ({done}/{total})"));
        }
    }

    public static Image? LoadEmbeddedLogo()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var s = asm.GetManifestResourceStream("AppIcon.png");
            return s != null ? Image.FromStream(s) : null;
        }
        catch { return null; }
    }

    private static void WriteMinimalWorkspaceConfig(string draftsDir)
    {
        string appDataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenCraft Studio");
        Directory.CreateDirectory(appDataRoot);
        string path = Path.Combine(appDataRoot, "config.json");
        string json = JsonSerializer.Serialize(new
        {
            SchemaVersion = "4.0",
            WorkspaceConfigured = true,
            BaseDraftsFolder = draftsDir,
            PresetsFolder = Path.Combine(appDataRoot, "Presets")
        }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    private static void CreateShortcut(string shortcutPath, string targetExe, string workDir, string description)
        => CreateShortcut(shortcutPath, targetExe, workDir, "", description);

    private static void CreateShortcut(string shortcutPath, string targetExe, string workDir, string args, string description)
    {
        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic lnk = shell.CreateShortcut(shortcutPath);
        lnk.TargetPath = targetExe;
        lnk.WorkingDirectory = workDir;
        lnk.Arguments = args;
        lnk.Description = description;
        lnk.IconLocation = targetExe;
        lnk.Save();
    }

    private static string? GetOpt(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }
}
