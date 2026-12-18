using System.Text.Json;

namespace OpenCraft.Engine.Commands;

public sealed record CommandDescriptor(
    string Id,
    string Category,
    string Description,
    string InputJsonSchema,
    bool MutatesState = true);

public sealed record CommandResult(bool Success, string Message, object? Data = null)
{
    public static CommandResult Ok(string message, object? data = null) => new(true, message, data);
    public static CommandResult Fail(string message) => new(false, message);
}

public sealed record CommandLogEntry(
    DateTimeOffset Timestamp,
    string CommandId,
    bool Success,
    string Message,
    string? ArgsJson);

public sealed class SessionChangedEventArgs(string commandId, bool stateMutated) : EventArgs
{
    public string CommandId { get; } = commandId;
    public bool StateMutated { get; } = stateMutated;
}

public interface ICommandHandler
{
    CommandDescriptor Descriptor { get; }
    CommandResult Execute(StudioSession session, JsonElement? args);
}

public sealed class DelegateCommandHandler(
    CommandDescriptor descriptor,
    Func<StudioSession, JsonElement?, CommandResult> handler) : ICommandHandler
{
    public CommandDescriptor Descriptor { get; } = descriptor;

    public CommandResult Execute(StudioSession session, JsonElement? args) => handler(session, args);
}

public sealed class CommandRegistry
{
    private readonly Dictionary<string, ICommandHandler> _handlers = new(StringComparer.OrdinalIgnoreCase);

    public void Register(ICommandHandler handler)
    {
        _handlers[handler.Descriptor.Id] = handler;
    }

    public void Register(
        string id,
        string category,
        string description,
        string inputJsonSchema,
        bool mutatesState,
        Func<StudioSession, JsonElement?, CommandResult> handler)
    {
        Register(new DelegateCommandHandler(
            new CommandDescriptor(id, category, description, inputJsonSchema, mutatesState),
            handler));
    }

    public ICommandHandler? Resolve(string commandId)
    {
        if (_handlers.TryGetValue(commandId, out var handler))
            return handler;

        // Also resolve MCP snake_case alias (e.g. color_set_primary -> color.set_primary)
        string dotted = commandId.Replace('_', '.');
        if (_handlers.TryGetValue(dotted, out handler))
            return handler;

        // First underscore only (e.g. timeline_split_clip -> timeline.split_clip)
        int firstUnderscore = commandId.IndexOf('_');
        if (firstUnderscore > 0)
        {
            string catDotted = string.Concat(commandId.AsSpan(0, firstUnderscore), ".", commandId.AsSpan(firstUnderscore + 1));
            if (_handlers.TryGetValue(catDotted, out handler))
                return handler;
        }

        return null;
    }

    public IReadOnlyList<CommandDescriptor> GetAllDescriptors() =>
        _handlers.Values.Select(h => h.Descriptor).OrderBy(d => d.Category).ThenBy(d => d.Id).ToList();
}

internal static class JsonArgHelpers
{
    public static string? GetString(this JsonElement? args, string key, string? fallback = null)
    {
        if (args is not { ValueKind: JsonValueKind.Object } obj) return fallback;
        if (obj.TryGetProperty(key, out var prop) && prop.ValueKind == JsonValueKind.String)
            return prop.GetString() ?? fallback;
        return fallback;
    }

    public static double? GetDouble(this JsonElement? args, string key)
    {
        if (args is not { ValueKind: JsonValueKind.Object } obj) return null;
        if (obj.TryGetProperty(key, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out double v))
            return v;
        return null;
    }

    public static float? GetFloat(this JsonElement? args, string key)
    {
        double? d = GetDouble(args, key);
        return d.HasValue ? (float)d.Value : null;
    }

    public static int? GetInt(this JsonElement? args, string key)
    {
        if (args is not { ValueKind: JsonValueKind.Object } obj) return null;
        if (obj.TryGetProperty(key, out var prop) && prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out int v))
            return v;
        return null;
    }

    public static bool? GetBool(this JsonElement? args, string key)
    {
        if (args is not { ValueKind: JsonValueKind.Object } obj) return null;
        if (obj.TryGetProperty(key, out var prop) && (prop.ValueKind == JsonValueKind.True || prop.ValueKind == JsonValueKind.False))
            return prop.GetBoolean();
        return null;
    }
}
