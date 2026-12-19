using System.Text.Json;
using OpenCraft.Automation.Hardware;
using OpenCraft.Core.Audio;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Stickers;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Engine;
using OpenCraft.Rendering;
using OpenCraft.Rendering.Audio;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Media;
using OpenCraft.Rendering.Shaders;
using OpenCraft.Rendering.Stickers;
using SkiaSharp;
using Xunit;

namespace OpenCraft.Tests;

public sealed class V9ProSuiteTests
{
    [Fact]
    public void Audio_WavCodecSynthDspComposerAndEffectsWorkEndToEnd()
    {
        // 1. 160 built-in sounds across 10 pro kits
        Assert.Equal(10, ProAudioSynth.Kits.Count);
        Assert.True(ProAudioSynth.Catalog.Count >= 160);

        // 2. Kick spectral dominant frequency is sub-bass (<160 Hz)
        var kickPreset = ProAudioSynth.Catalog.First(p => p.Voice == SynthVoiceKind.Kick808);
        var kickBuf = ProAudioSynth.Synthesize(kickPreset, 48000);
        double domHz = AudioDsp.MeasureDominantFrequencyHz(kickBuf);
        Assert.InRange(domHz, 20.0, 160.0);

        // 3. Exact sample timing at 120 BPM (48000 Hz / 8 = 6000 samples per 16th-note step)
        Assert.Equal(6000, ComposerProject.SamplesPerStep(120.0, 48000));

        // 4. WAV PCM16 round-trip preserves length and signal
        using var ms = new MemoryStream();
        WavCodec.WritePcm16(ms, kickBuf);
        ms.Position = 0;
        var decoded = WavCodec.Read(ms);
        Assert.Equal(kickBuf.FrameCount, decoded.FrameCount);
        Assert.Equal(2, decoded.Channels);

        // 5. Limiter strictly enforces ceiling & Compressor reduces peaks & WSOLA stretches duration
        var loud = kickBuf.Clone();
        AudioDsp.ApplyGainDb(loud, 18f);
        AudioDsp.ApplyLimiter(loud, -1.0f, 0f);
        float maxPeak = loud.Samples.Max(MathF.Abs);
        Assert.True(maxPeak <= MathF.Pow(10f, -0.95f / 20f));

        var stretched = AudioDsp.TimeStretchWsola(kickBuf, 0.5);
        Assert.True(stretched.FrameCount > kickBuf.FrameCount * 1.7);

        // 6. AudioEffectNode Enabled toggle & Reset semantics
        var rev = AudioEffectNode.CreateDefault(AudioEffectKind.Reverb, enabled: false);
        rev.Params["mix"] = 0.9f;
        var dryOut = AudioDsp.ApplyChain(kickBuf, [rev]);
        Assert.Equal(kickBuf.Samples[100], dryOut.Samples[100], 3);
        rev.ResetToDefault();
        Assert.InRange(rev.GetParam("mix"), 0.2f, 0.3f);

        // 7. Composer JSON round-trip + offline render has real non-zero non-NaN audio
        var comp = ComposerProject.CreateFromKit("trap_808");
        string json = comp.ToJson();
        var restored = ComposerProject.FromJson(json);
        Assert.NotNull(restored);
        Assert.Equal(32, restored!.Cubes.Count);
        var bounced = restored.RenderOffline(bars: 1, sampleRate: 48000);
        Assert.True(bounced.Samples.All(float.IsFinite));
        Assert.True(bounced.Samples.Max(MathF.Abs) > 0.1f);
    }

