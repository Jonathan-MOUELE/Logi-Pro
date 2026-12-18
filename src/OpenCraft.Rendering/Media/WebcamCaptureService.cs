using System.Diagnostics;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace OpenCraft.Rendering.Media;

public sealed record WebcamDeviceInfo(string Id, string DisplayName, bool IsVirtual);

/// <summary>
/// Cross-platform live camera capture via FFmpeg (dshow on Windows, avfoundation on macOS)
/// with an automatic Virtual Studio Camera fallback using bundled studio samples.
/// </summary>
public sealed class WebcamCaptureService : IDisposable
{
    public const string VirtualPortraitId = "virtual:portrait";
    public const string VirtualGreenScreenId = "virtual:greenscreen";

    private CancellationTokenSource? _cts;
    private Task? _captureTask;

    public bool IsRunning => _captureTask is { IsCompleted: false };
    public event Action<SKImage>? FrameCaptured;
    public event Action<string>? StatusChanged;

    public static List<WebcamDeviceInfo> ListDevices()
    {
        var list = new List<WebcamDeviceInfo>
        {
            new(VirtualGreenScreenId, "Caméra Studio Fond Vert (Démo)", true),
            new(VirtualPortraitId, "Caméra Studio Portrait Cinéma (Démo)", true)
        };

        string? ffmpeg = FfmpegBridge.FindFfmpegPath();
        if (ffmpeg == null) return list;

        try
        {
            string args = OperatingSystem.IsWindows()
                ? "-list_devices true -f dshow -i dummy"
                : "-f avfoundation -list_devices true -i \"\"";

            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                Arguments = args,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return list;
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(2500);

            if (OperatingSystem.IsWindows())
            {
                bool inVideo = false;
                foreach (string line in stderr.Split('\n'))
                {
                    if (line.Contains("DirectShow video devices", StringComparison.OrdinalIgnoreCase)) { inVideo = true; continue; }
                    if (line.Contains("DirectShow audio devices", StringComparison.OrdinalIgnoreCase)) break;
                    if (!inVideo) continue;
                    var m = Regex.Match(line, "\"([^\"]+)\"");
                    if (m.Success)
                        list.Insert(0, new WebcamDeviceInfo($"dshow:{m.Groups[1].Value}", m.Groups[1].Value, false));
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                bool inVideo = false;
                foreach (string line in stderr.Split('\n'))
                {
                    if (line.Contains("AVFoundation video devices", StringComparison.OrdinalIgnoreCase)) { inVideo = true; continue; }
                    if (line.Contains("AVFoundation audio devices", StringComparison.OrdinalIgnoreCase)) break;
                    if (!inVideo) continue;
                    var m = Regex.Match(line, @"\[(\d+)\]\s+(.+)$");
                    if (m.Success)
                        list.Insert(0, new WebcamDeviceInfo($"avf:{m.Groups[1].Value}", m.Groups[2].Value.Trim(), false));
                }
            }
        }
        catch
        {
            // Keep virtual studio cameras on probe failure
        }

        return list;
    }

    public void Start(string deviceId, int width = 1280, int height = 720)
    {
        Stop();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        if (deviceId.StartsWith("virtual:", StringComparison.OrdinalIgnoreCase) || FfmpegBridge.FindFfmpegPath() == null)
        {
            _captureTask = Task.Run(() => RunVirtualCameraLoop(deviceId, width, height, ct), ct);
        }
        else
        {
            _captureTask = Task.Run(() => RunFfmpegCameraLoop(deviceId, width, height, ct), ct);
        }
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _captureTask?.Wait(800); } catch { }
        _cts?.Dispose();
        _cts = null;
        _captureTask = null;
        StatusChanged?.Invoke("Caméra arrêtée.");
    }

    private async Task RunVirtualCameraLoop(string deviceId, int width, int height, CancellationToken ct)
    {
        string sampleName = deviceId == VirtualPortraitId ? SampleAssetCatalog.PortraitFile : SampleAssetCatalog.GreenScreenFile;
        using var baseImg = SampleAssetCatalog.LoadSampleImage(sampleName)
            ?? ProceduralMediaGenerator.RenderProceduralFrame(ProceduralMediaGenerator.SkinToneChartPreset, width, height, 0);

        StatusChanged?.Invoke($"Caméra Studio active ({sampleName})");
        double t = 0;
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);

        while (!ct.IsCancellationRequested)
        {
            using var surface = SKSurface.Create(info);
            var canvas = surface.Canvas;
            canvas.Clear(SKColors.Black);

            // Subtle breathing micro-motion so live filters/scopes feel alive
            float zoom = 1.02f + 0.01f * MathF.Sin((float)t * 1.4f);
            float dx = MathF.Sin((float)t * 0.9f) * 8f;
            canvas.Save();
            canvas.Translate(width * 0.5f + dx, height * 0.5f);
            canvas.Scale(zoom, zoom);
            canvas.Translate(-width * 0.5f, -height * 0.5f);
            canvas.DrawImage(baseImg, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear));
            canvas.Restore();

            var frame = surface.Snapshot();
            FrameCaptured?.Invoke(frame);
            frame.Dispose();

            t += 0.05;
            try { await Task.Delay(50, ct); } catch (OperationCanceledException) { break; }
        }
    }

    private void RunFfmpegCameraLoop(string deviceId, int width, int height, CancellationToken ct)
    {
        string? ffmpeg = FfmpegBridge.FindFfmpegPath();
        if (ffmpeg == null) return;

        string inputArgs = deviceId.StartsWith("dshow:", StringComparison.Ordinal)
            ? $"-f dshow -video_size {width}x{height} -i video=\"{deviceId[6..]}\""
            : $"-f avfoundation -framerate 30 -video_size {width}x{height} -i \"{deviceId[4..]}\"";

        var psi = new ProcessStartInfo
        {
            FileName = ffmpeg,
            Arguments = $"{inputArgs} -f rawvideo -pix_fmt rgba -vf scale={width}:{height} pipe:1",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi);
        if (proc == null) return;

        StatusChanged?.Invoke($"Caméra en direct : {deviceId}");
        int frameBytes = width * height * 4;
        var buffer = new byte[frameBytes];
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var stream = proc.StandardOutput.BaseStream;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                int read = 0;
                while (read < frameBytes && !ct.IsCancellationRequested)
                {
                    int n = stream.Read(buffer, read, frameBytes - read);
                    if (n <= 0) return;
                    read += n;
                }
                if (read < frameBytes) break;

                using var frame = SKImage.FromPixelCopy(info, buffer, width * 4);
                FrameCaptured?.Invoke(frame);
            }
        }
        finally
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        }
    }

    public void Dispose() => Stop();
}
