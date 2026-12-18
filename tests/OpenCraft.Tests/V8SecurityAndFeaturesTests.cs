using System.Text.Json;
using OpenCraft.Automation.Hardware;
using OpenCraft.Core.AI;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Hardware;
using OpenCraft.Core.Interchange;
using OpenCraft.Core.Stickers;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Engine;
using OpenCraft.Rendering;
using OpenCraft.Rendering.Color;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Media;
using OpenCraft.Rendering.Shaders;
using OpenCraft.Rendering.Stickers;
using SkiaSharp;
using Xunit;

namespace OpenCraft.Tests;

public class V8SecurityAndFeaturesTests
{
    [Fact]
    public void Security_FcpxmlRejectsXxeDtdAndUncSmbPaths()
    {
        var proj = StudioSession.CreateEmptyProject("SecTest");
        string xxePayload = """
            <?xml version="1.0"?>
            <!DOCTYPE foo [ <!ENTITY xxe SYSTEM "file:///C:/Windows/win.ini"> ]>
            <fcpxml version="1.10"><resources><asset id="r2" name="&xxe;" src="\\attacker\share\evil.mp4"/></resources></fcpxml>
            """;

        Assert.ThrowsAny<Exception>(() => TimelineInterchangeService.ImportFcpxml(proj, xxePayload));

        Assert.Equal(string.Empty, TimelineInterchangeService.SanitizeImportedMediaPath(@"\\evil-server\share\steal.mp4"));
        Assert.Equal(string.Empty, TimelineInterchangeService.SanitizeImportedMediaPath("https://evil.example/ssrf.mp4"));
        Assert.Equal(string.Empty, TimelineInterchangeService.SanitizeImportedMediaPath("bad\0path.mp4"));
        Assert.Equal(@"C:\Videos\clip.mp4", TimelineInterchangeService.SanitizeImportedMediaPath(@"C:\Videos\clip.mp4"));
    }