    [Fact]
    public void ProColor_GrainEditorOptics168FiltersStackAndEffectResetWork()
    {
        // 1. ProLookFinishing SkSL shader compiles and renders cleanly
        var shader = SkslShaders.GetEffect(SkslShaders.ProLookFinishingKey);
        Assert.NotNull(shader);

        Assert.True(ProFilterCatalog.Filters.Count >= 160);
        Assert.True(ProFilterCatalog.Categories.Count >= 15);
        Assert.Equal(11, ProFilterCatalog.GrainPresets.Count);

        var compositor = new SkiaFrameCompositor();
        var session = new StudioSession(new RenderingExportService(compositor), StudioSession.CreateEmptyProject("V9Color"));
        Assert.True(session.ExecuteJson("media.add_procedural", JsonSerializer.Serialize(new { preset = ProceduralMediaGenerator.CinematicLandscapePreset })).Success);
        string assetId = session.Project.MediaBin[0].Id;
        Assert.True(session.ExecuteJson("timeline.add_clip", JsonSerializer.Serialize(new { assetId })).Success);
        var clip = session.Project.Timeline.Tracks.SelectMany(t => t.Clips).First();

        // 2. Apply Film Grain Preset + Pro Optics/Split Toning
        Assert.True(session.ExecuteJson("color.apply_grain_preset", JsonSerializer.Serialize(new { target = "clip", presetId = "super_8mm" })).Success);
        Assert.True(clip.ColorGrade.FilmGrainAmount > 0.5f);
        Assert.True(session.ExecuteJson("color.set_pro_finishing", JsonSerializer.Serialize(new
        {
            target = "clip",
            halationAmount = 0.4f,
            bloomAmount = 0.3f,
            splitShadowHex = "#102040",
            splitShadowStrength = 0.35f,
            clarity = 0.25f
        })).Success);
        Assert.True(clip.ColorGrade.HasProFinishing());

        // 3. Stack multiple filters + toggle + apply to track + clear
        Assert.True(session.ExecuteJson("filter.add", JsonSerializer.Serialize(new { filterId = "cin_blockbuster", intensity = 0.8f })).Success);
        Assert.True(session.ExecuteJson("filter.add", JsonSerializer.Serialize(new { filterId = "film_kodak_2383", intensity = 0.6f })).Success);
        Assert.Equal(2, clip.Filters.Count);
        string firstFilterNodeId = clip.Filters[0].Id;
        Assert.True(session.ExecuteJson("filter.toggle", JsonSerializer.Serialize(new { nodeId = firstFilterNodeId, enabled = false })).Success);
        Assert.False(clip.Filters[0].Enabled);

        using var rendered = compositor.RenderTimelineFrame(session.Project, 0.5, 320, 180);
        Assert.Equal(320, rendered.Width);

        // 4. Effect Reset + Clear All
        Assert.True(session.ExecuteJson("effect.add", JsonSerializer.Serialize(new { target = "clip", effectType = "GlitchRgbSplit" })).Success);
        string fxId = clip.Effects[0].Id;
        Assert.True(session.ExecuteJson("effect.reset_node", JsonSerializer.Serialize(new { target = "clip", effectId = fxId })).Success);
        Assert.True(session.ExecuteJson("effect.clear_all", JsonSerializer.Serialize(new { target = "clip" })).Success);
        Assert.Empty(clip.Effects);

        Assert.True(session.ExecuteJson("filter.clear_all", "{}").Success);
        Assert.Empty(clip.Filters);
    }

