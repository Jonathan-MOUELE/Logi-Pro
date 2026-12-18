using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace OpenCraft.Automation.Hardware;

public sealed record DeckCommandRequest(string Command, JsonElement? Args);

/// <summary>
/// Hardened HTTP/JSON Companion Bridge & Installable Android/Mobile PWA Control Deck.
/// Security features: 6-digit Pairing PIN token (required for LAN clients), strict command allowlist,
/// 64 KB request body cap, safe CORS (no blind wildcard on POST), and optional LAN Wi-Fi binding with loopback fallback.
/// </summary>
public sealed class RemoteDeckServer : IDisposable
{
    private const int MaxBodyBytes = 64 * 1024;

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
        "project.undo",
        "project.redo",
        "color.toggle_bypass",
        "color.set_primary",
        "color.set_lut",
        "color.reset",
        "color.auto_balance"
    };

    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;

    public bool IsRunning => _listener is { IsListening: true };
    public int Port { get; private set; }
    public bool LanEnabled { get; private set; }
    public string PairingPin { get; private set; } = "000000";
    public bool RequirePinOnLoopback { get; set; }
    public string LocalIpAddress { get; private set; } = "127.0.0.1";
    public string BaseUrl => $"http://127.0.0.1:{Port}/";
    public string LanCompanionUrl => LanEnabled
        ? $"http://{LocalIpAddress}:{Port}/?pin={PairingPin}"
        : $"http://127.0.0.1:{Port}/?pin={PairingPin}";

    public Func<object>? StatusProvider { get; set; }
    public Func<object>? CommandsProvider { get; set; }
    public Func<string, string?, object>? CommandExecutor { get; set; }
    public Func<byte[]?>? PreviewJpegProvider { get; set; }
    public event Action<string>? ActivityLogged;

    public static bool IsCommandAllowed(string command) =>
        !string.IsNullOrWhiteSpace(command) && AllowedRemoteCommands.Contains(command.Trim());

    public void Start(int port = 17890, bool allowLan = false, string? pairingPin = null)
    {
        Stop();
        Port = Math.Clamp(port, 1024, 65535);
        PairingPin = string.IsNullOrWhiteSpace(pairingPin) ? "482910" : pairingPin.Trim();
        LocalIpAddress = GetPrimaryLocalIpv4() ?? "127.0.0.1";
        LanEnabled = false;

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
                // Fallback safely to loopback if URLACL / admin privileges are not granted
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
            ? $"Companion Android LAN actif sur {LanCompanionUrl} (PIN {PairingPin})"
            : $"Web/Stream Deck local actif sur {BaseUrl} (PIN {PairingPin})");
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); _listener?.Close(); } catch { }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
        _acceptTask = null;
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

    private bool IsAuthorized(HttpListenerRequest req)
    {
        bool isLoopback = req.RemoteEndPoint?.Address is { } addr && IPAddress.IsLoopback(addr);
        if (isLoopback && !RequirePinOnLoopback)
        {
            // Still verify origin if browser sent a cross-site Origin header to block CSRF from external websites
            string? origin = req.Headers["Origin"];
            if (!string.IsNullOrWhiteSpace(origin) && !IsTrustedLocalOrigin(origin))
                return false;
            return true;
        }

        string? token = req.Headers["X-OpenCraft-Token"] ?? req.QueryString["pin"];
        return !string.IsNullOrWhiteSpace(token) &&
               string.Equals(token.Trim(), PairingPin, StringComparison.Ordinal);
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
            ctx.Response.Headers["Access-Control-Allow-Headers"] = "Content-Type, X-OpenCraft-Token";
            ctx.Response.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";

            if (ctx.Request.HttpMethod == "OPTIONS")
            {
                ctx.Response.StatusCode = 204;
                ctx.Response.Close();
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath.ToLowerInvariant() ?? "/";

            if (path == "/manifest.json")
            {
                await WriteTextAsync(ctx.Response, 200, "application/manifest+json; charset=utf-8", PwaManifestJson);
                return;
            }

            if (path == "/api/guide")
            {
                await WriteJsonAsync(ctx.Response, 200, BuildStudioGuidePayload());
                return;
            }

            if (path == "/api/status")
            {
                if (!IsAuthorized(ctx.Request))
                {
                    await WriteJsonAsync(ctx.Response, 401, new { success = false, message = "PIN d'appairage requis (X-OpenCraft-Token)." });
                    return;
                }
                var payload = StatusProvider?.Invoke() ?? new { status = "ok" };
                await WriteJsonAsync(ctx.Response, 200, payload);
                return;
            }

            if (path == "/api/preview.jpg")
            {
                if (!IsAuthorized(ctx.Request))
                {
                    ctx.Response.StatusCode = 401;
                    ctx.Response.Close();
                    return;
                }
                byte[]? jpg = PreviewJpegProvider?.Invoke();
                if (jpg == null || jpg.Length == 0)
                {
                    ctx.Response.StatusCode = 204;
                    ctx.Response.Close();
                    return;
                }
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "image/jpeg";
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.ContentLength64 = jpg.Length;
                await ctx.Response.OutputStream.WriteAsync(jpg);
                ctx.Response.Close();
                return;
            }

            if (path == "/api/commands")
            {
                if (!IsAuthorized(ctx.Request))
                {
                    await WriteJsonAsync(ctx.Response, 401, new { success = false, message = "PIN requis." });
                    return;
                }
                var payload = CommandsProvider?.Invoke() ?? Array.Empty<object>();
                await WriteJsonAsync(ctx.Response, 200, payload);
                return;
            }

            if (path == "/api/command" && ctx.Request.HttpMethod == "POST")
            {
                if (!IsAuthorized(ctx.Request))
                {
                    await WriteJsonAsync(ctx.Response, 401, new { success = false, message = "Non autorisé : vérifiez le PIN Companion." });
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
        title = "Guide Studio OpenCraft V8",
        steps = new[]
        {
            new { id = 1, title = "Importer & Organiser", tip = "Glissez vos rushs Nikon/Leica/Samsung/MP4/RAW directement sur V1/V2 ou via Sync Pro (SHA-256 + Proxy 720p auto)." },
            new { id = 2, title = "Montage Rapide DaVinci", tip = "Espace : Lecture • B : Rasoir • Ctrl+B : Couper • M : Marqueur • Shift+Suppr : Ripple Delete • + Piste : V3/T2/A2 illimités." },
            new { id = 3, title = "Titres, Stickers & Transitions", tip = "98 polices Google Fonts, 32 presets texte, 32 stickers animés, 106 transitions GPU SkSL et 61 effets vidéo à glisser sur la timeline." },
            new { id = 4, title = "Couleur, Scopes & IA", tip = "Appliquez une LUT technique N-Log/L-Log/S-Log3, cliquez 'IA Couleur' pour l'analyse auto et vérifiez Parade/Vectorscope." },
            new { id = 5, title = "Thèmes RGB & Export 4K", tip = "Basculez entre Rouge Crimson, Bleu Pro, Vert RGB ou votre couleur RGB perso ; exportez en PNG/JPEG natif ou MP4/MOV via FFmpeg." }
        }
    };

    public static string? GetPrimaryLocalIpv4()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        return ua.Address.ToString();
                }
            }
        }
        catch { }
        return null;
    }

    private static async Task WriteJsonAsync(HttpListenerResponse resp, int statusCode, object obj)
        => await WriteTextAsync(resp, statusCode, "application/json; charset=utf-8", JsonSerializer.Serialize(obj));

    private static async Task WriteTextAsync(HttpListenerResponse resp, int statusCode, string contentType, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        resp.StatusCode = statusCode;
        resp.ContentType = contentType;
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes);
        resp.Close();
    }

    public void Dispose() => Stop();

    private const string PwaManifestJson = """
{
  "name": "OpenCraft Studio Companion",
  "short_name": "OpenCraft",
  "start_url": "/",
  "display": "standalone",
  "background_color": "#08090D",
  "theme_color": "#FF2D46",
  "description": "Télécommande Android & Guide Studio temps réel pour OpenCraft Studio V8"
}
""";

    private const string MobileCompanionHtml = """
<!doctype html>
<html lang="fr">
<head>
<meta charset="utf-8"/>
<meta name="viewport" content="width=device-width, initial-scale=1, maximum-scale=1, user-scalable=no"/>
<meta name="theme-color" content="#FF2D46"/>
<link rel="manifest" href="/manifest.json"/>
<title>OpenCraft Companion — Pro Control Deck &amp; Android</title>
<style>
  :root { --accent:#FF2D46; --bg:#08090D; --panel:#12151F; --border:#252B3C; --txt:#F1F5F9; --muted:#94A3B8; }
  * { box-sizing:border-box; -webkit-tap-highlight-color:transparent; }
  body { margin:0; background:var(--bg); color:var(--txt); font-family:Inter,system-ui,-apple-system,sans-serif; padding:14px 14px 72px; }
  header { display:flex; align-items:center; justify-content:space-between; gap:10px; margin-bottom:12px; }
  h1 { margin:0; font-size:16px; letter-spacing:.3px; }
  .pill { background:var(--accent); color:#fff; font-size:11px; font-weight:700; padding:3px 9px; border-radius:999px; }
  .card { background:var(--panel); border:1px solid var(--border); border-radius:14px; padding:12px; margin-bottom:12px; }
  .preview { width:100%; aspect-ratio:16/9; background:#050608; border-radius:10px; object-fit:contain; border:1px solid var(--border); display:block; }
  #tc { font-family:ui-monospace,monospace; font-size:24px; font-weight:800; color:var(--accent); text-align:center; margin:8px 0 4px; }
  .tabs { display:flex; gap:6px; margin-bottom:12px; }
  .tabs button { flex:1; padding:10px 6px; border-radius:10px; background:var(--panel); color:var(--muted); border:1px solid var(--border); font-weight:600; font-size:12px; }
  .tabs button.active { background:var(--accent); color:#fff; border-color:var(--accent); }
  .grid { display:grid; grid-template-columns:repeat(2,1fr); gap:9px; }
  .btn { background:#181C29; color:#F8FAFC; border:1px solid #2A3147; border-radius:12px; padding:14px 10px; font-size:13px; font-weight:600; cursor:pointer; }
  .btn:active { transform:scale(.97); border-color:var(--accent); }
  .btn.pri { background:var(--accent); color:#fff; border-color:var(--accent); }
  .row { display:flex; align-items:center; justify-content:space-between; gap:10px; margin:10px 0; font-size:12.5px; }
  input[type=range] { flex:1; accent-color:var(--accent); }
  input[type=text] { background:#0B0D14; color:#fff; border:1px solid var(--border); border-radius:8px; padding:8px 10px; width:120px; text-align:center; font-family:monospace; font-size:14px; }
  .step { border-left:3px solid var(--accent); padding:6px 10px; margin:8px 0; background:#0E111A; border-radius:0 8px 8px 0; }
  .step b { display:block; font-size:13px; margin-bottom:3px; }
  .step span { font-size:12px; color:var(--muted); }
  .hidden { display:none; }
  .swatch-row { display:flex; gap:8px; margin-top:8px; }
  .swatch { flex:1; height:34px; border-radius:8px; border:2px solid #fff3; font-weight:700; color:#fff; font-size:11px; }
</style>
</head>
<body>
  <header>
    <div><h1>OpenCraft Companion</h1><div style="font-size:11px;color:var(--muted)">Contrôle Android &amp; Guide Studio</div></div>
    <span class="pill" id="conn">PRÊT</span>
  </header>

  <div class="card" style="display:flex;align-items:center;justify-content:space-between;gap:8px">
    <span style="font-size:12px;color:var(--muted)">PIN d'appairage LAN</span>
    <input id="pinInput" type="text" placeholder="6 chiffres"/>
  </div>

  <div class="tabs">
    <button id="t-deck" class="active" onclick="showTab('deck')">Montage</button>
    <button id="t-color" onclick="showTab('color')">Couleur</button>
    <button id="t-guide" onclick="showTab('guide')">Guide IA</button>
  </div>

  <div id="p-deck">
    <div class="card">
      <img id="prev" class="preview" alt="Aperçu direct"/>
      <div id="tc">00:00:00:00</div>
    </div>
    <div class="grid">
      <button class="btn pri" onclick="cmd('ui.toggle_play')">Lecture / Pause</button>
      <button class="btn" onclick="cmd('timeline.split_clip')">Couper (Ctrl+B)</button>
      <button class="btn" onclick="cmd('ui.step_back')">Image -1</button>
      <button class="btn" onclick="cmd('ui.step_forward')">Image +1</button>
      <button class="btn" onclick="cmd('timeline.add_marker',{label:'Mobile'})">Marqueur (M)</button>
      <button class="btn" onclick="cmd('timeline.add_track',{kind:'Video'})">+ Piste Vidéo</button>
      <button class="btn" onclick="cmd('project.undo')">Annuler</button>
      <button class="btn" onclick="cmd('project.redo')">Rétablir</button>
      <button class="btn" onclick="cmd('timeline.freeze_frame')">Freeze Frame</button>
      <button class="btn" onclick="cmd('timeline.toggle_reverse')">Inverser</button>
    </div>
  </div>

  <div id="p-color" class="hidden">
    <div class="card">
      <div class="row"><label>Exposition</label><input type="range" min="-2" max="2" step="0.05" value="0" onchange="cmd('color.set_primary',{target:'clip',exposure:parseFloat(this.value)})"/></div>
      <div class="row"><label>Contraste</label><input type="range" min="-0.8" max="0.8" step="0.05" value="0" onchange="cmd('color.set_primary',{target:'clip',contrast:parseFloat(this.value)})"/></div>
      <div class="row"><label>Température</label><input type="range" min="-80" max="80" step="2" value="0" onchange="cmd('color.set_primary',{target:'clip',temperature:parseFloat(this.value)})"/></div>
      <div class="row"><label>Saturation</label><input type="range" min="0" max="2" step="0.05" value="1" onchange="cmd('color.set_primary',{target:'clip',saturation:parseFloat(this.value)})"/></div>
      <div class="grid" style="margin-top:10px">
        <button class="btn pri" onclick="cmd('color.auto_balance')">IA Auto-Balance</button>
        <button class="btn" onclick="cmd('color.toggle_bypass')">Bypass Avant/Après</button>
        <button class="btn" onclick="cmd('color.set_lut',{lutId:'builtin:kodak_2383',intensity:0.85})">Kodak 2383</button>
        <button class="btn" onclick="cmd('color.set_lut',{lutId:'builtin:nikon_nlog_rec709',intensity:1.0})">Nikon N-Log</button>
        <button class="btn" onclick="cmd('color.set_lut',{lutId:'builtin:leica_llog_rec709',intensity:1.0})">Leica L-Log</button>
        <button class="btn" onclick="cmd('color.set_lut',{lutId:'builtin:samsung_log_rec709',intensity:1.0})">Samsung Log</button>
      </div>
    </div>
    <div class="card">
      <div style="font-size:12px;color:var(--muted);font-weight:700">THÈME STUDIO PC</div>
      <div class="swatch-row">
        <button class="swatch" style="background:#FF2D46" onclick="cmd('ui.set_theme',{preset:'Crimson'})">ROUGE</button>
        <button class="swatch" style="background:#2D8CFF" onclick="cmd('ui.set_theme',{preset:'CyberBlue'})">BLEU</button>
        <button class="swatch" style="background:#10E88A;color:#080B0E" onclick="cmd('ui.set_theme',{preset:'EmeraldRgb'})">VERT RGB</button>
        <button class="swatch" style="background:#00D1E0;color:#080B0E" onclick="cmd('ui.set_theme',{preset:'NeonCyan'})">CYAN</button>
      </div>
    </div>
  </div>

  <div id="p-guide" class="hidden">
    <div class="card" id="guideList">Chargement du guide studio...</div>
  </div>

<script>
  const urlPin = new URLSearchParams(location.search).get('pin') || localStorage.getItem('oc_pin') || '';
  const pinInput = document.getElementById('pinInput');
  pinInput.value = urlPin;
  pinInput.addEventListener('change', () => localStorage.setItem('oc_pin', pinInput.value.trim()));
  if (urlPin) localStorage.setItem('oc_pin', urlPin);

  function headers() {
    const h = {'Content-Type':'application/json'};
    if (pinInput.value.trim()) h['X-OpenCraft-Token'] = pinInput.value.trim();
    return h;
  }
  function showTab(name) {
    ['deck','color','guide'].forEach(k => {
      document.getElementById('p-'+k).classList.toggle('hidden', k !== name);
      document.getElementById('t-'+k).classList.toggle('active', k === name);
    });
  }
  async function cmd(c, a) {
    const r = await fetch('/api/command', { method:'POST', headers:headers(), body:JSON.stringify({command:c, args:a||null}) });
    document.getElementById('conn').textContent = r.ok ? 'CONNECTÉ' : ('ERR ' + r.status);
    refresh();
  }
  async function refresh() {
    try {
      const r = await fetch('/api/status', { headers:headers() });
      if (!r.ok) { document.getElementById('conn').textContent = 'PIN ?'; return; }
      const s = await r.json();
      document.getElementById('conn').textContent = 'LIVE';
      if (s.timecode) document.getElementById('tc').textContent = s.timecode;
      const p = pinInput.value.trim();
      document.getElementById('prev').src = '/api/preview.jpg?t=' + Date.now() + (p ? '&pin=' + encodeURIComponent(p) : '');
    } catch { document.getElementById('conn').textContent = 'HORS LIGNE'; }
  }
  fetch('/api/guide').then(r=>r.json()).then(g=>{
    document.getElementById('guideList').innerHTML = g.steps.map(s=>`<div class="step"><b>${s.id}. ${s.title}</b><span>${s.tip}</span></div>`).join('');
  }).catch(()=>{});
  setInterval(refresh, 900);
  refresh();
</script>
</body>
</html>
""";
}
