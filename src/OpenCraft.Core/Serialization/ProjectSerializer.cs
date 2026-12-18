using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenCraft.Core.Serialization;

public static class ProjectSerializer
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string Serialize(ProjectDocument document) =>
        JsonSerializer.Serialize(document, JsonOptions);

    public static ProjectDocument Deserialize(string json) =>
        JsonSerializer.Deserialize<ProjectDocument>(json, JsonOptions)
        ?? throw new InvalidDataException("Impossible de désérialiser le document projet .ocproj.");

    /// <summary>
    /// Atomic write (.tmp -> rename) so project files are never half-written or corrupted on crash.
    /// </summary>
    public static void SaveToFile(ProjectDocument document, string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        document.FilePath = filePath;
        string tmpPath = filePath + ".tmp";
        File.WriteAllText(tmpPath, Serialize(document));
        File.Move(tmpPath, filePath, overwrite: true);
    }

    public static ProjectDocument LoadFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Fichier projet .ocproj introuvable.", filePath);
        var doc = Deserialize(File.ReadAllText(filePath));
        doc.FilePath = filePath;
        return doc;
    }

    public static ProjectDocument Clone(ProjectDocument document) => document.Clone();
}
