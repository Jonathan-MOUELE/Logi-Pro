using System.Net;
using System.Text;
using System.Text.Json;

namespace OpenCraft.Automation.Hardware;

public sealed record DeckCommandRequest(string Command, JsonElement? Args);

/// <summary>
/// Local HTTP/JSON bridge and embedded Web Control Deck for Elgato Stream Deck, Bitfocus Companion, Loupedeck, and tablets.
/// </summary>
public sealed class RemoteDeckServer : IDisposable
{
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;

    public bool IsRunning => _listener is { IsListening: true };
    public int Port { get; private set; }
    public string BaseUrl => $"http://127.0.0.1:{Port}/";

    public Func<object>? StatusProvider { get; set; }
    public Func<object>? CommandsProvider { get; set; }
    public Func<string, string?, object>? CommandExecutor { get; set; }
    public event Action<string>? ActivityLogged;

    public void Start(int port = 17890)
    {
        Stop();
        Port = port;
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _acceptTask = Task.Run(() => AcceptLoopAsync(ct), ct);
        ActivityLogged?.Invoke($"Web/Stream Deck actif sur {BaseUrl}");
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

    private async Task HandleContextAsync(HttpListenerContext ctx)
    {
        try
        {
            ctx.Response.Headers["Access-Control-Allow-Origin"] = "*";
            ctx.Response.Headers["Access-Control-Allow-Headers"] = "Content-Type";
            ctx.Response.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";

            if (ctx.Request.HttpMethod == "OPTIONS")
            {
                ctx.Response.StatusCode = 204;
                ctx.Response.Close();
                return;
            }

            string path = ctx.Request.Url?.AbsolutePath.ToLowerInvariant() ?? "/";

            if (path == "/api/status")
            {
                var payload = StatusProvider?.Invoke() ?? new { status = "ok" };
                await WriteJsonAsync(ctx.Response, 200, payload);
                return;
            }

            if (path == "/api/commands")
            {
                var payload = CommandsProvider?.Invoke() ?? Array.Empty<object>();
                await WriteJsonAsync(ctx.Response, 200, payload);
                return;
            }

            if (path == "/api/command" && ctx.Request.HttpMethod == "POST")
            {
                using var sr = new StreamReader(ctx.Request.InputStream, ctx.Request.ContentEncoding ?? Encoding.UTF8);
                string body = await sr.ReadToEndAsync();
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                string cmd = doc.RootElement.TryGetProperty("command", out var cEl) ? cEl.GetString() ?? "" : "";
                string? argsJson = doc.RootElement.TryGetProperty("args", out var aEl) ? aEl.GetRawText() : null;

                var result = CommandExecutor?.Invoke(cmd, argsJson) ?? new { success = false, message = "No handler" };
                ActivityLogged?.Invoke($"Deck API -> {cmd}");
                await WriteJsonAsync(ctx.Response, 200, result);
                return;
            }

            if (path == "/" || path == "/index.html")
            {
                byte[] html = Encoding.UTF8.GetBytes(WebDeckHtml);
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.ContentLength64 = html.Length;
                await ctx.Response.OutputStream.WriteAsync(html);
                ctx.Response.Close();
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

    private static async Task WriteJsonAsync(HttpListenerResponse resp, int statusCode, object obj)
    {
        byte[] json = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(obj));
        resp.StatusCode = statusCode;
        resp.ContentType = "application/json; charset=utf-8";
        resp.ContentLength64 = json.Length;
        await resp.OutputStream.WriteAsync(json);
        resp.Close();
    }

    public void Dispose() => Stop();

    private const string WebDeckHtml = """
<!doctype html>
<html lang="fr">
<head>
<meta charset="utf-8"/>
<meta name="viewport" content="width=device-width, initial-scale=1"/>
<title>OpenCraft Studio — Pro Control Deck</title>
<style>
  body { margin:0; background:#0e0f12; color:#f3f4f6; font-family:system-ui,-apple-system,sans-serif; padding:18px; }
  h1 { margin:0 0 8px; font-size:18px; color:#00c6d7; }
  #tc { font-family:monospace; font-size:26px; font-weight:700; background:#17181d; padding:10px 16px; border-radius:8px; border:1px solid #262832; display:inline-block; margin-bottom:14px; }
  .grid { display:grid; grid-template-columns:repeat(auto-fill,minmax(140px,1fr)); gap:10px; max-width:760px; }
  button { background:#1c1e24; color:#e5e7eb; border:1px solid #2e313c; border-radius:8px; padding:14px 10px; font-size:13px; font-weight:600; cursor:pointer; }
  button:hover { border-color:#00c6d7; background:#23262f; }
  button.cyan { background:#00c6d7; color:#090b0e; border-color:#00c6d7; }
  .sliders { margin-top:18px; max-width:500px; background:#17181d; padding:14px; border-radius:8px; border:1px solid #262832; }
  .row { display:flex; align-items:center; justify-content:space-between; gap:12px; margin:8px 0; }
  input[type=range] { flex:1; accent-color:#00c6d7; }
</style>
</head>
<body>
  <h1>OpenCraft Studio — Pro Control Deck</h1>
  <div id="tc">00:00:00:00</div>
  <div class="grid">
    <button class="cyan" onclick="cmd('ui.toggle_play')">Play / Pause</button>
    <button onclick="cmd('ui.step_back')">Image -1</button>
    <button onclick="cmd('ui.step_forward')">Image +1</button>
    <button onclick="cmd('timeline.split_clip')">Couper (B)</button>
    <button onclick="cmd('project.undo')">Annuler</button>
    <button onclick="cmd('project.redo')">Retablir</button>
    <button onclick="cmd('color.toggle_bypass')">Bypass Couleur</button>
    <button onclick="cmd('color.set_lut',{lutId:'builtin:teal_orange',intensity:0.85})">LUT Teal Orange</button>
  </div>
  <div class="sliders">
    <div class="row"><label>Exposition</label><input type="range" min="-2" max="2" step="0.05" value="0" onchange="cmd('color.set_primary',{target:'clip',exposure:parseFloat(this.value)})"/></div>
    <div class="row"><label>Contraste</label><input type="range" min="-1" max="1" step="0.05" value="0" onchange="cmd('color.set_primary',{target:'clip',contrast:parseFloat(this.value)})"/></div>
    <div class="row"><label>Saturation</label><input type="range" min="0" max="2" step="0.05" value="1" onchange="cmd('color.set_primary',{target:'clip',saturation:parseFloat(this.value)})"/></div>
  </div>
<script>
  async function cmd(c, a) {
    await fetch('/api/command', { method:'POST', headers:{'Content-Type':'application/json'}, body:JSON.stringify({command:c, args:a||null}) });
    refresh();
  }
  async function refresh() {
    try {
      const r = await fetch('/api/status'); const s = await r.json();
      if (s.timecode) document.getElementById('tc').textContent = s.timecode;
    } catch {}
  }
  setInterval(refresh, 500);
  refresh();
</script>
</body>
</html>
""";
}
