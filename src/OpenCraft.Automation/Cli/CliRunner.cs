using System.Text.Json;
using OpenCraft.Automation.Mcp;
using OpenCraft.Core.Serialization;
using OpenCraft.Core.Workspace;
using OpenCraft.Engine;
using OpenCraft.Rendering;
using OpenCraft.Rendering.Media;
using OpenCraft.Rendering.Shaders;

namespace OpenCraft.Automation.Cli;

public static class CliRunner
{
    public static async Task<int> RunAsync(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage(stdout);
            return 0;
        }

        var session = new StudioSession(new RenderingExportService());

        string? projectPath = GetOption(args, "--project");
        if (!string.IsNullOrWhiteSpace(projectPath))
        {
            var doc = ProjectSerializer.LoadFromFile(projectPath);
            session.ReplaceProject(doc);
        }

        string sub = args[0].ToLowerInvariant();
        switch (sub)
        {
            case "info":
            {
                await stdout.WriteLineAsync($"OpenCraft Studio CLI v1.0.0 (.NET 10)");
                await stdout.WriteLineAsync($"Commandes enregistrées : {session.Registry.GetAllDescriptors().Count}");
                await stdout.WriteLineAsync($"FFmpeg disponible : {(FfmpegBridge.IsFfmpegAvailable ? FfmpegBridge.FindFfmpegPath() : "Non (export image/séquence PNG actif)")}");
                return 0;
            }

            case "list-commands":
            {
                var cmds = session.Registry.GetAllDescriptors();
                foreach (var c in cmds)
                    await stdout.WriteLineAsync($"[{c.Category,-8}] {c.Id,-26} - {c.Description}");
                await stdout.WriteLineAsync($"\nTotal : {cmds.Count} commandes.");
                return 0;
            }

            case "exec":
            {
                if (args.Length < 2)
                {
                    await stderr.WriteLineAsync("Usage: opencraft-cli exec <commandId> [--json '{...}'] [--project in.ocproj] [--save out.ocproj]");
                    return 1;
                }
                string commandId = args[1];
                string? json = GetOption(args, "--json");
                var res = session.ExecuteJson(commandId, json);
                await stdout.WriteLineAsync(JsonSerializer.Serialize(res, ProjectSerializer.JsonOptions));

                string? savePath = GetOption(args, "--save");
                if (res.Success && !string.IsNullOrWhiteSpace(savePath))
                    ProjectSerializer.SaveToFile(session.Project, savePath);

                return res.Success ? 0 : 1;
            }

            case "batch":
            {
                if (args.Length < 2 || !File.Exists(args[1]))
                {
                    await stderr.WriteLineAsync("Usage: opencraft-cli batch <script.json> [--save out.ocproj]");
                    return 1;
                }

                using var scriptDoc = JsonDocument.Parse(await File.ReadAllTextAsync(args[1]));
                if (scriptDoc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    await stderr.WriteLineAsync("Le script batch doit être un tableau JSON d'objets { \"command\": \"...\", \"args\": {...} }.");
                    return 1;
                }

                int step = 0;
                foreach (var item in scriptDoc.RootElement.EnumerateArray())
                {
                    step++;
                    string? cmd = item.TryGetProperty("command", out var cp) ? cp.GetString() : null;
                    if (string.IsNullOrWhiteSpace(cmd)) continue;
                    JsonElement? stepArgs = item.TryGetProperty("args", out var ap) ? ap.Clone() : null;
                    var res = session.Execute(cmd, stepArgs);
                    await stdout.WriteLineAsync($"[{step}] {cmd} => {(res.Success ? "OK" : "FAIL")} : {res.Message}");
                    if (!res.Success) return 1;
                }

                string? savePath = GetOption(args, "--save");
                if (!string.IsNullOrWhiteSpace(savePath))
                    ProjectSerializer.SaveToFile(session.Project, savePath);
                return 0;
            }

            case "mcp":
            {
                var server = new McpStdioServer(session);
                await server.RunAsync(Console.In, stdout, stderr);
                return 0;
            }

            case "init-workspace":
            {
                string? draftsDir = GetOption(args, "--drafts-dir");
                string? presetsDir = GetOption(args, "--presets-dir");
                string? configDir = GetOption(args, "--config-dir");
                string? configFile = !string.IsNullOrWhiteSpace(configDir)
                    ? Path.Combine(configDir, "config.json")
                    : null;

                var cfg = AppWorkspaceConfig.LoadOrDefault(configFile);
                if (!string.IsNullOrWhiteSpace(configDir))
                {
                    cfg.CacheFolder = Path.Combine(configDir, "Cache");
                    cfg.ProxiesFolder = Path.Combine(configDir, "Proxies");
                    cfg.LogsFolder = Path.Combine(configDir, "Logs");
                }
                if (!string.IsNullOrWhiteSpace(draftsDir)) cfg.BaseDraftsFolder = draftsDir;
                if (!string.IsNullOrWhiteSpace(presetsDir)) cfg.PresetsFolder = presetsDir;
                cfg.WorkspaceConfigured = true;
                PresetDirectoryInitializer.EnsureInitialized(cfg);
                GlTransitionsSksl.ExportStarterCustomShaders(Path.Combine(cfg.PresetsFolder, "Transitions"));
                cfg.Save(configFile);
                await stdout.WriteLineAsync($"Workspace prêt : Drafts='{cfg.BaseDraftsFolder}', Presets='{cfg.PresetsFolder}'");
                return 0;
            }

            default:
                await stderr.WriteLineAsync($"Sous-commande inconnue : '{args[0]}'.");
                PrintUsage(stdout);
                return 1;
        }
    }

    private static string? GetOption(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private static void PrintUsage(TextWriter stdout)
    {
        stdout.WriteLine("""
            OpenCraft Studio CLI (.NET 10) — Moteur vidéo, photo, colorimétrie & MCP
            Commandes :
              info                              Affiche l'état du moteur et de FFmpeg
              list-commands                     Liste toutes les commandes du registre ArtCraft
              exec <id> [--json '{...}']        Exécute une commande sur le projet
              batch <script.json>               Exécute une séquence JSON de commandes
              mcp [--project file.ocproj]       Démarre le serveur MCP JSON-RPC 2.0 sur stdio
            """);
    }
}
