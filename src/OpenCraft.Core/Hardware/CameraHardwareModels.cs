using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenCraft.Core.Hardware;

public sealed record CameraDatabase
{
    public required string SchemaVersion { get; init; }
    public required List<CameraProfile> Profiles { get; init; }
}

public sealed record CameraProfile
{
    public required string Id { get; init; }
    public required string Manufacturer { get; init; }
    public required string UsbVendorId { get; init; }
    public required List<string> Models { get; init; }
    public required string ConnectionProtocol { get; init; }
    public required string SdkDriver { get; init; }
    public required MediaCapabilities Media { get; init; }
    public required ColorScienceConfig ColorScience { get; init; }
    public required ProxyStrategyConfig ProxyStrategy { get; init; }
}

public sealed record MediaCapabilities
{
    public required List<string> PhotoRawExtensions { get; init; }
    public required List<string> VideoRawExtensions { get; init; }
    public required List<string> SupportedCodecs { get; init; }
    public required string MaxResolution { get; init; }
    public required int MaxFramerate { get; init; }
}

public sealed record ColorScienceConfig
{
    public required string LogProfile { get; init; }
    public required string DefaultColorSpace { get; init; }
    public required string TargetColorSpace { get; init; }
    public required string DefaultLutFile { get; init; }
    public required string BuiltInLutId { get; init; }
    public required List<int> BaseIso { get; init; }
}

public sealed record ProxyStrategyConfig
{
    public required int RequireProxyAboveWidth { get; init; }
    public required string ProxyCodec { get; init; }
    public required string ProxyResolution { get; init; }
    public required string HardwareAcceleration { get; init; }
}

[JsonSerializable(typeof(CameraDatabase))]
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true)]
public partial class CameraJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Manages professional camera hardware profiles (Nikon, Leica, Samsung, Sony, Canon, Blackmagic, DJI, GoPro, Apple)
/// stored as editable JSON in Presets/HardwareProfiles/camera-profiles.json.
/// </summary>
public static class CameraProfileCatalog
{
    public const string FileName = "camera-profiles.json";

