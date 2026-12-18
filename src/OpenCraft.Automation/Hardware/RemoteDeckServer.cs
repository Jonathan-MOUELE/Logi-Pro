using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OpenCraft.Automation.Hardware;

public sealed record DeckCommandRequest(string Command, JsonElement? Args);

public sealed record AdaptivePreviewProfile(int JpegQuality, int TargetFps, int MaxWidth);

public sealed record RemoteCompanionTelemetry(int ActiveClients, int MaxClients, long TotalBytesSent, int LockedOutIps, bool LanEnabled);

/// <summary>
/// Hardened HTTP/JSON Companion Bridge & Installable Android + iOS PWA Control Deck for Logi Pro V9.
/// Security: constant-time 6-digit Pairing PIN, 5-attempt brute-force lockout (HTTP 429), strict command allowlist,
/// 64 KB command body cap, chunked authenticated Phone->PC upload (allowlisted media extensions, 2 GB cap, path sanitization),
/// max 2 concurrent clients, 30s idle auto-drop, and zero-CPU preview pause when 0 clients are connected.
/// </summary>
public sealed class RemoteDeckServer : IDisposable
{
    private const int MaxBodyBytes = 64 * 1024;
    public const long MaxUploadBytes = 2L * 1024L * 1024L * 1024L; // 2 GB cap
    public const int MaxFailedPinAttempts = 5;
    private static readonly TimeSpan PinLockoutDuration = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ClientIdleTimeout = TimeSpan.FromSeconds(30);

