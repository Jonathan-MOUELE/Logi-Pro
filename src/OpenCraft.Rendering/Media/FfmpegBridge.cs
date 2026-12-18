using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using OpenCraft.Core;
using OpenCraft.Core.Timeline;
using OpenCraft.Rendering.Compositor;
using SkiaSharp;

namespace OpenCraft.Rendering.Media;

public sealed record MediaProbeResult(bool Success, int Width, int Height, double Fps, double DurationSeconds, bool HasAudio, string Message);

/// <summary>
/// Cross-platform FFmpeg / FFprobe bridge for Windows and macOS native builds, with graceful fallback when FFmpeg is absent.
/// </summary>
public static class FfmpegBridge
{
    private static readonly ConcurrentDictionary<string, (byte[] Rgba, int W, int H)> FrameCache = new(StringComparer.Ordinal);
    private static readonly Queue<string> FrameCacheOrder = new();
    private static readonly object CacheLock = new();
    private const int MaxCachedFrames = 36;

    public static void ClearCache()
    {
        lock (CacheLock)
        {
            FrameCache.Clear();
            FrameCacheOrder.Clear();
        }
    }

    public static string? CustomFfmpegPath { get; set; }

    public static string? FindFfmpegPath()
    {
        if (!string.IsNullOrWhiteSpace(CustomFfmpegPath) && File.Exists(CustomFfmpegPath))
            return CustomFfmpegPath;
        return FindExecutable(OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
    }

    public static string? FindFfprobePath()
    {
        if (!string.IsNullOrWhiteSpace(CustomFfmpegPath))
        {
            string? dir = Path.GetDirectoryName(CustomFfmpegPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                string probe = Path.Combine(dir, OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
                if (File.Exists(probe)) return probe;
            }
        }
        return FindExecutable(OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe");
    }

    public static bool IsFfmpegAvailable => FindFfmpegPath() != null;

    private static string? FindExecutable(string fileName)
    {
        // 1. Bundled alongside the executable (Windows / macOS .app Contents/MacOS/tools)
        string localTool = Path.Combine(AppContext.BaseDirectory, "tools", fileName);
        if (File.Exists(localTool)) return localTool;

        string sameDirTool = Path.Combine(AppContext.BaseDirectory, fileName);
        if (File.Exists(sameDirTool)) return sameDirTool;

        // 2. PATH environment variable
        string? pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrEmpty(pathEnv))
        {
            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = Path.Combine(dir.Trim(), fileName);
                if (File.Exists(candidate)) return candidate;
            }
        }

        // 3. Standard OS installation locations (including WinGet, Scoop, Chocolatey, Homebrew)
        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] commonDirs = OperatingSystem.IsWindows()
            ? [
                @"C:\ffmpeg\bin",
                @"C:\Program Files\ffmpeg\bin",
                @"C:\ProgramData\chocolatey\bin",
                Path.Combine(userProf, "scoop", "shims"),
                Path.Combine(localApp, "Microsoft", "WinGet", "Links"),
                Path.Combine(localApp, "Programs", "OpenCraft Studio", "tools")
            ]
            : ["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin"];

        foreach (string dir in commonDirs)
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            string candidate = Path.Combine(dir, fileName);
            if (File.Exists(candidate)) return candidate;
        }

        if (OperatingSystem.IsWindows())
        {
            string wingetPkgs = Path.Combine(localApp, "Microsoft", "WinGet", "Packages");
            if (Directory.Exists(wingetPkgs))
            {
                try
                {
                    foreach (string dir in Directory.EnumerateDirectories(wingetPkgs, "*FFmpeg*"))
                    {
                        string? found = Directory.EnumerateFiles(dir, fileName, SearchOption.AllDirectories).FirstOrDefault();
                        if (!string.IsNullOrEmpty(found)) return found;
                    }
                }
                catch { }
            }
        }

