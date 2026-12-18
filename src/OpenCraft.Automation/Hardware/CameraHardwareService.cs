using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using OpenCraft.Core.Hardware;
using OpenCraft.Rendering.Media;

namespace OpenCraft.Automation.Hardware;

public sealed record ConnectedCameraDevice(
    string DeviceId,
    string FriendlyName,
    string VendorIdHex,
    string ConnectionType,
    bool IsSupportedProGear,
    CameraProfile? MatchedProfile);

public sealed record ProIngestResult(
    bool Success,
    string SourcePath,
    string DestinationPath,
    string? ProxyPath,
    string Sha256Hex,
    CameraProfile? AppliedProfile,
    string? RecommendedLutId,
    string Message);

/// <summary>
/// Detects connected pro USB/PTP/MTP cameras (Nikon, Leica, Samsung, Sony, Canon, Blackmagic, DJI, GoPro, Apple),
/// matches them against Presets/HardwareProfiles/camera-profiles.json, and executes SHA-256 verified ingest + FFmpeg proxies.
/// </summary>
public static class CameraHardwareService
{
    private static readonly Regex VidRegex = new(@"VID_([0-9A-Fa-f]{4})", RegexOptions.Compiled);

    public static List<ConnectedCameraDevice> ScanConnectedCameras(CameraDatabase database)
    {
        var results = new List<ConnectedCameraDevice>();

        // 1. Scan removable SD/CFexpress/SSD camera volumes
        try
        {
            if (OperatingSystem.IsWindows())
            {
                foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType == DriveType.Removable))
                {
                    string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? drive.Name : drive.VolumeLabel;
                    var profile = CameraProfileCatalog.MatchByVendorOrModel(database, null, label)
                                  ?? DetectProfileFromCardLayout(database, drive.RootDirectory.FullName);
                    results.Add(new ConnectedCameraDevice(
                        drive.Name,
                        $"{label} ({drive.Name})",
                        profile?.UsbVendorId ?? "CARD",
                        "Carte SD / CFexpress / SSD",
                        profile != null,
                        profile));
                }
            }
        }
        catch { }

        // 2. Scan Windows USB / WPD / PTP / MTP devices matching known pro camera USB Vendor IDs via Registry (zero COM crash risk)
        if (OperatingSystem.IsWindows())
        {
            try
            {
                ScanWindowsUsbRegistry(database, results);
            }
            catch { }
        }

        return results;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ScanWindowsUsbRegistry(CameraDatabase db, List<ConnectedCameraDevice> sink)
    {
        var knownVids = db.Profiles
            .Select(p => p.UsbVendorId.Replace("0x", "", StringComparison.OrdinalIgnoreCase))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var usbRoot = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
        if (usbRoot == null) return;

        foreach (string subName in usbRoot.GetSubKeyNames())
        {
            var m = VidRegex.Match(subName);
            if (!m.Success) continue;
            string vid4 = m.Groups[1].Value.ToUpperInvariant();
            if (!knownVids.Contains(vid4)) continue;

            using var vidKey = usbRoot.OpenSubKey(subName);
            if (vidKey == null) continue;
            foreach (string instance in vidKey.GetSubKeyNames().Take(3))
            {
                using var instKey = vidKey.OpenSubKey(instance);
                string? friendly = instKey?.GetValue("FriendlyName")?.ToString()
                                   ?? instKey?.GetValue("DeviceDesc")?.ToString();
                if (string.IsNullOrWhiteSpace(friendly)) continue;
                int semi = friendly.LastIndexOf(';');
                if (semi >= 0 && semi + 1 < friendly.Length) friendly = friendly[(semi + 1)..];

                string vidHex = "0x" + vid4;
                var profile = CameraProfileCatalog.MatchByVendorOrModel(db, vidHex, friendly);
                if (sink.Any(d => d.FriendlyName.Equals(friendly, StringComparison.OrdinalIgnoreCase))) continue;

                sink.Add(new ConnectedCameraDevice(
                    $"{subName}\\{instance}",
                    friendly,
                    vidHex,
                    profile?.ConnectionProtocol ?? "USB_PTP_MTP",
                    profile != null,
                    profile));
            }
        }
    }

    private static CameraProfile? DetectProfileFromCardLayout(CameraDatabase db, string rootPath)
    {
        if (Directory.Exists(Path.Combine(rootPath, "PRIVATE", "M4ROOT", "CLIP")))
            return db.Profiles.FirstOrDefault(p => p.Manufacturer.Equals("Sony", StringComparison.OrdinalIgnoreCase));
        if (Directory.Exists(Path.Combine(rootPath, "DCIM")))
        {
            try
            {
                string? firstDir = Directory.EnumerateDirectories(Path.Combine(rootPath, "DCIM")).FirstOrDefault();
                if (firstDir != null)
                {
                    if (firstDir.Contains("NIKON", StringComparison.OrdinalIgnoreCase) || firstDir.Contains("NCZ", StringComparison.OrdinalIgnoreCase))
                        return db.Profiles.FirstOrDefault(p => p.Manufacturer.Equals("Nikon", StringComparison.OrdinalIgnoreCase));
                    if (firstDir.Contains("LEICA", StringComparison.OrdinalIgnoreCase))
                        return db.Profiles.FirstOrDefault(p => p.Manufacturer.Equals("Leica", StringComparison.OrdinalIgnoreCase));
                    if (firstDir.Contains("CANON", StringComparison.OrdinalIgnoreCase))
                        return db.Profiles.FirstOrDefault(p => p.Manufacturer.Equals("Canon", StringComparison.OrdinalIgnoreCase));
                    if (firstDir.Contains("GOPRO", StringComparison.OrdinalIgnoreCase))
                        return db.Profiles.FirstOrDefault(p => p.Manufacturer.Equals("GoPro", StringComparison.OrdinalIgnoreCase));
                    if (firstDir.Contains("DJI", StringComparison.OrdinalIgnoreCase))
                        return db.Profiles.FirstOrDefault(p => p.Manufacturer.Equals("DJI", StringComparison.OrdinalIgnoreCase));
                    if (firstDir.Contains("APPLE", StringComparison.OrdinalIgnoreCase))
                        return db.Profiles.FirstOrDefault(p => p.Manufacturer.Equals("Apple", StringComparison.OrdinalIgnoreCase));
                }
            }
            catch { }
        }
        return null;
    }

    /// <summary>
    /// Secure Pro Ingest: copies media with SHA-256 verification, detects camera profile, generates editing proxy if > threshold,
    /// and returns the matching Log-to-Rec.709 LUT ID.
    /// </summary>
    public static async Task<ProIngestResult> IngestMediaFileAsync(
        string sourcePath,
        string destinationMediaDir,
        string proxiesDir,
        CameraDatabase database,
        CameraProfile? profileOverride = null,
        CancellationToken ct = default)
    {
        if (!File.Exists(sourcePath))
            return new ProIngestResult(false, sourcePath, "", null, "", null, null, "Fichier source introuvable.");

        Directory.CreateDirectory(destinationMediaDir);
        string destPath = Path.Combine(destinationMediaDir, Path.GetFileName(sourcePath));
        string srcHash = await ComputeSha256Async(sourcePath, ct);

        if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destPath), StringComparison.OrdinalIgnoreCase))
        {
            string tmpPath = destPath + ".part";
            await using (var src = File.OpenRead(sourcePath))
            await using (var dst = File.Create(tmpPath))
            {
                await src.CopyToAsync(dst, ct);
            }
            string dstHash = await ComputeSha256Async(tmpPath, ct);
            if (!string.Equals(srcHash, dstHash, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(tmpPath); } catch { }
                return new ProIngestResult(false, sourcePath, destPath, null, srcHash, null, null, "Échec vérification intégrité SHA-256.");
            }
            File.Move(tmpPath, destPath, overwrite: true);
        }

        var profile = profileOverride ?? CameraProfileCatalog.MatchByVendorOrModel(database, null, sourcePath);
        var probe = await FfmpegBridge.ProbeMediaAsync(destPath, ct);
        string? proxyPath = null;
        int proxyThreshold = profile?.ProxyStrategy.RequireProxyAboveWidth ?? 3840;

        if (probe.Width >= proxyThreshold && FfmpegBridge.IsFfmpegAvailable)
        {
            proxyPath = await FfmpegBridge.GenerateProxyAsync(destPath, proxiesDir, 720, ct);
        }

        string? lutId = profile?.ColorScience.BuiltInLutId;
        string summary = profile != null
            ? $"Ingest SHA-256 OK ({profile.Manufacturer} {profile.ColorScience.LogProfile})" + (proxyPath != null ? " + Proxy 720p généré" : "")
            : $"Ingest SHA-256 vérifié ({srcHash[..10]}…)";

        return new ProIngestResult(true, sourcePath, destPath, proxyPath, srcHash, profile, lutId, summary);
    }

    public static async Task<string> ComputeSha256Async(string filePath, CancellationToken ct = default)
    {
        using var sha = SHA256.Create();
        await using var stream = File.OpenRead(filePath);
        byte[] hash = await sha.ComputeHashAsync(stream, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
