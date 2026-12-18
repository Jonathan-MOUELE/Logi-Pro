using System.Text.Json;
using OpenCraft.Core.Serialization;
using OpenCraft.Engine;

namespace OpenCraft.Automation.Mcp;

/// <summary>
/// Zero-dependency Model Context Protocol (MCP) JSON-RPC 2.0 stdio server exposing every StudioSession command and live project resources.
/// </summary>
public sealed class McpStdioServer
{
    private readonly StudioSession _session;

    public McpStdioServer(StudioSession session)
    {
        _session = session;
    }

    public async Task RunAsync(TextReader input, TextWriter output, TextWriter? diagnosticsLog = null, CancellationToken ct = default)
    {
        diagnosticsLog?.WriteLine("[OpenCraft MCP] Server listening on stdio (protocol 2024-11-05).");

        string? line;
        while (!ct.IsCancellationRequested && (line = await input.ReadLineAsync(ct)) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            string? responseJson = ProcessLine(line, diagnosticsLog);
            if (responseJson != null)
            {
                await output.WriteLineAsync(responseJson);
                await output.FlushAsync(ct);
            }
        }
    }

    public string? ProcessLine(string rawJson, TextWriter? diagnosticsLog = null)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawJson);
        }
        catch (Exception ex)
        {
            diagnosticsLog?.WriteLine($"[OpenCraft MCP] Invalid JSON: {ex.Message}");
            return BuildErrorResponse(null, -32700, "Parse error");
        }

        using (doc)
        {
            var root = doc.RootElement;
            JsonElement? idEl = root.TryGetProperty("id", out var idProp) ? idProp.Clone() : null;
            string? method = root.TryGetProperty("method", out var mProp) ? mProp.GetString() : null;
            JsonElement? paramsEl = root.TryGetProperty("params", out var pProp) ? pProp.Clone() : null;

            if (string.IsNullOrWhiteSpace(method))
                return idEl.HasValue ? BuildErrorResponse(idEl, -32600, "Invalid Request: missing method") : null;

            // Notifications have no id and expect no response
            if (!idEl.HasValue || method.StartsWith("notifications/", StringComparison.Ordinal))
                return null;

            try
            {
                object result = method switch
                {
                    "initialize" => HandleInitialize(),
                    "ping" => new { },
                    "tools/list" => HandleToolsList(),
                    "tools/call" => HandleToolsCall(paramsEl),
                    "resources/list" => HandleResourcesList(),
                    "resources/read" => HandleResourcesRead(paramsEl),
                    _ => throw new KeyNotFoundException($"Method not found: {method}")
                };

                return BuildSuccessResponse(idEl.Value, result);
            }
            catch (KeyNotFoundException knf)
            {
                return BuildErrorResponse(idEl, -32601, knf.Message);
            }
            catch (Exception ex)
            {
                diagnosticsLog?.WriteLine($"[OpenCraft MCP] Error handling '{method}': {ex.Message}");
                return BuildErrorResponse(idEl, -32603, ex.Message);
            }
        }
    }

    private static object HandleInitialize() => new
    {
        protocolVersion = "2024-11-05",
        serverInfo = new
        {
            name = "opencraft-studio",
            version = "1.0.0"
        },
        capabilities = new
        {
            tools = new { },
            resources = new { }
        }
    };

    private object HandleToolsList()
    {
        var tools = _session.Registry.GetAllDescriptors().Select(d =>
        {
            using var schemaDoc = JsonDocument.Parse(d.InputJsonSchema);
            return new
            {
                name = d.Id.Replace('.', '_'),
                description = $"[{d.Category}] {d.Description} (ID: {d.Id})",
                inputSchema = schemaDoc.RootElement.Clone()
            };
        }).ToList();

        return new { tools };
    }

    private object HandleToolsCall(JsonElement? paramsEl)
    {
        string? name = paramsEl is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty("name", out var np)
            ? np.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(name))
            return new
            {
                isError = true,
                content = new[] { new { type = "text", text = "Paramètre 'name' manquant dans tools/call." } }
            };

        JsonElement? args = paramsEl is { ValueKind: JsonValueKind.Object } pObj && pObj.TryGetProperty("arguments", out var ap)
            ? ap.Clone()
            : null;

        var res = _session.Execute(name, args);
        string payload = JsonSerializer.Serialize(new
        {
            res.Success,
            res.Message,
            res.Data
        }, ProjectSerializer.JsonOptions);

        return new
        {
            isError = !res.Success,
            content = new[] { new { type = "text", text = payload } }
        };
    }

    private static object HandleResourcesList() => new
    {
        resources = new[]
        {
            new
            {
                uri = "opencraft://project/state",
                name = "État du projet OpenCraft (.ocproj)",
                description = "Document JSON complet du projet actif (timeline, médias, colorimétrie, photo).",
                mimeType = "application/json"
            },
            new
            {
                uri = "opencraft://commands/catalog",
                name = "Catalogue des commandes OpenCraft",
                description = "Liste complète des commandes enregistrées et schémas JSON.",
                mimeType = "application/json"
            }
        }
    };

    private object HandleResourcesRead(JsonElement? paramsEl)
    {
        string? uri = paramsEl is { ValueKind: JsonValueKind.Object } obj && obj.TryGetProperty("uri", out var up)
            ? up.GetString()
            : null;

        return uri switch
        {
            "opencraft://project/state" => new
            {
                contents = new[]
                {
                    new
                    {
                        uri,
                        mimeType = "application/json",
                        text = ProjectSerializer.Serialize(_session.Project)
                    }
                }
            },
            "opencraft://commands/catalog" => new
            {
                contents = new[]
                {
                    new
                    {
                        uri,
                        mimeType = "application/json",
                        text = JsonSerializer.Serialize(_session.Registry.GetAllDescriptors(), ProjectSerializer.JsonOptions)
                    }
                }
            },
            _ => throw new KeyNotFoundException($"Resource URI introuvable : {uri}")
        };
    }

    private static string BuildSuccessResponse(JsonElement id, object result)
    {
        return JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id,
            result
        }, ProjectSerializer.JsonOptions).Replace("\r\n", " ").Replace("\n", " ");
    }

    private static string BuildErrorResponse(JsonElement? id, int code, string message)
    {
        object idVal = id.HasValue ? id.Value : null!;
        return JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = idVal,
            error = new { code, message }
        }, ProjectSerializer.JsonOptions).Replace("\r\n", " ").Replace("\n", " ");
    }
}