        return null;
    }

    public static async Task<MediaProbeResult> ProbeMediaAsync(string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
            return new MediaProbeResult(false, 1920, 1080, 30, 5, false, "Fichier introuvable.");

        if (MediaFormats.InferMediaKind(filePath) == MediaKind.Image)
        {
            try
            {
                using var codec = SKCodec.Create(filePath);
                if (codec != null)
                    return new MediaProbeResult(true, codec.Info.Width, codec.Info.Height, 30, 5.0, false, "Image analysée nativement.");
            }
            catch { }
        }

        string? ffprobe = FindFfprobePath();
        if (ffprobe == null)
            return new MediaProbeResult(false, 1920, 1080, 30, 10, false, "ffprobe non détecté ; dimensions par défaut utilisées.");

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = ffprobe,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-v");
            psi.ArgumentList.Add("quiet");
            psi.ArgumentList.Add("-print_format");
            psi.ArgumentList.Add("json");
            psi.ArgumentList.Add("-show_format");
            psi.ArgumentList.Add("-show_streams");
            psi.ArgumentList.Add(filePath);

            using var proc = Process.Start(psi);
            if (proc == null)
                return new MediaProbeResult(false, 1920, 1080, 30, 10, false, "Échec démarrage ffprobe.");

            string json = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            using var doc = JsonDocument.Parse(json);
            int width = 1920, height = 1080;
            double fps = 30.0, duration = 10.0;
            bool hasAudio = false;

            if (doc.RootElement.TryGetProperty("format", out var fmt) &&
                fmt.TryGetProperty("duration", out var durProp) &&
                double.TryParse(durProp.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedDur))
            {
                duration = Math.Max(0.1, parsedDur);
            }

            if (doc.RootElement.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
            {
                foreach (var s in streams.EnumerateArray())
                {
                    string? codecType = s.TryGetProperty("codec_type", out var ctProp) ? ctProp.GetString() : null;
                    if (codecType == "video")
                    {
                        if (s.TryGetProperty("width", out var wp)) width = wp.GetInt32();
                        if (s.TryGetProperty("height", out var hp)) height = hp.GetInt32();
                        if (s.TryGetProperty("r_frame_rate", out var rfp))
                            fps = ParseFraction(rfp.GetString());
                    }
                    else if (codecType == "audio")
                    {
                        hasAudio = true;
                    }
                }
            }

            return new MediaProbeResult(true, width, height, fps, duration, hasAudio, "OK");
        }
        catch (Exception ex)
        {
            return new MediaProbeResult(false, 1920, 1080, 30, 10, false, ex.Message);
        }
    }

    public static SKImage? ImportAndDecodeImage(string filePath, int maxDimension = 3840)
    {
        if (!File.Exists(filePath)) return null;
        try
        {
            using var fs = File.OpenRead(filePath);
            var img = SKImage.FromEncodedData(fs);
            if (img != null)
            {
                if (img.Width <= maxDimension && img.Height <= maxDimension)
                    return img;

                float scale = Math.Min((float)maxDimension / img.Width, (float)maxDimension / img.Height);
                int nw = Math.Max(16, (int)Math.Round(img.Width * scale));
                int nh = Math.Max(16, (int)Math.Round(img.Height * scale));
                var info = new SKImageInfo(nw, nh, SKColorType.Rgba8888, SKAlphaType.Premul);
                using var surface = SKSurface.Create(info);
                surface.Canvas.DrawImage(img, new SKRect(0, 0, nw, nh), new SKSamplingOptions(SKFilterMode.Linear));
                img.Dispose();
                return surface.Snapshot();
            }
        }
        catch { }

        // Fallback via FFmpeg for HEIC, TIFF, animated GIF frame, etc.
        return DecodeVideoFrame(filePath, 0, Math.Min(1920, maxDimension), Math.Min(1080, maxDimension));
    }

    public static SKImage? DecodeVideoFrame(string filePath, double timeSeconds, int targetWidth, int targetHeight)
    {
        if (!File.Exists(filePath)) return null;

        int quantMs = (int)Math.Round(Math.Max(0, timeSeconds) * 30.0);
        string cacheKey = $"{filePath}|{quantMs}|{targetWidth}x{targetHeight}";
        var info = new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);

        if (FrameCache.TryGetValue(cacheKey, out var cached))
            return SKImage.FromPixelCopy(info, cached.Rgba, targetWidth * 4);

        string? ffmpeg = FindFfmpegPath();
        if (ffmpeg == null) return null;

        try
        {
            string ts = Math.Max(0, timeSeconds).ToString("0.###", CultureInfo.InvariantCulture);
            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-ss");
            psi.ArgumentList.Add(ts);
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(filePath);
            psi.ArgumentList.Add("-frames:v");
            psi.ArgumentList.Add("1");
            psi.ArgumentList.Add("-f");
            psi.ArgumentList.Add("rawvideo");
            psi.ArgumentList.Add("-pix_fmt");
            psi.ArgumentList.Add("rgba");
            psi.ArgumentList.Add("-vf");
            psi.ArgumentList.Add($"scale={targetWidth}:{targetHeight}:force_original_aspect_ratio=decrease,pad={targetWidth}:{targetHeight}:(ow-iw)/2:(oh-ih)/2");
            psi.ArgumentList.Add("pipe:1");

            using var proc = Process.Start(psi);
            if (proc == null) return null;

            int expectedBytes = targetWidth * targetHeight * 4;
            var buffer = new byte[expectedBytes];
            int totalRead = 0;
            var stream = proc.StandardOutput.BaseStream;
            while (totalRead < expectedBytes)
            {
                int read = stream.Read(buffer, totalRead, expectedBytes - totalRead);
                if (read <= 0) break;
                totalRead += read;
            }
            proc.WaitForExit(4000);

            if (totalRead < expectedBytes) return null;

            lock (CacheLock)
            {
                if (!FrameCache.ContainsKey(cacheKey))
                {
                    FrameCache[cacheKey] = (buffer, targetWidth, targetHeight);
                    FrameCacheOrder.Enqueue(cacheKey);
                    while (FrameCacheOrder.Count > MaxCachedFrames)
                    {
                        string oldest = FrameCacheOrder.Dequeue();
                        FrameCache.TryRemove(oldest, out _);
                    }
                }
            }
            return SKImage.FromPixelCopy(info, buffer, targetWidth * 4);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<ExportExecutionResult> ExportVideoAsync(
        ProjectDocument project,
        SkiaFrameCompositor compositor,
        ExportSettings settings,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        double start = settings.StartSeconds ?? project.Timeline.InPointSeconds ?? 0.0;
        double end = settings.EndSeconds ?? project.Timeline.OutPointSeconds ?? project.Timeline.TotalDurationSeconds;
        double duration = Math.Max(0.1, end - start);
        double fps = Math.Max(1.0, settings.Fps);
        int totalFrames = Math.Max(1, (int)Math.Ceiling(duration * fps));
        int w = Math.Max(16, settings.Width);
        int h = Math.Max(16, settings.Height);

        if (settings.Format == ExportFormat.PngSequence)
        {
            string outDir = Path.HasExtension(settings.OutputPath)
                ? Path.Combine(Path.GetDirectoryName(settings.OutputPath) ?? ".", Path.GetFileNameWithoutExtension(settings.OutputPath))
                : settings.OutputPath;
            Directory.CreateDirectory(outDir);

            long bytes = 0;
            for (int f = 0; f < totalFrames; f++)
            {
                ct.ThrowIfCancellationRequested();
                double t = start + f / fps;
                using var frame = compositor.RenderTimelineFrame(project, t, w, h);
                using var data = frame.Encode(SKEncodedImageFormat.Png, 100);
                string framePath = Path.Combine(outDir, $"frame_{f:D05}.png");
                await using var fs = File.Create(framePath);
                data.SaveTo(fs);
                bytes += data.Size;
                progress?.Report((f + 1) / (double)totalFrames);
            }
            return new ExportExecutionResult(true, $"Séquence PNG exportée ({totalFrames} images) dans {outDir}", outDir, bytes);
        }

        string? ffmpeg = FindFfmpegPath();
        if (ffmpeg == null)
        {
            return new ExportExecutionResult(
                false,
                "FFmpeg est introuvable sur cette machine pour l'encodage vidéo MP4/MOV/WebM. " +
                "Installez FFmpeg (Windows: 'winget install Gyan.FFmpeg' ; macOS: 'brew install ffmpeg') ou exportez en Séquence PNG / Image PNG.");
        }

        string? parentDir = Path.GetDirectoryName(settings.OutputPath);
        if (!string.IsNullOrEmpty(parentDir))
            Directory.CreateDirectory(parentDir);

        string fpsStr = fps.ToString("0.###", CultureInfo.InvariantCulture);
        string safeCodec = new string((settings.VideoCodec ?? "libx264").Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
        if (string.IsNullOrWhiteSpace(safeCodec)) safeCodec = "libx264";
        int safeBitrate = Math.Clamp(settings.BitrateKbps, 500, 500000);

        var psi = new ProcessStartInfo
        {
            FileName = ffmpeg,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-y");
        psi.ArgumentList.Add("-f");
        psi.ArgumentList.Add("rawvideo");
        psi.ArgumentList.Add("-pix_fmt");
        psi.ArgumentList.Add("rgba");
        psi.ArgumentList.Add("-s");
        psi.ArgumentList.Add($"{w}x{h}");
        psi.ArgumentList.Add("-r");
        psi.ArgumentList.Add(fpsStr);
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add("pipe:0");

        if (settings.Format == ExportFormat.Mov)
        {
            psi.ArgumentList.Add("-c:v"); psi.ArgumentList.Add("prores_ks");
            psi.ArgumentList.Add("-profile:v"); psi.ArgumentList.Add("3");
            psi.ArgumentList.Add("-pix_fmt"); psi.ArgumentList.Add("yuv422p10le");
        }
        else if (settings.Format == ExportFormat.WebM)
        {
            psi.ArgumentList.Add("-c:v"); psi.ArgumentList.Add("libvpx-vp9");
            psi.ArgumentList.Add("-b:v"); psi.ArgumentList.Add($"{safeBitrate}k");
            psi.ArgumentList.Add("-pix_fmt"); psi.ArgumentList.Add("yuv420p");
        }
        else
        {
            psi.ArgumentList.Add("-c:v"); psi.ArgumentList.Add(safeCodec);
            psi.ArgumentList.Add("-b:v"); psi.ArgumentList.Add($"{safeBitrate}k");
            psi.ArgumentList.Add("-pix_fmt"); psi.ArgumentList.Add("yuv420p");
            psi.ArgumentList.Add("-movflags"); psi.ArgumentList.Add("+faststart");
        }
        psi.ArgumentList.Add(settings.OutputPath);

        using var proc = Process.Start(psi);
        if (proc == null)
            return new ExportExecutionResult(false, "Impossible de lancer le processus FFmpeg.");

        var stderrTask = proc.StandardError.ReadToEndAsync(ct);
        var rgbaBuffer = new byte[w * h * 4];
        var dstInfo = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);

        await using (var stdin = proc.StandardInput.BaseStream)
        {
            for (int f = 0; f < totalFrames; f++)
            {
                ct.ThrowIfCancellationRequested();
                double t = start + f / fps;
                using var frame = compositor.RenderTimelineFrame(project, t, w, h);
                using var pixmap = new SKPixmap(dstInfo, System.Runtime.InteropServices.Marshal.UnsafeAddrOfPinnedArrayElement(rgbaBuffer, 0), w * 4);
                // Safe pin via GCHandle
                var handle = System.Runtime.InteropServices.GCHandle.Alloc(rgbaBuffer, System.Runtime.InteropServices.GCHandleType.Pinned);
                try
                {
                    frame.ReadPixels(dstInfo, handle.AddrOfPinnedObject(), w * 4, 0, 0);
                }
                finally
                {
                    handle.Free();
                }

                await stdin.WriteAsync(rgbaBuffer, ct);
                progress?.Report((f + 1) / (double)totalFrames);
            }
            await stdin.FlushAsync(ct);
        }

        await proc.WaitForExitAsync(ct);
        string errText = await stderrTask;

        if (proc.ExitCode != 0 || !File.Exists(settings.OutputPath))
            return new ExportExecutionResult(false, $"FFmpeg a retourné le code {proc.ExitCode}: {errText}");

        long fileSize = new FileInfo(settings.OutputPath).Length;
        return new ExportExecutionResult(true, $"Export vidéo terminé ({totalFrames} images) : {settings.OutputPath}", settings.OutputPath, fileSize);
    }

    /// <summary>
    /// Generates an editing proxy (720p/1080p) using ArgumentList (injection-safe) for 4K/8K/RAW camera files.
    /// </summary>
    public static async Task<string?> GenerateProxyAsync(
        string sourceFilePath,
        string proxiesDir,
        int targetHeight = 720,
        CancellationToken ct = default)
    {
        string? ffmpeg = FindFfmpegPath();
        if (ffmpeg == null || !File.Exists(sourceFilePath)) return null;

        Directory.CreateDirectory(proxiesDir);
        string safeStem = Path.GetFileNameWithoutExtension(sourceFilePath);
        string outPath = Path.Combine(proxiesDir, $"{safeStem}_proxy_{targetHeight}p.mp4");
        if (File.Exists(outPath) && new FileInfo(outPath).Length > 1024)
            return outPath;

        var psi = new ProcessStartInfo
        {
            FileName = ffmpeg,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-y");
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(sourceFilePath);
        psi.ArgumentList.Add("-vf");
        psi.ArgumentList.Add($"scale=-2:{Math.Clamp(targetHeight, 360, 1080)}");
        psi.ArgumentList.Add("-c:v");
        psi.ArgumentList.Add("libx264");
        psi.ArgumentList.Add("-preset");
        psi.ArgumentList.Add("veryfast");
        psi.ArgumentList.Add("-crf");
        psi.ArgumentList.Add("22");
        psi.ArgumentList.Add("-c:a");
        psi.ArgumentList.Add("aac");
        psi.ArgumentList.Add("-b:a");
        psi.ArgumentList.Add("128k");
        psi.ArgumentList.Add(outPath);

        try
        {
            using var proc = Process.Start(psi);
            if (proc == null) return null;
            await proc.WaitForExitAsync(ct);
            return proc.ExitCode == 0 && File.Exists(outPath) ? outPath : null;
        }
        catch
        {
            return null;
        }
    }

    private static double ParseFraction(string? expr)
    {
        if (string.IsNullOrWhiteSpace(expr)) return 30.0;
        var parts = expr.Split('/');
        if (parts.Length == 2 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double num) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double den) &&
            den > 0)
        {
            return num / den;
        }
        return double.TryParse(expr, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 30.0;
    }
}