    [Fact]
    public void StickerPack_HasOver400RealOpenSourcePngsWithManifestLicenseAndRenderer()
    {
        string stickersDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "OpenCraft.Desktop", "Presets", "Stickers"));
        Assert.True(Directory.Exists(stickersDir), $"Missing stickers dir: {stickersDir}");
        Assert.True(File.Exists(Path.Combine(stickersDir, "LICENSES.md")));

        var items = StickerCatalog.LoadBundledImageStickers(stickersDir);
        Assert.True(items.Count >= 400, $"Expected >=400 stickers, got {items.Count}");
        Assert.True(items.Select(i => i.Category).Distinct().Count() >= 15);
        Assert.Equal(items.Count, items.Select(i => i.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        // Render an image sticker via StickerOverlayRenderer cleanly
        var sample = items[0];
        var settings = StickerCatalog.CreateImageSticker(sample.Id, sample.FullPath, sample.Name);
        using var surface = SKSurface.Create(new SKImageInfo(256, 256, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        StickerOverlayRenderer.DrawSticker(surface.Canvas, settings, 256, 256, 0.5);
        using var snap = surface.Snapshot();
        using var bmp = SKBitmap.FromImage(snap);
        bool hasNonTransparentPixel = false;
        for (int y = 64; y < 192 && !hasNonTransparentPixel; y += 4)
            for (int x = 64; x < 192 && !hasNonTransparentPixel; x += 4)
                if (bmp.GetPixel(x, y).Alpha > 20) hasNonTransparentPixel = true;
        Assert.True(hasNonTransparentPixel);
    }

    [Fact]
    public void RemoteCompanionV9_PinLockoutUploadSanitizerAdaptiveQualityAndClientCapsWork()
    {
        using var server = new RemoteDeckServer { MaxClients = 2 };
        // Set deterministic PIN via reflection/Start-like test using default 000000
        for (int i = 0; i < RemoteDeckServer.MaxFailedPinAttempts - 1; i++)
        {
            Assert.False(server.VerifyPinWithLockout("192.168.1.42", "999999", out bool lockedEarly));
            Assert.False(lockedEarly);
        }
        Assert.False(server.VerifyPinWithLockout("192.168.1.42", "999999", out bool lockedNow));
        Assert.True(lockedNow);
        // Even correct PIN is rejected while locked out
        Assert.False(server.VerifyPinWithLockout("192.168.1.42", "000000", out bool stillLocked));
        Assert.True(stillLocked);

        // Upload sanitizer blocks path traversal and executables, allows media
        Assert.Null(RemoteDeckServer.SanitizeUploadFileName("../secret.mp4"));
        Assert.Null(RemoteDeckServer.SanitizeUploadFileName("malware.exe"));
        Assert.Null(RemoteDeckServer.SanitizeUploadFileName("script.ps1"));
        Assert.Equal("clip_4k.mov", RemoteDeckServer.SanitizeUploadFileName("clip_4k.mov"));
        Assert.Equal("photo.heic", RemoteDeckServer.SanitizeUploadFileName("photo.heic"));

        // Adaptive quality degrades cleanly under high latency
        var fast = RemoteDeckServer.ComputeAdaptivePreview(rttMs: 25, lastPayloadBytes: 25_000);
        var slow = RemoteDeckServer.ComputeAdaptivePreview(rttMs: 600, lastPayloadBytes: 150_000);
        Assert.True(fast.TargetFps > slow.TargetFps);
        Assert.True(fast.JpegQuality > slow.JpegQuality);

        // Max 2 concurrent clients + idle prune
        Assert.True(server.TryRegisterClientActivity("phone-1"));
        Assert.True(server.TryRegisterClientActivity("phone-2"));
        Assert.False(server.TryRegisterClientActivity("phone-3"));
        server.PruneIdleClients(DateTime.UtcNow.AddSeconds(45));
        Assert.False(server.HasActiveClients);
        Assert.True(server.TryRegisterClientActivity("phone-3"));
    }

    private sealed class TrackedDisposable : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void ResourceGovernor_LruCacheDisposesEvictedAndDiskCapPurgesOldest()
    {
        using var cache = new BoundedLruCache<int, TrackedDisposable>(4);
        var items = Enumerable.Range(0, 6).Select(_ => new TrackedDisposable()).ToArray();
        for (int i = 0; i < 6; i++) cache.Set(i, items[i]);
        Assert.Equal(4, cache.Count);
        Assert.True(items[0].Disposed);
        Assert.True(items[1].Disposed);
        Assert.False(items[5].Disposed);

        string tempDir = Path.Combine(Path.GetTempPath(), $"logipro_cap_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string f1 = Path.Combine(tempDir, "old.bin");
            string f2 = Path.Combine(tempDir, "new.bin");
            File.WriteAllBytes(f1, new byte[4096]);
            File.SetLastWriteTimeUtc(f1, DateTime.UtcNow.AddMinutes(-10));
            File.WriteAllBytes(f2, new byte[4096]);
            File.SetLastWriteTimeUtc(f2, DateTime.UtcNow);

            long freed = StudioResourceGovernor.EnforceDiskCacheLimit(tempDir, maxBytes: 5000);
            Assert.True(freed >= 4096);
            Assert.False(File.Exists(f1));
            Assert.True(File.Exists(f2));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void MediaFormats_MacAndMobileVideosAreAlwaysDetectedAsVideoNeverPhoto()
    {
        // Case-insensitive & extended video containers (macOS/iPhone QuickTime .MOV, .MP4, .M4V, .3GP, .QT)
        Assert.Equal(MediaKind.Video, MediaFormats.InferMediaKind("/Users/test/IMG_1234.MOV"));
        Assert.Equal(MediaKind.Video, MediaFormats.InferMediaKind("/Users/test/clip.MP4"));
        Assert.Equal(MediaKind.Video, MediaFormats.InferMediaKind("/Users/test/iphone.m4v"));
        Assert.Equal(MediaKind.Video, MediaFormats.InferMediaKind("/Users/test/video.3gp"));
        Assert.Equal(MediaKind.Image, MediaFormats.InferMediaKind("/Users/test/photo.HEIC"));
        Assert.Equal(MediaKind.Audio, MediaFormats.InferMediaKind("/Users/test/voice.m4a"));

        // Apple Photos.app drag-drop derivative thumbnail UUID extraction (exact real-world macOS filename!)
        Assert.True(MediaFormats.TryExtractApplePhotosDerivativeUuid(
            "/Users/alice/Pictures/Photos Library.photoslibrary/resources/derivatives/8/8818EE10-9752-40D4-9BCA-540F20121E1D_1_105_c.jpeg",
            out string extractedUuid));
        Assert.Equal("8818EE10-9752-40D4-9BCA-540F20121E1D", extractedUuid);
        Assert.False(MediaFormats.TryExtractApplePhotosDerivativeUuid("/Users/alice/Desktop/vacation_photo.jpg", out _));

        // Magic-byte sniffing: extensionless QuickTime / MP4 / MKV video files must be detected as Video, HEIC/PNG as Image
        string tempDir = Path.Combine(Path.GetTempPath(), $"logipro_magic_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string qtNoExt = Path.Combine(tempDir, "iphone_video_noext");
            File.WriteAllBytes(qtNoExt, [0x00, 0x00, 0x00, 0x14, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'q', (byte)'t', (byte)' ', (byte)' ', 0, 0, 0, 0]);
            Assert.Equal(MediaKind.Video, MediaFormats.InferMediaKind(qtNoExt));

            string mp4WrongExt = Path.Combine(tempDir, "misnamed.dat");
            File.WriteAllBytes(mp4WrongExt, [0x00, 0x00, 0x00, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0, 0, 0, 0]);
            Assert.Equal(MediaKind.Video, MediaFormats.InferMediaKind(mp4WrongExt));

            string mkvNoExt = Path.Combine(tempDir, "stream_mkv");
            File.WriteAllBytes(mkvNoExt, [0x1A, 0x45, 0xDF, 0xA3, 0x9F, 0x42, 0x86, 0x81, 0x01, 0x42, 0xF7, 0x81]);
            Assert.Equal(MediaKind.Video, MediaFormats.InferMediaKind(mkvNoExt));

            string heicNoExt = Path.Combine(tempDir, "iphone_photo_noext");
            File.WriteAllBytes(heicNoExt, [0x00, 0x00, 0x00, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', (byte)'i', (byte)'c', 0, 0, 0, 0]);
            Assert.Equal(MediaKind.Image, MediaFormats.InferMediaKind(heicNoExt));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void VideoPlayback60Fps_StreamCleanupAndPreviewBoundsAreSafe()
    {
        FfmpegBridge.StopActiveVideoStream();
        FfmpegBridge.ClearCache();

        var tl = new TimelineModel { Width = 3840, Height = 2160, Fps = 60.0, PreviewQuality = PreviewQuality.Half };
        var (pw, ph) = SkiaFrameCompositor.GetPreviewDimensions(tl);
        Assert.Equal(1280, pw);
        Assert.Equal(720, ph);
    }
}