    public static CameraDatabase CreateDefaultDatabase() => new()
    {
        SchemaVersion = "2.0.0",
        Profiles =
        [
            new CameraProfile
            {
                Id = "nikon-z8-z9",
                Manufacturer = "Nikon",
                UsbVendorId = "0x04B0",
                Models = ["NIKON Z 8", "NIKON Z 9", "NIKON Z 6_3", "NIKON Z f", "NIKON Z 7_2"],
                ConnectionProtocol = "PTP_MTP",
                SdkDriver = "NikonMAID_WPD",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".NEF", ".NRW"],
                    VideoRawExtensions = [".NRAW", ".MOV", ".MP4"],
                    SupportedCodecs = ["N-RAW 12-bit", "ProRes RAW HQ", "ProRes 422 HQ", "H.265 10-bit"],
                    MaxResolution = "8256x4644",
                    MaxFramerate = 120
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "N-Log",
                    DefaultColorSpace = "Rec.2020",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "nikon_nlog_rec709.cube",
                    BuiltInLutId = "builtin:nikon_nlog_rec709",
                    BaseIso = [800, 4000]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "dnxhr_lb",
                    ProxyResolution = "1920x1080",
                    HardwareAcceleration = "NVENC_VIDEOTOOLBOX"
                }
            },
            new CameraProfile
            {
                Id = "leica-sl-q-m",
                Manufacturer = "Leica",
                UsbVendorId = "0x1A4A",
                Models = ["LEICA SL3", "LEICA SL2-S", "LEICA Q3", "LEICA M11", "LEICA D-LUX 8"],
                ConnectionProtocol = "PTP_IP_USB",
                SdkDriver = "LeicaWPD_LibGPhoto2",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".DNG"],
                    VideoRawExtensions = [".MOV", ".MP4"],
                    SupportedCodecs = ["ProRes 422 HQ", "H.265 10-bit All-I", "DNG 14-bit"],
                    MaxResolution = "8192x4320",
                    MaxFramerate = 60
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "L-Log",
                    DefaultColorSpace = "Rec.2020",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "leica_llog_rec709.cube",
                    BuiltInLutId = "builtin:leica_llog_rec709",
                    BaseIso = [400, 3200]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "prores_proxy",
                    ProxyResolution = "1920x1080",
                    HardwareAcceleration = "NVENC_VIDEOTOOLBOX"
                }
            },
            new CameraProfile
            {
                Id = "samsung-galaxy-pro",
                Manufacturer = "Samsung",
                UsbVendorId = "0x04E8",
                Models = ["SM-S928B", "SM-S938B", "Galaxy S24 Ultra", "Galaxy S25 Ultra", "Galaxy Z Fold6"],
                ConnectionProtocol = "MTP_ANDROID",
                SdkDriver = "WindowsPortableDevices_MTP",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".DNG"],
                    VideoRawExtensions = [".MP4", ".MOV"],
                    SupportedCodecs = ["HEVC 10-bit HDR10+", "Samsung Log", "APV (Advanced Pro Video)"],
                    MaxResolution = "7680x4320",
                    MaxFramerate = 120
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "Samsung_Log_HLG",
                    DefaultColorSpace = "Rec.2100_HLG",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "samsung_log_rec709.cube",
                    BuiltInLutId = "builtin:samsung_log_rec709",
                    BaseIso = [50, 800]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "h264_nvenc",
                    ProxyResolution = "1280x720",
                    HardwareAcceleration = "NVENC_QSV"
                }
            },
            new CameraProfile
            {
                Id = "sony-fx-alpha",
                Manufacturer = "Sony",
                UsbVendorId = "0x054C",
                Models = ["ILME-FX3", "ILME-FX6", "ILCE-7SM3", "ILCE-7M4", "ILCE-1", "ZV-E1"],
                ConnectionProtocol = "PTP_MTP",
                SdkDriver = "SonyWPD_M4ROOT",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".ARW"],
                    VideoRawExtensions = [".MP4", ".MXF", ".MOV"],
                    SupportedCodecs = ["XAVC S-I 10-bit 4:2:2", "XAVC HS", "ProRes RAW"],
                    MaxResolution = "7680x4320",
                    MaxFramerate = 120
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "S-Log3 / S-Gamut3.Cine",
                    DefaultColorSpace = "S-Gamut3.Cine",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "sony_slog3_rec709.cube",
                    BuiltInLutId = "builtin:sony_slog3_rec709",
                    BaseIso = [800, 12800]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "dnxhr_lb",
                    ProxyResolution = "1920x1080",
                    HardwareAcceleration = "NVENC_VIDEOTOOLBOX"
                }
            },
            new CameraProfile
            {
                Id = "canon-eos-r-cinema",
                Manufacturer = "Canon",
                UsbVendorId = "0x04A9",
                Models = ["Canon EOS R5", "Canon EOS R5 C", "Canon EOS R5 Mark II", "Canon EOS C70", "Canon EOS C80"],
                ConnectionProtocol = "PTP_MTP",
                SdkDriver = "CanonWPD_EDSDK",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".CR3", ".CR2"],
                    VideoRawExtensions = [".CRM", ".MP4", ".MXF"],
                    SupportedCodecs = ["Cinema RAW Light 12-bit", "XF-AVC 10-bit", "H.265 4:2:2"],
                    MaxResolution = "8192x4320",
                    MaxFramerate = 120
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "Canon Log 3",
                    DefaultColorSpace = "Cinema Gamut",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "canon_clog3_rec709.cube",
                    BuiltInLutId = "builtin:canon_clog3_rec709",
                    BaseIso = [800, 3200]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "dnxhr_lb",
                    ProxyResolution = "1920x1080",
                    HardwareAcceleration = "NVENC_VIDEOTOOLBOX"
                }
            },
            new CameraProfile
            {
                Id = "blackmagic-cinema",
                Manufacturer = "Blackmagic Design",
                UsbVendorId = "0x1EDB",
                Models = ["BMPCC 6K Pro", "Blackmagic Cinema Camera 6K", "PYXIS 6K", "URSA Cine 12K"],
                ConnectionProtocol = "USB_MASS_STORAGE_REST",
                SdkDriver = "BlackmagicCameraControl",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".DNG"],
                    VideoRawExtensions = [".BRAW", ".MOV"],
                    SupportedCodecs = ["Blackmagic RAW 12-bit", "ProRes 422 HQ"],
                    MaxResolution = "12288x6480",
                    MaxFramerate = 120
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "Blackmagic Film Gen 5",
                    DefaultColorSpace = "Blackmagic Wide Gamut",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "arri_logc3_rec709.cube",
                    BuiltInLutId = "builtin:arri_logc3_rec709",
                    BaseIso = [400, 3200]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "prores_proxy",
                    ProxyResolution = "1920x1080",
                    HardwareAcceleration = "NVENC_VIDEOTOOLBOX"
                }
            },
            new CameraProfile
            {
                Id = "dji-cinema-drone",
                Manufacturer = "DJI",
                UsbVendorId = "0x2CA3",
                Models = ["Mavic 3 Pro Cine", "Osmo Pocket 3", "Osmo Action 5 Pro", "Ronin 4D", "Air 3S"],
                ConnectionProtocol = "MTP_MASS_STORAGE",
                SdkDriver = "DJI_MassStorage",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".DNG"],
                    VideoRawExtensions = [".MP4", ".MOV"],
                    SupportedCodecs = ["ProRes 422 HQ", "H.265 10-bit D-Log M"],
                    MaxResolution = "5120x2700",
                    MaxFramerate = 120
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "D-Log M",
                    DefaultColorSpace = "Rec.2020",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "dji_dlogm_rec709.cube",
                    BuiltInLutId = "builtin:dji_dlogm_rec709",
                    BaseIso = [100, 400]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "h264_nvenc",
                    ProxyResolution = "1280x720",
                    HardwareAcceleration = "NVENC_QSV"
                }
            },
            new CameraProfile
            {
                Id = "gopro-hero-pro",
                Manufacturer = "GoPro",
                UsbVendorId = "0x2672",
                Models = ["HERO12 Black", "HERO13 Black"],
                ConnectionProtocol = "MTP_USB_ETHERNET",
                SdkDriver = "GoProOpenAPI_MTP",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".GPR", ".DNG"],
                    VideoRawExtensions = [".MP4"],
                    SupportedCodecs = ["HEVC 10-bit GP-Log"],
                    MaxResolution = "5312x2988",
                    MaxFramerate = 240
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "GP-Log",
                    DefaultColorSpace = "Rec.709_Wide",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "dji_dlogm_rec709.cube",
                    BuiltInLutId = "builtin:dji_dlogm_rec709",
                    BaseIso = [100, 400]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "h264_nvenc",
                    ProxyResolution = "1280x720",
                    HardwareAcceleration = "NVENC_QSV"
                }
            },
            new CameraProfile
            {
                Id = "apple-iphone-pro",
                Manufacturer = "Apple",
                UsbVendorId = "0x05AC",
                Models = ["iPhone 15 Pro", "iPhone 15 Pro Max", "iPhone 16 Pro", "iPhone 16 Pro Max"],
                ConnectionProtocol = "PTP_USB_C",
                SdkDriver = "ApplePTP_WPD",
                Media = new MediaCapabilities
                {
                    PhotoRawExtensions = [".DNG"],
                    VideoRawExtensions = [".MOV", ".MP4"],
                    SupportedCodecs = ["Apple ProRes 422 HQ Log", "HEVC 10-bit Dolby Vision"],
                    MaxResolution = "3840x2160",
                    MaxFramerate = 120
                },
                ColorScience = new ColorScienceConfig
                {
                    LogProfile = "Apple Log",
                    DefaultColorSpace = "Rec.2020",
                    TargetColorSpace = "Rec.709",
                    DefaultLutFile = "apple_log_rec709.cube",
                    BuiltInLutId = "builtin:apple_log_rec709",
                    BaseIso = [55, 800]
                },
                ProxyStrategy = new ProxyStrategyConfig
                {
                    RequireProxyAboveWidth = 3840,
                    ProxyCodec = "prores_proxy",
                    ProxyResolution = "1920x1080",
                    HardwareAcceleration = "VIDEOTOOLBOX_NVENC"
                }
            }
        ]
    };

    public static string EnsureProfileFile(string hardwareProfilesDir)
    {
        Directory.CreateDirectory(hardwareProfilesDir);
        string path = Path.Combine(hardwareProfilesDir, FileName);
        if (!File.Exists(path))
        {
            string json = JsonSerializer.Serialize(CreateDefaultDatabase(), CameraJsonContext.Default.CameraDatabase);
            File.WriteAllText(path, json);
        }
        return path;
    }

    public static CameraDatabase LoadOrDefault(string hardwareProfilesDir)
    {
        try
        {
            string path = EnsureProfileFile(hardwareProfilesDir);
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize(json, CameraJsonContext.Default.CameraDatabase)
                   ?? CreateDefaultDatabase();
        }
        catch
        {
            return CreateDefaultDatabase();
        }
    }

    public static CameraProfile? MatchByVendorOrModel(CameraDatabase db, string? vendorIdHex, string? modelOrPath)
    {
        if (!string.IsNullOrWhiteSpace(vendorIdHex))
        {
            var byVid = db.Profiles.FirstOrDefault(p =>
                p.UsbVendorId.Equals(vendorIdHex, StringComparison.OrdinalIgnoreCase));
            if (byVid != null) return byVid;
        }
        if (!string.IsNullOrWhiteSpace(modelOrPath))
        {
            var byModel = db.Profiles.FirstOrDefault(p =>
                p.Models.Any(m => modelOrPath.Contains(m, StringComparison.OrdinalIgnoreCase)) ||
                modelOrPath.Contains(p.Manufacturer, StringComparison.OrdinalIgnoreCase));
            if (byModel != null) return byModel;

            string ext = Path.GetExtension(modelOrPath);
            if (!string.IsNullOrEmpty(ext))
            {
                return db.Profiles.FirstOrDefault(p =>
                    p.Media.PhotoRawExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase) ||
                    p.Media.VideoRawExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase));
            }
        }
        return null;
    }
}
