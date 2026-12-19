using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using OpenCraft.Core;
using OpenCraft.Core.Timeline;
using OpenCraft.Rendering.Compositor;
using SkiaSharp;

namespace OpenCraft.Rendering.Media;

public sealed record MediaProbeResult(
    bool Success,
    int Width,
    int Height,
    double Fps,
    double DurationSeconds,
    bool HasAudio,
    string Message,
    bool HasVideo = true);

/// <summary>
/// Cross-platform FFmpeg / FFprobe bridge for Windows and macOS native builds, with graceful fallback when FFmpeg is absent.
/// </summary>
public static class FfmpegBridge
{
    private static readonly ConcurrentDictionary<string, (byte[] Rgba, int W, int H)> FrameCache = new(StringComparer.Ordinal);
    private static readonly Queue<string> FrameCacheOrder = new();
    private static readonly object CacheLock = new();
    private const int MaxCachedFrames = 72;

    private static readonly object StreamLock = new();
    private static VideoStreamSession? _activeStream;
    private static readonly ConcurrentDictionary<string, double> KnownVideoFps = new(StringComparer.Ordinal);

    public static void StopActiveVideoStream()
    {
        lock (StreamLock)
        {
            _activeStream?.Dispose();
            _activeStream = null;
        }
    }

    public static void ClearCache()
    {
        StopActiveVideoStream();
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

    public static string? FindMacAvHelperPath()
    {
        if (!OperatingSystem.IsMacOS()) return null;
        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "tools", "avhelper"),
            Path.Combine(AppContext.BaseDirectory, "avhelper")
        ];
        foreach (string c in candidates)
        {
            if (File.Exists(c)) return c;
        }
        return null;
    }

    public static bool IsNativeMacVideoAvailable => FindMacAvHelperPath() != null;
    public static bool IsVideoDecodingAvailable => IsFfmpegAvailable || IsNativeMacVideoAvailable;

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
            return new MediaProbeResult(false, 1920, 1080, 30, 5, false, "Fichier introuvable.", HasVideo: false);

        var inferredKind = MediaFormats.InferMediaKind(filePath);
        if (inferredKind == MediaKind.Image)
        {
            try
            {
                using var codec = SKCodec.Create(filePath);
                if (codec != null)
                    return new MediaProbeResult(true, codec.Info.Width, codec.Info.Height, 30, 5.0, false, "Image analysée nativement.", HasVideo: false);
            }
            catch { }
        }

        // On macOS, prefer native AVFoundation helper when ffprobe is absent (or always for instant Apple Silicon probe)
        string? ffprobe = FindFfprobePath();
        if (ffprobe == null && FindMacAvHelperPath() is { } avHelper)
        {
            var macProbe = await ProbeWithMacAvHelperAsync(avHelper, filePath, ct);
            if (macProbe != null) return macProbe;
        }

        if (ffprobe == null)
            return new MediaProbeResult(false, 1920, 1080, 30, inferredKind == MediaKind.Image ? 5.0 : 10.0, inferredKind is MediaKind.Video or MediaKind.Audio, "ffprobe non détecté ; dimensions par défaut utilisées.", HasVideo: inferredKind == MediaKind.Video);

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
                return new MediaProbeResult(false, 1920, 1080, 30, 10, false, "Échec démarrage ffprobe.", HasVideo: inferredKind == MediaKind.Video);

            string json = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);

            using var doc = JsonDocument.Parse(json);
            int width = 1920, height = 1080;
            double fps = 30.0, duration = 10.0;
            bool hasAudio = false;
            bool hasVideo = false;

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
                        hasVideo = true;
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

            if (hasVideo && fps >= 1.0)
                KnownVideoFps[filePath] = fps;
            return new MediaProbeResult(true, width, height, fps, duration, hasAudio, "OK", HasVideo: hasVideo);
        }
        catch (Exception ex)
        {
            if (FindMacAvHelperPath() is { } avFallback)
            {
                var macProbe = await ProbeWithMacAvHelperAsync(avFallback, filePath, ct);
                if (macProbe != null) return macProbe;
            }
            return new MediaProbeResult(false, 1920, 1080, 30, 10, false, ex.Message, HasVideo: inferredKind == MediaKind.Video);
        }
    }

    private static async Task<MediaProbeResult?> ProbeWithMacAvHelperAsync(string avHelper, string filePath, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = avHelper,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("probe");
            psi.ArgumentList.Add(filePath);

            using var proc = Process.Start(psi);
            if (proc == null) return null;
            string json = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            if (string.IsNullOrWhiteSpace(json)) return null;

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            bool ok = root.TryGetProperty("ok", out var okP) && okP.GetBoolean();
            int w = root.TryGetProperty("width", out var wP) ? Math.Max(16, wP.GetInt32()) : 1920;
            int h = root.TryGetProperty("height", out var hP) ? Math.Max(16, hP.GetInt32()) : 1080;
            double fps = root.TryGetProperty("fps", out var fP) ? Math.Clamp(fP.GetDouble(), 1.0, 240.0) : 30.0;
            double dur = root.TryGetProperty("duration", out var dP) ? Math.Max(0.1, dP.GetDouble()) : 10.0;
            bool hasVideo = root.TryGetProperty("hasVideo", out var vP) && vP.GetBoolean();
            bool hasAudio = root.TryGetProperty("hasAudio", out var aP) && aP.GetBoolean();
            if (ok && hasVideo && fps >= 1.0)
                KnownVideoFps[filePath] = fps;
            return ok ? new MediaProbeResult(true, w, h, fps, dur, hasAudio, "AVFoundation", HasVideo: hasVideo) : null;
        }
        catch
        {
            return null;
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

        // On macOS, decode HEIC/HEIF/DNG/RAW natively via Apple ImageIO helper
        if (FindMacAvHelperPath() is { } avHelper)
        {
            var macImg = DecodeImageWithMacAvHelper(avHelper, filePath, maxDimension);
            if (macImg != null) return macImg;
        }

        // Fallback via FFmpeg for HEIC, TIFF, animated GIF frame, etc.
        return DecodeVideoFrame(filePath, 0, Math.Min(1920, maxDimension), Math.Min(1080, maxDimension));
    }

    private static SKImage? DecodeImageWithMacAvHelper(string avHelper, string filePath, int maxDimension)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = avHelper,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("image");
            psi.ArgumentList.Add(filePath);
            psi.ArgumentList.Add(Math.Clamp(maxDimension, 64, 4096).ToString(CultureInfo.InvariantCulture));

            using var proc = Process.Start(psi);
            if (proc == null) return null;

            var stream = proc.StandardOutput.BaseStream;
            byte[] hdr = new byte[8];
            int hr = 0;
            while (hr < 8)
            {
                int r = stream.Read(hdr, hr, 8 - hr);
                if (r <= 0) break;
                hr += r;
            }
            if (hr < 8) return null;

            int w = BitConverter.ToInt32(hdr, 0);
            int h = BitConverter.ToInt32(hdr, 4);
            if (w <= 0 || h <= 0 || w > 8192 || h > 8192) return null;

            int expectedBytes = w * h * 4;
            byte[] buffer = new byte[expectedBytes];
            int totalRead = 0;
            while (totalRead < expectedBytes)
            {
                int r = stream.Read(buffer, totalRead, expectedBytes - totalRead);
                if (r <= 0) break;
                totalRead += r;
            }
            proc.WaitForExit(5000);
            if (totalRead < expectedBytes) return null;

            var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
            return SKImage.FromPixelCopy(info, buffer, w * 4);
        }
        catch
        {
            return null;
        }
    }

    public static SKImage? DecodeVideoFrame(string filePath, double timeSeconds, int targetWidth, int targetHeight)
    {
        if (!File.Exists(filePath)) return null;

        int quantSlot = (int)Math.Round(Math.Max(0, timeSeconds) * 60.0);
        string cacheKey = $"{filePath}|{quantSlot}|{targetWidth}x{targetHeight}";
        var info = new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);

        if (FrameCache.TryGetValue(cacheKey, out var cached))
            return SKImage.FromPixelCopy(info, cached.Rgba, targetWidth * 4);

        string? ffmpeg = FindFfmpegPath();
        string? avHelper = ffmpeg == null ? FindMacAvHelperPath() : null;
        if (ffmpeg == null && avHelper == null) return null;

        // Fast 60fps path: pull pre-decoded hardware frame from persistent streaming decoder (zero per-frame process spawn & zero LOH alloc!)
        var streamed = TryReadFromPersistentStream(filePath, timeSeconds, targetWidth, targetHeight, info, ffmpeg, avHelper);
        if (streamed != null)
            return streamed;

        // Single-frame fallback (e.g., thumbnail extraction or codec that exited early)
        return DecodeSingleVideoFrameProcess(filePath, timeSeconds, targetWidth, targetHeight, cacheKey, info, ffmpeg, avHelper);
    }

    private static void CacheDecodedFrame(string cacheKey, byte[] buffer, int width, int height)
    {
        lock (CacheLock)
        {
            if (!FrameCache.ContainsKey(cacheKey))
            {
                FrameCache[cacheKey] = (buffer, width, height);
                FrameCacheOrder.Enqueue(cacheKey);
                while (FrameCacheOrder.Count > MaxCachedFrames)
                {
                    string oldest = FrameCacheOrder.Dequeue();
                    FrameCache.TryRemove(oldest, out _);
                }
            }
        }
    }

    private static SKImage? TryReadFromPersistentStream(
        string filePath,
        double timeSeconds,
        int targetWidth,
        int targetHeight,
        SKImageInfo info,
        string? ffmpeg,
        string? avHelper)
    {
        // Only use persistent stream for real viewport sizes (not tiny thumbnails)
        if (targetWidth < 240 || targetHeight < 135) return null;

        VideoStreamSession? session;
        bool newlyStarted = false;
        lock (StreamLock)
        {
            bool compatible = _activeStream != null
                && !_activeStream.IsClosed
                && string.Equals(_activeStream.FilePath, filePath, StringComparison.Ordinal)
                && _activeStream.Width == targetWidth
                && _activeStream.Height == targetHeight
                && timeSeconds >= _activeStream.LastServedPts - 0.12
                && timeSeconds <= _activeStream.LastServedPts + 1.50;

            if (!compatible)
            {
                _activeStream?.Dispose();
                double sourceFps = KnownVideoFps.TryGetValue(filePath, out double f) && f >= 10.0 ? f : 60.0;
                _activeStream = VideoStreamSession.Start(filePath, Math.Max(0, timeSeconds), targetWidth, targetHeight, sourceFps, ffmpeg, avHelper);
                newlyStarted = true;
            }
            session = _activeStream;
        }

        if (session == null) return null;
        return session.ReadImageAt(timeSeconds, info, timeoutMs: newlyStarted ? 900 : 75);
    }

    private static SKImage? DecodeSingleVideoFrameProcess(
        string filePath,
        double timeSeconds,
        int targetWidth,
        int targetHeight,
        string cacheKey,
        SKImageInfo info,
        string? ffmpeg,
        string? avHelper)
    {
        try
        {
            string ts = Math.Max(0, timeSeconds).ToString("0.###", CultureInfo.InvariantCulture);
            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg ?? avHelper!,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            if (ffmpeg != null)
            {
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
            }
            else
            {
                psi.ArgumentList.Add("frame");
                psi.ArgumentList.Add(filePath);
                psi.ArgumentList.Add(ts);
                psi.ArgumentList.Add(targetWidth.ToString(CultureInfo.InvariantCulture));
                psi.ArgumentList.Add(targetHeight.ToString(CultureInfo.InvariantCulture));
            }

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
            proc.WaitForExit(5000);

            if (totalRead < expectedBytes) return null;

            CacheDecodedFrame(cacheKey, buffer, targetWidth, targetHeight);
            return SKImage.FromPixelCopy(info, buffer, targetWidth * 4);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Persistent streaming hardware video decoder (Apple AVAssetReader VideoToolbox on macOS,
    /// FFmpeg rawvideo pipe on Windows/Linux) with bounded 20-frame pre-decoded ring buffer for silky 60fps playback.
    /// </summary>
    private sealed class VideoStreamSession : IDisposable
    {
        private const int MaxBufferedFrames = 20;
        private readonly object _queueLock = new();
        private readonly Queue<(double Pts, byte[] Rgba)> _frames = new();
        private readonly Process _process;
        private readonly bool _hasPtsHeader;
        private readonly double _startSec;
        private readonly double _assumedFps;
        private readonly int _frameBytes;
        private byte[]? _lastServedFrame;
        private bool _eof;
        private volatile bool _disposed;

        public string FilePath { get; }
        public int Width { get; }
        public int Height { get; }
        public double LastServedPts { get; private set; }
        public bool IsClosed => _disposed || (_eof && _frames.Count == 0);

        private VideoStreamSession(
            string filePath,
            double startSec,
            int width,
            int height,
            double assumedFps,
            Process process,
            bool hasPtsHeader)
        {
            FilePath = filePath;
            _startSec = startSec;
            LastServedPts = startSec;
            Width = width;
            Height = height;
            _assumedFps = Math.Clamp(assumedFps, 10.0, 120.0);
            _frameBytes = width * height * 4;
            _process = process;
            _hasPtsHeader = hasPtsHeader;

            var readerThread = new Thread(ReadLoop) { IsBackground = true, Name = "LogiPro.VideoStreamReader" };
            readerThread.Start();
        }

        public static VideoStreamSession? Start(
            string filePath,
            double startSec,
            int width,
            int height,
            double assumedFps,
            string? ffmpeg,
            string? avHelper)
        {
            try
            {
                bool useMacAvHelper = avHelper != null && (ffmpeg == null || OperatingSystem.IsMacOS());
                string ts = Math.Max(0, startSec).ToString("0.###", CultureInfo.InvariantCulture);
                var psi = new ProcessStartInfo
                {
                    FileName = useMacAvHelper ? avHelper! : ffmpeg!,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                if (useMacAvHelper)
                {
                    psi.ArgumentList.Add("stream");
                    psi.ArgumentList.Add(filePath);
                    psi.ArgumentList.Add(ts);
                    psi.ArgumentList.Add(width.ToString(CultureInfo.InvariantCulture));
                    psi.ArgumentList.Add(height.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    psi.ArgumentList.Add("-ss");
                    psi.ArgumentList.Add(ts);
                    psi.ArgumentList.Add("-i");
                    psi.ArgumentList.Add(filePath);
                    psi.ArgumentList.Add("-an");
                    psi.ArgumentList.Add("-sn");
                    psi.ArgumentList.Add("-f");
                    psi.ArgumentList.Add("rawvideo");
                    psi.ArgumentList.Add("-pix_fmt");
                    psi.ArgumentList.Add("rgba");
                    psi.ArgumentList.Add("-vf");
                    psi.ArgumentList.Add($"scale={width}:{height}:force_original_aspect_ratio=decrease,pad={width}:{height}:(ow-iw)/2:(oh-ih)/2");
                    psi.ArgumentList.Add("pipe:1");
                }

                var proc = Process.Start(psi);
                if (proc == null) return null;
                // Drain stderr asynchronously so child never blocks on stderr pipe buffer
                proc.BeginErrorReadLine();
                return new VideoStreamSession(filePath, startSec, width, height, assumedFps, proc, hasPtsHeader: useMacAvHelper);
            }
            catch
            {
                return null;
            }
        }

        private void ReadLoop()
        {
            var stream = _process.StandardOutput.BaseStream;
            byte[] ptsBuf = new byte[8];
            long frameIndex = 0;

            try
            {
                while (!_disposed)
                {
                    double pts;
                    if (_hasPtsHeader)
                    {
                        if (!ReadExact(stream, ptsBuf, 8)) break;
                        pts = BitConverter.Int64BitsToDouble(BitConverter.ToInt64(ptsBuf, 0));
                    }
                    else
                    {
                        pts = _startSec + frameIndex / _assumedFps;
                    }

                    byte[] rgba = ArrayPool<byte>.Shared.Rent(_frameBytes);
                    if (!ReadExact(stream, rgba, _frameBytes))
                    {
                        ArrayPool<byte>.Shared.Return(rgba);
                        break;
                    }
                    frameIndex++;

                    lock (_queueLock)
                    {
                        while (!_disposed && _frames.Count >= MaxBufferedFrames)
                            Monitor.Wait(_queueLock, 250);
                        if (_disposed)
                        {
                            ArrayPool<byte>.Shared.Return(rgba);
                            break;
                        }
                        _frames.Enqueue((pts, rgba));
                        Monitor.PulseAll(_queueLock);
                    }
                }
            }
            catch { }
            finally
            {
                lock (_queueLock)
                {
                    _eof = true;
                    Monitor.PulseAll(_queueLock);
                }
            }
        }

        private static bool ReadExact(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int r = stream.Read(buffer, offset, count - offset);
                if (r <= 0) return false;
                offset += r;
            }
            return true;
        }

        public SKImage? ReadImageAt(double targetSeconds, SKImageInfo info, int timeoutMs)
        {
            var deadline = Environment.TickCount64 + timeoutMs;
            lock (_queueLock)
            {
                while (!_disposed)
                {
                    // Drop outdated frames older than targetSeconds (returning pooled buffers immediately -> 0 LOH GC!)
                    while (_frames.Count > 1 && _frames.Peek().Pts < targetSeconds - 0.008)
                    {
                        var skipped = _frames.Dequeue();
                        if (_lastServedFrame != null) ArrayPool<byte>.Shared.Return(_lastServedFrame);
                        _lastServedFrame = skipped.Rgba;
                        LastServedPts = skipped.Pts;
                        Monitor.PulseAll(_queueLock);
                    }

                    if (_frames.Count > 0)
                    {
                        var next = _frames.Peek();
                        if (next.Pts <= targetSeconds + 0.035 || _lastServedFrame == null)
                        {
                            _frames.Dequeue();
                            if (_lastServedFrame != null) ArrayPool<byte>.Shared.Return(_lastServedFrame);
                            _lastServedFrame = next.Rgba;
                            LastServedPts = next.Pts;
                            Monitor.PulseAll(_queueLock);
                            return SKImage.FromPixelCopy(info, _lastServedFrame, Width * 4);
                        }
                        return SKImage.FromPixelCopy(info, _lastServedFrame, Width * 4);
                    }

                    if (_eof)
                        return _lastServedFrame != null ? SKImage.FromPixelCopy(info, _lastServedFrame, Width * 4) : null;

                    int remaining = (int)(deadline - Environment.TickCount64);
                    if (remaining <= 0)
                        return _lastServedFrame != null ? SKImage.FromPixelCopy(info, _lastServedFrame, Width * 4) : null;

                    Monitor.Wait(_queueLock, Math.Min(remaining, 15));
                }
                return null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_queueLock)
            {
                while (_frames.Count > 0)
                    ArrayPool<byte>.Shared.Return(_frames.Dequeue().Rgba);
                if (_lastServedFrame != null)
                {
                    ArrayPool<byte>.Shared.Return(_lastServedFrame);
                    _lastServedFrame = null;
                }
                Monitor.PulseAll(_queueLock);
            }
            try
            {
                if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            }
            catch { }
            try { _process.Dispose(); } catch { }
        }
    }

    public sealed record MacPhotosResolveResult(bool Resolved, bool IsVideo, string? ResolvedPath, string Reason);

    public static async Task<MacPhotosResolveResult> TryResolveApplePhotosVideoAsync(
        string droppedPath,
        string uuid,
        string destDir,
        CancellationToken ct = default)
    {
        string? avHelper = FindMacAvHelperPath();
        if (avHelper == null)
            return new MacPhotosResolveResult(false, false, null, "no_avhelper");

        try
        {
            Directory.CreateDirectory(destDir);
            var psi = new ProcessStartInfo
            {
                FileName = avHelper,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("resolve-photos");
            psi.ArgumentList.Add(droppedPath);
            psi.ArgumentList.Add(uuid);
            psi.ArgumentList.Add(destDir);

            using var proc = Process.Start(psi);
            if (proc == null)
                return new MacPhotosResolveResult(false, false, null, "start_failed");

            string json = await proc.StandardOutput.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            if (string.IsNullOrWhiteSpace(json))
                return new MacPhotosResolveResult(false, false, null, "empty_output");

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            bool resolved = root.TryGetProperty("resolved", out var rP) && rP.GetBoolean();
            bool isVideo = root.TryGetProperty("isVideo", out var vP) && vP.GetBoolean();
            string? path = root.TryGetProperty("path", out var pP) ? pP.GetString() : null;
            string reason = root.TryGetProperty("reason", out var reP) ? (reP.GetString() ?? "") : "";
            return new MacPhotosResolveResult(resolved && !string.IsNullOrWhiteSpace(path) && File.Exists(path), isVideo, path, reason);
        }
        catch (Exception ex)
        {
            return new MacPhotosResolveResult(false, false, null, ex.Message);
        }
    }

    public static bool TryExtractAudioWavWithMacAvHelper(string sourcePath, string outWavPath)
    {
        string? avHelper = FindMacAvHelperPath();
        if (avHelper == null || !File.Exists(sourcePath)) return false;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = avHelper,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("audio");
            psi.ArgumentList.Add(sourcePath);
            psi.ArgumentList.Add(outWavPath);
            using var proc = Process.Start(psi);
            proc?.WaitForExit(15000);
            return File.Exists(outWavPath) && new FileInfo(outWavPath).Length > 44;
        }
        catch
        {
            return false;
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
