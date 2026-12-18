using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenCraft.Core.AI;

public sealed record AiColorConfig
{
    public string SchemaVersion { get; init; } = "1.0.0";
    public bool Enabled { get; init; } = true;
    public string ActiveEngine { get; init; } = "local_pixel_analyzer";
    public string TargetStyle { get; init; } = "BalancedCinema";
    public bool ProtectSkinTones { get; init; } = true;
    public bool AutoRecommendLut { get; init; } = true;
    public float TargetMidtoneLuma { get; init; } = 0.46f;
    public float TargetContrastRatio { get; init; } = 0.62f;
    public float MaxHighlightClipPercent { get; init; } = 1.5f;
    public float MaxShadowCrushPercent { get; init; } = 2.0f;
    public ExternalAiVisionModelConfig ExternalModel { get; init; } = new();
    public List<AiGradingStylePreset> StylePresets { get; init; } =
    [
        new("BalancedCinema", "Cinéma Équilibré (Rec.709)", 0.46f, 0.14f, 1.06f, 0.12f, "builtin:kodak_2383"),
        new("CommercialClean", "Pub / Commercial Net", 0.52f, 0.10f, 1.12f, 0.18f, "builtin:vivid_pop"),
        new("MoodyBlockbuster", "Blockbuster Sombre (Teal & Orange)", 0.40f, 0.24f, 1.04f, 0.10f, "builtin:teal_orange"),
        new("PortraitEditorial", "Portrait Luxe & Peaux Naturelles", 0.50f, 0.08f, 0.96f, 0.14f, "builtin:portra_warm"),
        new("DocumentaryLog", "Documentaire Organique (Fuji)", 0.47f, 0.06f, 0.94f, 0.08f, "builtin:fuji_eterna")
    ];
}

public sealed record ExternalAiVisionModelConfig
{
    public bool Enabled { get; init; } = false;
    public string Provider { get; init; } = "ollama_local";
    public string EndpointUrl { get; init; } = "http://127.0.0.1:11434/v1/chat/completions";
    public string ModelName { get; init; } = "qwen2.5-vl:7b";
    public string ApiKeyEnvVar { get; init; } = "OPENCRAFT_AI_API_KEY";
    public int TimeoutSeconds { get; init; } = 25;
}

public sealed record AiGradingStylePreset(
    string Id,
    string DisplayName,
    float TargetMidtone,
    float ContrastBoost,
    float TargetSaturation,
    float TargetVibrance,
    string RecommendedLutId);

[JsonSerializable(typeof(AiColorConfig))]
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true)]
public partial class AiColorJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Manages optional AI colorimetry configuration stored in Presets/AI/ai-color-config.json.
/// Works 100% locally offline via pixel/vectorscope analysis, with optional external Vision LLM endpoint.
/// </summary>
public static class AiColorConfigStore
{
    public const string FileName = "ai-color-config.json";

    public static string EnsureConfigFile(string aiPresetsDir)
    {
        Directory.CreateDirectory(aiPresetsDir);
        string path = Path.Combine(aiPresetsDir, FileName);
        if (!File.Exists(path))
        {
            string json = JsonSerializer.Serialize(new AiColorConfig(), AiColorJsonContext.Default.AiColorConfig);
            File.WriteAllText(path, json);
        }
        return path;
    }

    public static AiColorConfig LoadOrDefault(string aiPresetsDir)
    {
        try
        {
            string path = EnsureConfigFile(aiPresetsDir);
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize(json, AiColorJsonContext.Default.AiColorConfig)
                   ?? new AiColorConfig();
        }
        catch
        {
            return new AiColorConfig();
        }
    }

    public static void Save(string aiPresetsDir, AiColorConfig config)
    {
        Directory.CreateDirectory(aiPresetsDir);
        string path = Path.Combine(aiPresetsDir, FileName);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, AiColorJsonContext.Default.AiColorConfig));
        File.Move(tmp, path, overwrite: true);
    }
}
