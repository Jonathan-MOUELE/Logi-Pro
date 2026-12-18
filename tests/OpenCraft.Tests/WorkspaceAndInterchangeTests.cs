using System.Net;
using System.Net.Sockets;
using System.Text;
using OpenCraft.Automation.Hardware;
using OpenCraft.Core.Color;
using OpenCraft.Core.Interchange;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Engine;
using OpenCraft.Rendering.Shaders;
using OpenCraft.Rendering.Text;
using SkiaSharp;
using Xunit;

namespace OpenCraft.Tests;

public class WorkspaceAndInterchangeTests
{
    [Fact]
    public void EmptyProjectStartsCleanAndDraftLibraryManagesFullLifecycle()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "opencraft_test_" + Guid.NewGuid().ToString("N")[..8]);
        string draftsDir = Path.Combine(tempRoot, "Drafts");
        try
        {
            var cfg = new AppWorkspaceConfig
            {
                BaseDraftsFolder = draftsDir,
                PresetsFolder = Path.Combine(tempRoot, "Presets"),
                CacheFolder = Path.Combine(tempRoot, "Cache"),
                ProxiesFolder = Path.Combine(tempRoot, "Proxies"),
                PluginsFolder = Path.Combine(tempRoot, "Plugins"),
                LogsFolder = Path.Combine(tempRoot, "Logs")
            };
            PresetDirectoryInitializer.EnsureInitialized(cfg);

            Assert.True(Directory.GetFiles(Path.Combine(cfg.PresetsFolder, "LUTs"), "*.cube").Length >= 12);
            Assert.True(Directory.GetFiles(Path.Combine(cfg.PresetsFolder, "TextTemplates"), "*.json").Length >= 12);

            var (doc, folder) = ProjectLibraryService.CreateProjectDraft(
                draftsDir,
                "Mon Montage Vide",
                AspectRatioPreset.Vertical9x16,
                60.0,
                "Video");

            Assert.Empty(doc.MediaBin);
            Assert.Equal(0, doc.Timeline.Tracks.Sum(t => t.Clips.Count));
            Assert.Equal(1080, doc.Timeline.Width);
            Assert.Equal(1920, doc.Timeline.Height);
            Assert.Equal(60.0, doc.Timeline.Fps);
            Assert.True(File.Exists(Path.Combine(folder, "project.ocproj")));
            Assert.True(File.Exists(Path.Combine(folder, "draft_meta.json")));
            Assert.True(Directory.Exists(Path.Combine(folder, "media")));
            Assert.True(Directory.Exists(Path.Combine(folder, "autosave")));
            Assert.True(Directory.Exists(Path.Combine(folder, "exports")));

            var scanned = ProjectLibraryService.ScanDrafts(draftsDir);
            Assert.Single(scanned);
            Assert.Equal("Mon Montage Vide", scanned[0].Name);

            var dup = ProjectLibraryService.DuplicateDraft(folder, draftsDir);
            Assert.NotNull(dup);
            Assert.Equal(2, ProjectLibraryService.ScanDrafts(draftsDir).Count(d => !d.InTrash));

            ProjectLibraryService.MoveToTrash(dup!.FolderPath, draftsDir);
            var afterTrash = ProjectLibraryService.ScanDrafts(draftsDir);
            Assert.Single(afterTrash, d => !d.InTrash);
            Assert.Single(afterTrash, d => d.InTrash);

            var trashed = afterTrash.First(d => d.InTrash);
            ProjectLibraryService.RestoreFromTrash(trashed.FolderPath, draftsDir);
            Assert.Equal(2, ProjectLibraryService.ScanDrafts(draftsDir).Count(d => !d.InTrash));

            ProjectLibraryService.DeleteDraftPermanently(folder);
            Assert.Single(ProjectLibraryService.ScanDrafts(draftsDir));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public void CustomOflFontsAndCustomSkslTransitionsLoadCleanly()
    {
        string fontsDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "OpenCraft.Desktop", "Presets", "Fonts"));
        Assert.True(Directory.Exists(fontsDir), $"Expected fonts dir at {fontsDir}");
        int loadedFonts = TextOverlayRenderer.LoadCustomFontsFromDirectory(fontsDir);
        Assert.True(loadedFonts >= 12, $"Expected >=12 OFL font files loaded, got {loadedFonts}");

        var installed = TextOverlayRenderer.GetInstalledFontFamilies();
        Assert.Contains("Bebas Neue", installed, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Montserrat", installed, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("JetBrains Mono", installed, StringComparer.OrdinalIgnoreCase);

        // Render text using bundled OFL Bebas Neue
        var info = new SKImageInfo(320, 120, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.Black);
        var style = TextStyleSettings.CreatePreset("headline_bold");
        TextOverlayRenderer.DrawStyledText(surface.Canvas, style, 320, 120, 1.0, 5.0);
        using var img = surface.Snapshot();
        using var bmp = SKBitmap.FromImage(img);
        bool anyLit = Enumerable.Range(0, bmp.Width).Any(x => bmp.GetPixel(x, 60).Red > 100);
        Assert.True(anyLit);

        string transDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "OpenCraft.Desktop", "Presets", "Transitions"));
        int loadedShaders = GlTransitionsSksl.LoadCustomTransitionsFromDirectory(transDir);
        Assert.True(loadedShaders >= 3, $"Expected >=3 custom .sksl shaders, got {loadedShaders}");
        Assert.NotNull(GlTransitionsSksl.GetCustomEffect("custom:cyan_prism_wipe"));
    }

    [Fact]
    public void BuiltInLutExportsValidCubeRoundTrip()
    {
        var orig = BuiltInLuts.Resolve(BuiltInLuts.TealOrangeId)!;
        string cubeText = orig.ToCubeString();
        var parsed = CubeLut3D.Parse(cubeText, "RoundTrip");
        Assert.Equal(orig.Size, parsed.Size);
        var a = orig.SampleTrilinear(0.35f, 0.55f, 0.72f);
        var b = parsed.SampleTrilinear(0.35f, 0.55f, 0.72f);
        Assert.InRange(MathF.Abs(a.R - b.R), 0f, 0.001f);
        Assert.InRange(MathF.Abs(a.G - b.G), 0f, 0.001f);
        Assert.InRange(MathF.Abs(a.B - b.B), 0f, 0.001f);
    }

    [Fact]
    public void InterchangeSupportsEdlFcpxmlOtioAndSrtRoundTrips()
    {
        var src = StudioSession.CreateEmptyProject("Interchange Test");
        var asset = new MediaAsset { Id = "m1", Name = "CameraA.mov", FilePath = @"C:\clips\CameraA.mov", Kind = MediaKind.Video, DurationSeconds = 12 };
        src.MediaBin.Add(asset);
        src.Timeline.Tracks.First(t => t.Kind == TrackKind.Video).Clips.Add(new TimelineClip
        {
            Name = "Plan 01",
            AssetId = asset.Id,
            StartSeconds = 1.0,
            SourceInSeconds = 2.0,
            DurationSeconds = 4.0
        });
        src.Timeline.Tracks.First(t => t.Kind == TrackKind.Text).Clips.Add(new TimelineClip
        {
            Name = "Sous-titre 1",
            StartSeconds = 0.5,
            DurationSeconds = 2.5,
            TextStyle = new TextStyleSettings { Text = "Bonjour Studio" }
        });

        string edl = TimelineInterchangeService.ExportEdl(src);
        var pEdl = StudioSession.CreateEmptyProject("FromEDL");
        Assert.Equal(1, TimelineInterchangeService.ImportEdl(pEdl, edl));
        Assert.Equal(4.0, pEdl.Timeline.Tracks.First(t => t.Kind == TrackKind.Video).Clips[0].DurationSeconds, 1);

        string fcpxml = TimelineInterchangeService.ExportFcpxml(src);
        var pFcp = StudioSession.CreateEmptyProject("FromFCP");
        Assert.Equal(1, TimelineInterchangeService.ImportFcpxml(pFcp, fcpxml));

        string otio = TimelineInterchangeService.ExportOtio(src);
        var pOtio = StudioSession.CreateEmptyProject("FromOTIO");
        Assert.Equal(2, TimelineInterchangeService.ImportOtio(pOtio, otio));

        string srt = TimelineInterchangeService.ExportSrt(src);
        Assert.Contains("Bonjour Studio", srt);
        var pSrt = StudioSession.CreateEmptyProject("FromSRT");
        Assert.Equal(1, TimelineInterchangeService.ImportSrt(pSrt, srt));
        Assert.Equal("Bonjour Studio", pSrt.Timeline.Tracks.First(t => t.Kind == TrackKind.Text).Clips[0].TextStyle!.Text);
    }

    [Fact]
    public async Task OscAndRemoteDeckHardwareBridgesRespondOnLocalhost()
    {
        // Binary OSC encode/decode + live UDP roundtrip on ephemeral port
        int udpPort = GetFreeUdpPort();
        using var osc = new OscHardwareBridge();
        var tcs = new TaskCompletionSource<OscMessage>();
        osc.MessageReceived += m => tcs.TrySetResult(m);
        osc.Start(listenPort: udpPort, feedbackPort: 0);

        byte[] pkt = OscHardwareBridge.EncodeMessage("/opencraft/color/exposure", 0.75f);
        using (var sender = new UdpClient())
        {
            await sender.SendAsync(pkt, pkt.Length, "127.0.0.1", udpPort);
        }

        var received = await tcs.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("/opencraft/color/exposure", received.Address);
        Assert.Single(received.Arguments);
        Assert.InRange((float)received.Arguments[0], 0.74f, 0.76f);

        // Remote Web/Stream Deck HTTP server roundtrip on ephemeral TCP port
        int httpPort = GetFreeTcpPort();
        using var deck = new RemoteDeckServer
        {
            StatusProvider = () => new { timecode = "00:00:01:00", ok = true },
            CommandExecutor = (cmd, _) => new { executed = cmd }
        };
        deck.Start(httpPort);

        using var http = new HttpClient();
        string html = await http.GetStringAsync($"http://127.0.0.1:{httpPort}/");
        Assert.Contains("Pro Control Deck", html);
        string status = await http.GetStringAsync($"http://127.0.0.1:{httpPort}/api/status");
        Assert.Contains("00:00:01:00", status);

        using var post = await http.PostAsync(
            $"http://127.0.0.1:{httpPort}/api/command",
            new StringContent("""{"command":"timeline.split_clip"}""", Encoding.UTF8, "application/json"));
        string postResp = await post.Content.ReadAsStringAsync();
        Assert.Contains("timeline.split_clip", postResp);

        // Security checks: forbidden command returns 403, guide works, PIN enforcement returns 401 when missing
        using var forbidden = await http.PostAsync(
            $"http://127.0.0.1:{httpPort}/api/command",
            new StringContent("""{"command":"export.run"}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        string guideJson = await http.GetStringAsync($"http://127.0.0.1:{httpPort}/api/guide");
        Assert.Contains("Guide Studio OpenCraft V8", guideJson);

        deck.RequirePinOnLoopback = true;
        using var unauth = await http.GetAsync($"http://127.0.0.1:{httpPort}/api/status");
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);
        using var authedReq = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{httpPort}/api/status");
        authedReq.Headers.Add("X-OpenCraft-Token", deck.PairingPin);
        using var authedResp = await http.SendAsync(authedReq);
        Assert.Equal(HttpStatusCode.OK, authedResp.StatusCode);
    }

    private static int GetFreeUdpPort()
    {
        using var u = new UdpClient(0);
        return ((IPEndPoint)u.Client.LocalEndPoint!).Port;
    }

    private static int GetFreeTcpPort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