    private static readonly HashSet<string> AllowedUploadExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".heic", ".webp", ".mp4", ".mov", ".m4v", ".mp3", ".wav", ".m4a", ".aac"
    };

    private static readonly HashSet<string> AllowedRemoteCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "ui.toggle_play",
        "ui.step_back",
        "ui.step_forward",
        "ui.set_workspace",
        "ui.set_theme",
        "timeline.split_clip",
        "timeline.add_marker",
        "timeline.add_track",
        "timeline.duplicate_clip",
        "timeline.freeze_frame",
        "timeline.toggle_reverse",
        "timeline.seek",
        "timeline.add_text_clip",
        "project.undo",
        "project.redo",
        "color.toggle_bypass",
        "color.set_primary",
        "color.set_lut",
        "color.reset",
        "color.auto_balance",
        "filter.add",
        "filter.clear_all"
    };

    private readonly ConcurrentDictionary<string, DateTime> _activeClients = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (int Failures, DateTime LockoutUntilUtc)> _pinAttempts = new(StringComparer.OrdinalIgnoreCase);
    private long _totalBytesSent;

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;

    public bool IsRunning => _listener is { IsListening: true };
    public int Port { get; private set; }
    public bool LanEnabled { get; private set; }
    public string PairingPin { get; private set; } = "000000";
    public bool RequirePinOnLoopback { get; set; }
    public int MaxClients { get; set; } = 2;
    public string? UploadImportFolder { get; set; }
    public string LocalIpAddress { get; private set; } = "127.0.0.1";
    public string BaseUrl => $"http://127.0.0.1:{Port}/";
    public string LanCompanionUrl => LanEnabled
        ? $"http://{LocalIpAddress}:{Port}/?pin={PairingPin}"
        : $"http://127.0.0.1:{Port}/?pin={PairingPin}";

    public bool HasActiveClients
    {
        get
        {
            PruneIdleClients();
            return !_activeClients.IsEmpty;
        }
    }

    public Func<object>? StatusProvider { get; set; }
    public Func<object>? CommandsProvider { get; set; }
    public Func<string, string?, object>? CommandExecutor { get; set; }
    public Func<byte[]?>? PreviewJpegProvider { get; set; }
    public Func<string?>? LatestExportFileProvider { get; set; }
    public event Action<string>? ActivityLogged;
    public event Action<string>? MediaReceived;

    public static bool IsCommandAllowed(string command) =>
        !string.IsNullOrWhiteSpace(command) && AllowedRemoteCommands.Contains(command.Trim());

    public static bool IsUploadExtensionAllowed(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        string ext = Path.GetExtension(fileName);
        return !string.IsNullOrWhiteSpace(ext) && AllowedUploadExtensions.Contains(ext);
    }

    public static string? SanitizeUploadFileName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return null;
        if (rawName.Contains("..") || rawName.Contains('/') || rawName.Contains('\\') || rawName.Contains('\0'))
            return null;
        string clean = Path.GetFileName(rawName.Trim());
        if (string.IsNullOrWhiteSpace(clean) || !IsUploadExtensionAllowed(clean)) return null;
        var invalid = Path.GetInvalidFileNameChars();
        clean = new string(clean.Where(c => !invalid.Contains(c)).ToArray());
        return string.IsNullOrWhiteSpace(clean) ? null : clean;
    }

    /// <summary>Pure adaptive quality calculator protecting phone battery and Wi-Fi bandwidth.</summary>
    public static AdaptivePreviewProfile ComputeAdaptivePreview(double rttMs, int lastPayloadBytes)
    {
        if (rttMs > 450 || lastPayloadBytes > 120_000)
            return new AdaptivePreviewProfile(JpegQuality: 48, TargetFps: 4, MaxWidth: 320);
        if (rttMs > 220 || lastPayloadBytes > 75_000)
            return new AdaptivePreviewProfile(JpegQuality: 62, TargetFps: 8, MaxWidth: 420);
        if (rttMs > 90)
            return new AdaptivePreviewProfile(JpegQuality: 74, TargetFps: 12, MaxWidth: 480);
        return new AdaptivePreviewProfile(JpegQuality: 84, TargetFps: 15, MaxWidth: 560);
    }

    public bool VerifyPinWithLockout(string clientKey, string? providedPin, out bool isLockedOut)
    {
        isLockedOut = false;
        var now = DateTime.UtcNow;
        if (_pinAttempts.TryGetValue(clientKey, out var state) && state.LockoutUntilUtc > now)
        {
            isLockedOut = true;
            return false;
        }

        bool valid = !string.IsNullOrWhiteSpace(providedPin) && ConstantTimeEquals(providedPin.Trim(), PairingPin);
        if (valid)
        {
            _pinAttempts.TryRemove(clientKey, out _);
            return true;
        }

        int fails = (state.LockoutUntilUtc <= now && state.Failures >= MaxFailedPinAttempts ? 0 : state.Failures) + 1;
        DateTime lockUntil = fails >= MaxFailedPinAttempts ? now + PinLockoutDuration : DateTime.MinValue;
        _pinAttempts[clientKey] = (fails, lockUntil);
        isLockedOut = lockUntil > now;
        return false;
    }

    public bool TryRegisterClientActivity(string clientKey)
    {
        PruneIdleClients();
        if (_activeClients.ContainsKey(clientKey))
        {
            _activeClients[clientKey] = DateTime.UtcNow;
            return true;
        }
        if (_activeClients.Count >= Math.Max(1, MaxClients))
            return false;
        _activeClients[clientKey] = DateTime.UtcNow;
        return true;
    }

    public void PruneIdleClients(DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        foreach (var kv in _activeClients)
        {
            if (now - kv.Value > ClientIdleTimeout)
                _activeClients.TryRemove(kv.Key, out _);
        }
    }

    public RemoteCompanionTelemetry GetTelemetry()
    {
        PruneIdleClients();
        int locked = _pinAttempts.Values.Count(v => v.LockoutUntilUtc > DateTime.UtcNow);
        return new RemoteCompanionTelemetry(_activeClients.Count, MaxClients, Interlocked.Read(ref _totalBytesSent), locked, LanEnabled);
    }

    private static bool ConstantTimeEquals(string a, string b)
    {
        byte[] ba = Encoding.UTF8.GetBytes(a);
        byte[] bb = Encoding.UTF8.GetBytes(b);
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }

    public void Start(int port = 17890, bool allowLan = false, string? pairingPin = null)
    {
        Stop();
        Port = Math.Clamp(port, 1024, 65535);
        PairingPin = string.IsNullOrWhiteSpace(pairingPin) ? "482910" : pairingPin.Trim();
        LocalIpAddress = GetPrimaryLocalIpv4() ?? "127.0.0.1";
        LanEnabled = false;
        _activeClients.Clear();
        _pinAttempts.Clear();

        if (allowLan)
        {
            try
            {
                var lanListener = new HttpListener();
                lanListener.Prefixes.Add($"http://+:{Port}/");
                lanListener.Start();
                _listener = lanListener;
                LanEnabled = true;
            }
            catch
            {
                var localListener = new HttpListener();
                localListener.Prefixes.Add($"http://127.0.0.1:{Port}/");
                localListener.Start();
                _listener = localListener;
                LanEnabled = false;
            }
        }
        else
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            _listener.Start();
        }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _acceptTask = Task.Run(() => AcceptLoopAsync(ct), ct);
        ActivityLogged?.Invoke(LanEnabled
            ? $"Companion Android & iOS LAN actif sur {LanCompanionUrl} (PIN {PairingPin})"
            : $"Companion local actif sur {BaseUrl} (PIN {PairingPin})");
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); _listener?.Close(); } catch { }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        _acceptTask = null;
        _activeClients.Clear();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        var listener = _listener;
        if (listener == null) return;

        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            try
            {
                var ctx = await listener.GetContextAsync();
                _ = Task.Run(() => HandleContextAsync(ctx), ct);
            }
            catch { break; }
        }
    }

    private bool CheckAuth(HttpListenerRequest req, out int failStatus)
    {
        failStatus = 401;
        string clientIp = req.RemoteEndPoint?.Address?.ToString() ?? "unknown";
        bool isLoopback = req.RemoteEndPoint?.Address is { } addr && IPAddress.IsLoopback(addr);

        if (isLoopback && !RequirePinOnLoopback)
        {
            string? origin = req.Headers["Origin"];
            if (!string.IsNullOrWhiteSpace(origin) && !IsTrustedLocalOrigin(origin))
                return false;
            return true;
        }

        string? token = req.Headers["X-OpenCraft-Token"] ?? req.QueryString["pin"];
        if (VerifyPinWithLockout(clientIp, token, out bool locked))
            return true;
        if (locked) failStatus = 429;
        return false;
    }

    private bool IsTrustedLocalOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;
        return uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
               || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
               || uri.Host.Equals(LocalIpAddress, StringComparison.OrdinalIgnoreCase);
    }

    private async Task HandleContextAsync(HttpListenerContext ctx)
    {
        try
        {
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";

            string? origin = ctx.Request.Headers["Origin"];
            if (!string.IsNullOrWhiteSpace(origin) && IsTrustedLocalOrigin(origin))
            {
                ctx.Response.Headers["Access-Control-Allow-Origin"] = origin;
                ctx.Response.Headers["Vary"] = "Origin";
            }
            ctx.Response.Headers["Access-Control-Allow-Headers"] = "Content-Type, X-OpenCraft-Token, X-Upload-Filename";
            ctx.Response.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";

            if (ctx.Request.HttpMethod == "OPTIONS")
            {
                ctx.Response.StatusCode = 204;
                ctx.Response.Close();
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath.ToLowerInvariant() ?? "/";
            string clientKey = ctx.Request.RemoteEndPoint?.Address?.ToString() ?? "local";

            if (path == "/manifest.json")
            {
                await WriteTextAsync(ctx.Response, 200, "application/manifest+json; charset=utf-8", PwaManifestJson);
                return;
            }
            if (path == "/sw.js")
            {
                await WriteTextAsync(ctx.Response, 200, "application/javascript; charset=utf-8", ServiceWorkerJs);
                return;
            }
            if (path == "/apple-touch-icon.png" || path == "/icon.svg")
            {
                await WriteTextAsync(ctx.Response, 200, "image/svg+xml; charset=utf-8", AppIconSvg);
                return;
            }
            if (path == "/api/guide")
            {
                await WriteJsonAsync(ctx.Response, 200, BuildStudioGuidePayload());
                return;
            }

            if (path == "/api/status")
            {
                if (!CheckAuth(ctx.Request, out int st))
                {
                    await WriteJsonAsync(ctx.Response, st, new { success = false, message = st == 429 ? "Trop d'essais PIN — patientez 60 s." : "PIN d'appairage requis (X-OpenCraft-Token)." });
                    return;
                }
                TryRegisterClientActivity(clientKey);
                var payload = StatusProvider?.Invoke() ?? new { status = "ok" };
                await WriteJsonAsync(ctx.Response, 200, payload);
                return;
            }

            if (path == "/api/preview.jpg")
            {
                if (!CheckAuth(ctx.Request, out int st)) { ctx.Response.StatusCode = st; ctx.Response.Close(); return; }
                if (!TryRegisterClientActivity(clientKey)) { ctx.Response.StatusCode = 503; ctx.Response.Close(); return; }
                byte[]? jpg = PreviewJpegProvider?.Invoke();
                if (jpg == null || jpg.Length == 0) { ctx.Response.StatusCode = 204; ctx.Response.Close(); return; }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "image/jpeg";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.ContentLength64 = jpg.Length;
                await ctx.Response.OutputStream.WriteAsync(jpg);
                Interlocked.Add(ref _totalBytesSent, jpg.Length);
                ctx.Response.Close();
                return;
            }

            if (path == "/api/exports/latest")
            {
                if (!CheckAuth(ctx.Request, out int st)) { ctx.Response.StatusCode = st; ctx.Response.Close(); return; }
                string? exportFile = LatestExportFileProvider?.Invoke();
                if (string.IsNullOrWhiteSpace(exportFile) || !File.Exists(exportFile))
                {
                    await WriteJsonAsync(ctx.Response, 404, new { success = false, message = "Aucun fichier exporté pour le moment. Exportez depuis l'onglet Exporter." });
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.Headers["Content-Disposition"] = $"attachment; filename=\"{Path.GetFileName(exportFile)}\"";
                await using var fs = File.OpenRead(exportFile);
                ctx.Response.ContentLength64 = fs.Length;
                await fs.CopyToAsync(ctx.Response.OutputStream);
                Interlocked.Add(ref _totalBytesSent, fs.Length);
                ctx.Response.Close();
                return;
            }

            if (path == "/api/upload" && ctx.Request.HttpMethod == "POST")
            {
                if (!CheckAuth(ctx.Request, out int st))
                {
                    await WriteJsonAsync(ctx.Response, st, new { success = false, message = "PIN requis pour envoyer un média." });
                    return;
                }
                string? safeName = SanitizeUploadFileName(ctx.Request.Headers["X-Upload-Filename"] ?? ctx.Request.QueryString["name"]);
                if (safeName == null)
                {
                    await WriteJsonAsync(ctx.Response, 400, new { success = false, message = "Nom de fichier ou extension refusé (jpg/png/heic/webp/mp4/mov/mp3/wav/m4a uniquement)." });
                    return;
                }
                if (ctx.Request.ContentLength64 > MaxUploadBytes)
                {
                    await WriteJsonAsync(ctx.Response, 413, new { success = false, message = "Fichier > 2 Go refusé." });
                    return;
                }

                string destDir = !string.IsNullOrWhiteSpace(UploadImportFolder)
                    ? UploadImportFolder
                    : Path.Combine(Path.GetTempPath(), "LogiPro_PhoneUploads");
                Directory.CreateDirectory(destDir);

                string destPath = Path.Combine(destDir, $"{DateTime.Now:yyyyMMdd_HHmmss}_{safeName}");
                long written = 0;
                byte[] chunk = new byte[64 * 1024];
                await using (var fs = File.Create(destPath))
                {
                    int n;
                    while ((n = await ctx.Request.InputStream.ReadAsync(chunk)) > 0)
                    {
                        written += n;
                        if (written > MaxUploadBytes)
                        {
                            fs.Close();
                            try { File.Delete(destPath); } catch { }
                            await WriteJsonAsync(ctx.Response, 413, new { success = false, message = "Limite 2 Go dépassée." });
                            return;
                        }
                        await fs.WriteAsync(chunk.AsMemory(0, n));
                    }
                }
                ActivityLogged?.Invoke($"Média reçu depuis mobile : {safeName} ({written / 1024} Ko)");
                MediaReceived?.Invoke(destPath);
                await WriteJsonAsync(ctx.Response, 200, new { success = true, file = safeName, bytes = written });
                return;
            }

            if (path == "/api/commands")
            {
                if (!CheckAuth(ctx.Request, out int st))
                {
                    await WriteJsonAsync(ctx.Response, st, new { success = false, message = "PIN requis." });
                    return;
                }
                var payload = CommandsProvider?.Invoke() ?? Array.Empty<object>();
                await WriteJsonAsync(ctx.Response, 200, payload);
                return;
            }

            if (path == "/api/command" && ctx.Request.HttpMethod == "POST")
            {
                if (!CheckAuth(ctx.Request, out int st))
                {
                    await WriteJsonAsync(ctx.Response, st, new { success = false, message = st == 429 ? "PIN verrouillé 60 s." : "Non autorisé : vérifiez le PIN Companion." });
                    return;
                }
                if (ctx.Request.ContentLength64 > MaxBodyBytes)
                {
                    await WriteJsonAsync(ctx.Response, 413, new { success = false, message = "Requête trop volumineuse (>64 Ko)." });
                    return;
                }

                byte[] buf = new byte[MaxBodyBytes + 1];
                int readTotal = 0;
                while (readTotal < buf.Length)
                {
                    int n = await ctx.Request.InputStream.ReadAsync(buf.AsMemory(readTotal, buf.Length - readTotal));
                    if (n <= 0) break;
                    readTotal += n;
                }
                if (readTotal > MaxBodyBytes)
                {
                    await WriteJsonAsync(ctx.Response, 413, new { success = false, message = "Requête trop volumineuse (>64 Ko)." });
                    return;
                }

                string body = Encoding.UTF8.GetString(buf, 0, readTotal);
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                string cmd = doc.RootElement.TryGetProperty("command", out var cEl) ? cEl.GetString() ?? "" : "";
                string? argsJson = doc.RootElement.TryGetProperty("args", out var aEl) ? aEl.GetRawText() : null;

                if (!IsCommandAllowed(cmd))
                {
                    await WriteJsonAsync(ctx.Response, 403, new { success = false, message = $"Commande '{cmd}' non autorisée via l'API distante." });
                    return;
                }

                TryRegisterClientActivity(clientKey);
                var result = CommandExecutor?.Invoke(cmd, argsJson) ?? new { success = false, message = "No handler" };
                ActivityLogged?.Invoke($"Companion API -> {cmd}");
                await WriteJsonAsync(ctx.Response, 200, result);
                return;
            }

            if (path == "/" || path == "/index.html")
            {
                await WriteTextAsync(ctx.Response, 200, "text/html; charset=utf-8", MobileCompanionHtml);
                return;
            }

            ctx.Response.StatusCode = 404;
            ctx.Response.Close();
        }
        catch
        {
            try { ctx.Response.Close(); } catch { }
        }
    }

    private static object BuildStudioGuidePayload() => new
    {
        title = "Guide Studio Logi Pro V9",
        steps = new[]
        {
            new { step = 1, title = "Importer depuis le téléphone", detail = "Envoyez vos photos/vidéos iPhone/Android directement dans le pool média Logi Pro via le bouton Envoyer média." },
            new { step = 2, title = "Mode Simple & Transitions", detail = "Montez vite sur 3 pistes (Texte, Vidéo, Audio) et glissez les transitions directement entre deux clips." },
            new { step = 3, title = "Couleur, Grain & 168 Filtres", detail = "Empilez plusieurs filtres avec interrupteur On/Off et ajustez le grain pellicule cinéma 8mm/16mm/35mm." },
            new { step = 4, title = "Audio & Compositeur Cubes", detail = "Créez vos prods avec 32 Cubes sonores + vos samples perso et envoyez sur la timeline." },
            new { step = 5, title = "Partage & Export", detail = "Téléchargez le dernier export sur votre téléphone via le lien Wi-Fi sécurisé par PIN." }
        }
    };

    public static string? GetPrimaryLocalIpv4()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        return ua.Address.ToString();
                }
            }
        }
        catch { }
        return null;
    }

    private static async Task WriteJsonAsync(HttpListenerResponse resp, int status, object payload) =>
        await WriteTextAsync(resp, status, "application/json; charset=utf-8", JsonSerializer.Serialize(payload));

    private static async Task WriteTextAsync(HttpListenerResponse resp, int status, string contentType, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        resp.StatusCode = status;
        resp.ContentType = contentType;
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes);
        resp.Close();
    }

    public void Dispose() => Stop();

    private const string PwaManifestJson = """
{
  "name": "Logi Pro Companion (Android & iOS)",
  "short_name": "Logi Pro",
  "start_url": "/",
  "display": "standalone",
  "background_color": "#0A0B0F",
  "theme_color": "#FF2D46",
  "icons": [{ "src": "/icon.svg", "sizes": "any", "type": "image/svg+xml" }]
}
""";

    private const string ServiceWorkerJs = """
self.addEventListener('install', e => self.skipWaiting());
self.addEventListener('activate', e => e.waitUntil(clients.claim()));
""";

    private const string AppIconSvg = """
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128"><rect width="128" height="128" rx="28" fill="#0B0D14"/><rect x="12" y="12" width="104" height="104" rx="22" fill="#FF2D46"/><polygon points="50,38 96,64 50,90" fill="#FFFFFF"/></svg>
""";

    private const string MobileCompanionHtml = """
<!doctype html>
<html lang="fr"><head><meta charset="utf-8"/>
<meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1,user-scalable=no,viewport-fit=cover"/>
<meta name="theme-color" content="#FF2D46"/>
<meta name="apple-mobile-web-app-capable" content="yes"/>
<meta name="apple-mobile-web-app-status-bar-style" content="black-translucent"/>
<meta name="apple-mobile-web-app-title" content="Logi Pro"/>
<link rel="apple-touch-icon" href="/apple-touch-icon.png"/>
<link rel="manifest" href="/manifest.json"/>
<title>Logi Pro — Pro Control Deck (Android & iOS)</title>
<style>
:root{--acc:#FF2D46;--bg:#090B10;--card:#131620;--brd:#23293A;--txt:#F1F5F9;--mut:#94A3B8}
*{box-sizing:border-box;-webkit-tap-highlight-color:transparent;touch-action:manipulation}
body{margin:0;padding:calc(10px + env(safe-area-inset-top)) 12px calc(18px + env(safe-area-inset-bottom));background:var(--bg);color:var(--txt);font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif}
.hdr{display:flex;align-items:center;justify-content:space-between;gap:8px;margin-bottom:10px}
.brand{display:flex;align-items:center;gap:8px;font-weight:800;font-size:15px}
.dot{width:10px;height:10px;border-radius:50%;background:var(--acc);box-shadow:0 0 12px var(--acc)}
.card{background:var(--card);border:1px solid var(--brd);border-radius:14px;padding:12px;margin-bottom:10px}
.preview{width:100%;aspect-ratio:16/9;background:#050609;border-radius:10px;object-fit:contain;display:block;border:1px solid var(--brd)}
.row{display:flex;gap:7px;flex-wrap:wrap;align-items:center;margin-top:8px}
.grid{display:grid;grid-template-columns:repeat(3,1fr);gap:8px}
button,label.upbtn{background:#1B2030;color:var(--txt);border:1px solid #2A3248;border-radius:11px;padding:12px 8px;font-weight:700;font-size:12.5px;cursor:pointer;text-align:center;display:inline-block}
button:active,label.upbtn:active{transform:scale(.96);border-color:var(--acc)}
.pri{background:var(--acc);color:#fff;border-color:var(--acc)}
.sec{font-size:10.5px;text-transform:uppercase;letter-spacing:.9px;color:var(--mut);margin:0 0 8px;font-weight:700}
input[type=text],input[type=range]{width:100%;accent-color:var(--acc)}
input[type=text]{background:#0B0E16;border:1px solid var(--brd);color:#fff;border-radius:9px;padding:9px;font-size:13px}
.pill{font-size:11px;padding:4px 9px;border-radius:999px;background:#1C2233;color:var(--mut);border:1px solid var(--brd)}
.swatch{width:26px;height:26px;border-radius:50%;border:2px solid #fff4;padding:0}
.step{padding:8px 10px;background:#0F121B;border-radius:9px;border:1px solid #202638;margin-bottom:6px;font-size:12px}
</style></head><body>
<div class="hdr">
  <div class="brand"><span class="dot"></span>Logi Pro Companion</div>
  <span id="meta" class="pill">Connexion...</span>
</div>

<div class="card">
  <img id="pv" class="preview" alt="Aperçu temps réel Logi Pro"/>
  <div class="row" style="justify-content:space-between">
    <span id="tc" style="font-family:ui-monospace,monospace;font-weight:700;color:var(--acc);font-size:14px">00:00:00:00</span>
    <span id="bw" class="pill">Adaptatif</span>
  </div>
</div>

<div class="card">
  <div class="sec">Transport & Montage</div>
  <div class="grid">
    <button onclick="go('ui.step_back')">Image -1</button>
    <button class="pri" onclick="go('ui.toggle_play')">Lecture / Pause</button>
    <button onclick="go('ui.step_forward')">Image +1</button>
    <button onclick="go('timeline.split_clip')">Couper</button>
    <button onclick="go('timeline.add_marker',{label:'Mobile'})">Marqueur</button>
    <button onclick="go('timeline.duplicate_clip')">Dupliquer</button>
    <button onclick="go('project.undo')">Annuler</button>
    <button onclick="go('project.redo')">Rétablir</button>
    <button onclick="go('timeline.freeze_frame')">Freeze</button>
  </div>
</div>

<div class="card">
  <div class="sec">Téléphone vers PC (Android & iOS)</div>
  <div class="row">
    <label class="upbtn pri" style="flex:1">Envoyer Photo / Vidéo / Audio au PC
      <input id="upf" type="file" accept="image/*,video/*,audio/*" style="display:none" onchange="uploadFile(this.files[0])"/>
    </label>
    <button onclick="downloadLatest()">Récupérer Export</button>
  </div>
  <div id="upst" style="font-size:11.5px;color:var(--mut);margin-top:6px">Transfert direct Wi-Fi local (zéro cloud, 2 Go max).</div>
</div>

<div class="card">
  <div class="sec">Couleur & Thème Studio</div>
  <div class="row" style="margin-bottom:8px">
    <span style="font-size:11.5px;width:72px">Exposition</span>
    <input type="range" min="-2" max="2" step="0.1" value="0" onchange="go('color.set_primary',{target:'clip',exposure:parseFloat(this.value)})"/>
  </div>
  <div class="row" style="margin-bottom:8px">
    <span style="font-size:11.5px;width:72px">Saturation</span>
    <input type="range" min="0" max="2" step="0.05" value="1" onchange="go('color.set_primary',{target:'clip',saturation:parseFloat(this.value)})"/>
  </div>
  <div class="grid">
    <button onclick="go('color.auto_balance',{target:'clip'})">Auto Couleur</button>
    <button onclick="go('color.toggle_bypass',{target:'clip'})">Avant/Après</button>
    <button onclick="go('color.reset',{target:'clip'})">Reset Couleur</button>
  </div>
  <div class="row" style="margin-top:10px">
    <button class="swatch" style="background:#FF2D46" onclick="setTheme('Crimson','#FF2D46')"></button>
    <button class="swatch" style="background:#2D8CFF" onclick="setTheme('CyberBlue','#2D8CFF')"></button>
    <button class="swatch" style="background:#10E88A" onclick="setTheme('EmeraldRgb','#10E88A')"></button>
    <button class="swatch" style="background:#00D1E0" onclick="setTheme('NeonCyan','#00D1E0')"></button>
  </div>
</div>

<div class="card">
  <div class="sec">Appairage Sécurisé (PIN 6 chiffres)</div>
  <div class="row"><input id="pin" type="text" maxlength="6" placeholder="Code PIN" onchange="savePin()"/></div>
  <div id="guide" style="margin-top:8px"></div>
</div>

<script>
if('serviceWorker' in navigator){navigator.serviceWorker.register('/sw.js').catch(()=>{});}
const qs=new URLSearchParams(location.search);
let pin=qs.get('pin')||localStorage.getItem('lp_pin')||'';
if(pin){localStorage.setItem('lp_pin',pin);document.getElementById('pin').value=pin;}
function savePin(){pin=document.getElementById('pin').value.trim();localStorage.setItem('lp_pin',pin);}
async function go(command,args){
  try{
    const r=await fetch('/api/command',{method:'POST',headers:{'Content-Type':'application/json','X-OpenCraft-Token':pin},body:JSON.stringify({command,args:args||{}})});
    const j=await r.json();
    document.getElementById('meta').textContent=j.message||(r.ok?'OK':'PIN requis');
  }catch{document.getElementById('meta').textContent='Hors ligne';}
}
function setTheme(id,hex){document.documentElement.style.setProperty('--acc',hex);go('ui.set_theme',{preset:id});}
async function uploadFile(file){
  if(!file)return;
  const st=document.getElementById('upst');
  st.textContent='Envoi de '+file.name+'...';
  try{
    const r=await fetch('/api/upload?name='+encodeURIComponent(file.name),{method:'POST',headers:{'X-OpenCraft-Token':pin,'X-Upload-Filename':file.name},body:file});
    const j=await r.json();
    st.textContent=r.ok?('Importé dans Logi Pro : '+j.file):('Erreur : '+(j.message||r.status));
  }catch(e){st.textContent='Échec transfert réseau.';}
}
function downloadLatest(){window.open('/api/exports/latest?pin='+encodeURIComponent(pin),'_blank');}
let delayMs=350;
async function poll(){
  if(document.hidden){setTimeout(poll,1500);return;}
  const t0=performance.now();
  try{
    const s=await fetch('/api/status',{headers:{'X-OpenCraft-Token':pin}});
    if(s.ok){const j=await s.json();if(j.timecode)document.getElementById('tc').textContent=j.timecode;document.getElementById('meta').textContent=(j.workspace||'Studio')+' • '+Math.round(performance.now()-t0)+'ms';}
    const p=await fetch('/api/preview.jpg?t='+Date.now(),{headers:{'X-OpenCraft-Token':pin}});
    const rtt=performance.now()-t0;
    if(p.status===200){const b=await p.blob();document.getElementById('pv').src=URL.createObjectURL(b);delayMs=rtt>350?800:rtt>160?450:250;document.getElementById('bw').textContent=Math.round(b.size/1024)+' Ko • '+Math.round(rtt)+'ms';}
  }catch{}
  setTimeout(poll,delayMs);
}
fetch('/api/guide').then(r=>r.json()).then(g=>{document.getElementById('guide').innerHTML=g.steps.map(s=>`<div class="step"><b>${s.step}. ${s.title}</b><br/><span style="color:#94A3B8">${s.detail}</span></div>`).join('');}).catch(()=>{});
poll();
</script></body></html>
""";
}