    [Fact]
    public void Security_RemoteDeckEnforcesCommandAllowlistAndCorruptConfigRecoversGracefully()
    {
        Assert.True(RemoteDeckServer.IsCommandAllowed("ui.toggle_play"));
        Assert.True(RemoteDeckServer.IsCommandAllowed("timeline.add_track"));
        Assert.True(RemoteDeckServer.IsCommandAllowed("ui.set_theme"));
        Assert.False(RemoteDeckServer.IsCommandAllowed("export.run"));
        Assert.False(RemoteDeckServer.IsCommandAllowed("project.save"));
        Assert.False(RemoteDeckServer.IsCommandAllowed("shell.exec"));

        string tmpDir = Path.Combine(Path.GetTempPath(), "opencraft_corrupt_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmpDir);
        try
        {
            string cfgPath = Path.Combine(tmpDir, "config.json");
            File.WriteAllText(cfgPath, "{ BROKEN JSON !!!");
            var recovered = AppWorkspaceConfig.LoadOrDefault(cfgPath);
            Assert.NotNull(recovered);
            Assert.Equal("Crimson", recovered.UiThemePreset);
            Assert.True(Directory.GetFiles(tmpDir, "config.json.corrupt_*.bak").Length == 1);
        }
        finally
        {
            try { Directory.Delete(tmpDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Timeline_AddAndDeleteTrackAndStickersWorkEndToEnd()
    {
        var comp = new SkiaFrameCompositor();
        var session = new StudioSession(new RenderingExportService(comp), StudioSession.CreateEmptyProject("TracksV8"));
        int initialCount = session.Project.Timeline.Tracks.Count;

        var addV = session.ExecuteJson("timeline.add_track", JsonSerializer.Serialize(new { kind = "Video" }));
        var addT = session.ExecuteJson("timeline.add_track", JsonSerializer.Serialize(new { kind = "Text" }));
        var addA = session.ExecuteJson("timeline.add_track", JsonSerializer.Serialize(new { kind = "Audio" }));
        var addAdj = session.ExecuteJson("timeline.add_track", JsonSerializer.Serialize(new { kind = "Adjustment" }));

        Assert.True(addV.Success && addT.Success && addA.Success && addAdj.Success);
        Assert.Equal(initialCount + 4, session.Project.Timeline.Tracks.Count);

        string lastTrackId = session.Project.Timeline.Tracks[^1].Id;
        var delRes = session.ExecuteJson("timeline.delete_track", JsonSerializer.Serialize(new { trackId = lastTrackId }));
        Assert.True(delRes.Success);
        Assert.Equal(initialCount + 3, session.Project.Timeline.Tracks.Count);

        var stkRes = session.ExecuteJson("timeline.add_sticker", JsonSerializer.Serialize(new { kind = "RecViewfinder", startSeconds = 0.0 }));
        Assert.True(stkRes.Success);

        using var frame = comp.RenderTimelineFrame(session.Project, 0.5, 320, 180);
        Assert.Equal(320, frame.Width);
        Assert.Equal(180, frame.Height);
    }

    [Fact]
    public void Catalogs_All106Transitions61Effects32Luts32Stickers32TextPresetsCompileAndRender()
    {
        var comp = new SkiaFrameCompositor();
        using var fromImg = ProceduralMediaGenerator.RenderProceduralFrame(ProceduralMediaGenerator.CinematicLandscapePreset, 96, 54, 0.2);
        using var toImg = ProceduralMediaGenerator.RenderProceduralFrame(ProceduralMediaGenerator.NeonCyberMotionPreset, 96, 54, 0.8);

        // Compile & execute every single GPU transition shader (106 transitions)
        var transitions = Enum.GetValues<TransitionType>().Where(t => t != TransitionType.None).ToList();
        Assert.True(transitions.Count >= 100, $"Expected >= 100 transitions, got {transitions.Count}");
        foreach (var tr in transitions)
        {
            using var blended = SkiaFrameCompositor.RenderTransitionBlend(fromImg, toImg, tr, 0.5f, 96, 54);
            Assert.NotNull(blended);
        }

        // Compile & execute every single GPU effect shader (61 effects)
        var effects = Enum.GetValues<EffectType>().ToList();
        Assert.True(effects.Count >= 55, $"Expected >= 55 GPU effects, got {effects.Count}");
        foreach (var fx in effects)
        {
            var node = EffectNode.CreateDefault(fx);
            using var outImg = SkiaFrameCompositor.ApplySingleEffect(fromImg, node, 0.5);
            Assert.NotNull(outImg);
        }

        // Verify all 32 LUTs (including Nikon N-Log, Leica L-Log, Samsung Log)
        Assert.True(BuiltInLuts.Catalog.Count >= 32);
        Assert.NotNull(BuiltInLuts.Resolve(BuiltInLuts.NikonNLogId));
        Assert.NotNull(BuiltInLuts.Resolve(BuiltInLuts.LeicaLLogId));
        Assert.NotNull(BuiltInLuts.Resolve(BuiltInLuts.SamsungLogId));

        // Verify all 32 Stickers render cleanly
        Assert.True(StickerCatalog.Items.Count >= 32);
        foreach (var st in StickerCatalog.Items)
        {
            byte[] png = ThumbnailPreviewGenerator.RenderStickerThumbnailPng(st.Kind);
            Assert.True(png.Length > 100);
        }

        // Verify 32 Text Presets & 18 Text Animations & 41 Motion Presets
        Assert.True(TextStyleSettings.PresetCatalog.Count >= 32);
        Assert.True(Enum.GetValues<TextAnimationKind>().Length >= 18);
        Assert.True(Enum.GetValues<MotionPreset>().Length >= 41);
    }

    [Fact]
    public void ProHardware_CameraProfilesJsonAiColorConfigAndDraftThumbnailsWork()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), "opencraft_hw_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            // Camera Profiles JSON (Nikon, Leica, Samsung, Sony, Canon, Blackmagic, DJI, GoPro, Apple)
            var db = CameraProfileCatalog.LoadOrDefault(Path.Combine(tmpDir, "HardwareProfiles"));
            Assert.True(db.Profiles.Count >= 9);
            var nikon = CameraProfileCatalog.MatchByVendorOrModel(db, "0x04B0", "NIKON Z 8");
            var leica = CameraProfileCatalog.MatchByVendorOrModel(db, "0x1A4A", "LEICA SL3");
            var samsung = CameraProfileCatalog.MatchByVendorOrModel(db, "0x04E8", "Galaxy S25 Ultra");
            Assert.Equal("N-Log", nikon?.ColorScience.LogProfile);
            Assert.Equal("L-Log", leica?.ColorScience.LogProfile);
            Assert.Equal("Samsung_Log_HLG", samsung?.ColorScience.LogProfile);

            // AI Colorimetry JSON & Local Analyzer
            var aiCfg = AiColorConfigStore.LoadOrDefault(Path.Combine(tmpDir, "AI"));
            Assert.True(aiCfg.Enabled);
            Assert.True(aiCfg.StylePresets.Count >= 5);
            using var sampleFrame = ProceduralMediaGenerator.RenderProceduralFrame(ProceduralMediaGenerator.CinematicLandscapePreset, 160, 90, 0.5);
            var report = AiColorGradingService.AnalyzeFrame(sampleFrame, aiCfg);
            Assert.False(string.IsNullOrWhiteSpace(report.DiagnosticSummary));
            Assert.False(string.IsNullOrWhiteSpace(report.RecommendedLutId));

            // Draft Project Cover Thumbnail persistence
            var (doc, _) = ProjectLibraryService.CreateProjectDraft(Path.Combine(tmpDir, "Drafts"), "CoverTest");
            using var enc = sampleFrame.Encode(SKEncodedImageFormat.Png, 85);
            string? thumbPath = ProjectLibraryService.SaveDraftThumbnail(doc, enc.ToArray());
            Assert.NotNull(thumbPath);
            Assert.True(File.Exists(thumbPath));

            var drafts = ProjectLibraryService.ScanDrafts(Path.Combine(tmpDir, "Drafts"));
            Assert.Single(drafts);
            Assert.Equal(thumbPath, drafts[0].ThumbnailPath);
        }
        finally
        {
            try { Directory.Delete(tmpDir, recursive: true); } catch { }
        }
    }
}
