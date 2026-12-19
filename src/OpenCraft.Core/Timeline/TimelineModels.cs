using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Stickers;
using OpenCraft.Core.Text;

namespace OpenCraft.Core.Timeline;

public enum MediaKind
{
    Video,
    Image,
    Audio,
    ProceduralVideo,
    ProceduralImage
}

public enum TrackKind
{
    Video,
    Text,
    Audio,
    Adjustment
}

public enum PreviewQuality
{
    Quarter,
    Half,
    Full
}

public enum AspectRatioPreset
{
    Landscape16x9,
    Vertical9x16,
    Square1x1,
    Portrait4x5,
    Cinema21x9,
    Uhd4K,
    Classic4x3,
    Portrait3x4,
    Photo3x2,
    Photo2x3,
    Anamorphic239,
    Univisium2x1,
    Uhd4KVertical,
    Dci4K
}

public static class MediaFormats
{
    public static readonly string[] VideoExtensions =
        [".mp4", ".mov", ".mkv", ".webm", ".avi", ".m4v", ".wmv", ".mts", ".m2ts", ".flv", ".ts", ".gif", ".nraw", ".braw", ".r3d", ".mxf", ".crm", ".3gp", ".3g2", ".qt", ".mpg", ".mpeg", ".vob", ".ogv", ".dv", ".hevc", ".h264", ".h265", ".asf", ".f4v", ".rmvb"];

    public static readonly string[] ImageExtensions =
        [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tiff", ".tif", ".heic", ".heif", ".ico", ".nef", ".nrw", ".dng", ".arw", ".cr3", ".cr2", ".rw2", ".orf", ".gpr"];

    public static readonly string[] AudioExtensions =
        [".wav", ".mp3", ".aac", ".flac", ".ogg", ".m4a", ".aiff", ".aif", ".opus", ".wma"];

    public static bool TryExtractApplePhotosDerivativeUuid(string filePath, out string uuid)
    {
        uuid = string.Empty;
        if (string.IsNullOrWhiteSpace(filePath)) return false;

        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is not (".jpeg" or ".jpg" or ".heic" or ".png")) return false;

        string name = Path.GetFileNameWithoutExtension(filePath);
        if (name.Length < 36) return false;

        // Apple Photos derivative naming: <UUID>_1_105_c.jpeg, <UUID>_4_5005_c.jpeg, <UUID>_1_102_o.jpeg,
        // or any UUID-named JPEG/HEIC inside *.photoslibrary / com.apple.Photos
        string candidate = name[..36];
        if (!Guid.TryParseExact(candidate, "D", out _)) return false;

        bool hasDerivativeSuffix = name.Length > 37 && name[36] == '_';
        bool inPhotosPath = filePath.Contains(".photoslibrary", StringComparison.OrdinalIgnoreCase)
            || filePath.Contains("com.apple.Photos", StringComparison.OrdinalIgnoreCase)
            || filePath.Contains("PhotosFileProvider", StringComparison.OrdinalIgnoreCase);

        if (!hasDerivativeSuffix && !inPhotosPath) return false;

        uuid = candidate.ToUpperInvariant();
        return true;
    }

    public static MediaKind InferMediaKind(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return MediaKind.Video;
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (VideoExtensions.Contains(ext)) return MediaKind.Video;
        if (AudioExtensions.Contains(ext)) return MediaKind.Audio;

        // Sniff file magic bytes when the file exists so misnamed or extensionless macOS/iPhone videos
        // (MP4/QuickTime MOV/M4V/MKV/WebM/AVI) are NEVER misclassified as static photos.
        if (File.Exists(filePath) && TrySniffMagicBytesKind(filePath, out var sniffed))
            return sniffed;

        if (ImageExtensions.Contains(ext)) return MediaKind.Image;
        return MediaKind.Video;
    }

    public static bool TrySniffMagicBytesKind(string filePath, out MediaKind kind)
    {
        kind = MediaKind.Video;
        try
        {
            Span<byte> hdr = stackalloc byte[16];
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            int read = fs.Read(hdr);
            if (read < 12) return false;

            // ISO Base Media File Format (MP4, MOV, M4V, 3GP, HEIC/HEIF)
            if (hdr[4] == (byte)'f' && hdr[5] == (byte)'t' && hdr[6] == (byte)'y' && hdr[7] == (byte)'p')
            {
                string brand = System.Text.Encoding.ASCII.GetString(hdr.Slice(8, 4));
                if (brand is "heic" or "heix" or "hevc" or "mif1" or "msf1" or "avif")
                {
                    // Note: 'hevc' brand can be HEIF image sequence or video; trust .heic/.heif as image, others as video
                    string ext = Path.GetExtension(filePath).ToLowerInvariant();
                    kind = (brand == "hevc" && ext is not ".heic" and not ".heif") ? MediaKind.Video : MediaKind.Image;
                    return true;
                }
                if (brand is "M4A " or "M4B ")
                {
                    kind = MediaKind.Audio;
                    return true;
                }
                // qt  , mp41, mp42, isom, iso2, M4V , avc1, 3gp4, 3gp5, f4v , mmp4, etc.
                kind = MediaKind.Video;
                return true;
            }

            // QuickTime legacy header (wide / moov / mdat / free)
            if ((hdr[4] == (byte)'m' && hdr[5] == (byte)'o' && hdr[6] == (byte)'o' && hdr[7] == (byte)'v') ||
                (hdr[4] == (byte)'w' && hdr[5] == (byte)'i' && hdr[6] == (byte)'d' && hdr[7] == (byte)'e'))
            {
                kind = MediaKind.Video;
                return true;
            }

            // Matroska / WebM (EBML)
            if (hdr[0] == 0x1A && hdr[1] == 0x45 && hdr[2] == 0xDF && hdr[3] == 0xA3)
            {
                kind = MediaKind.Video;
                return true;
            }

            // RIFF container (AVI video, WAVE audio, WEBP image)
            if (hdr[0] == (byte)'R' && hdr[1] == (byte)'I' && hdr[2] == (byte)'F' && hdr[3] == (byte)'F')
            {
                string form = System.Text.Encoding.ASCII.GetString(hdr.Slice(8, 4));
                if (form == "AVI ") { kind = MediaKind.Video; return true; }
                if (form == "WAVE") { kind = MediaKind.Audio; return true; }
                if (form == "WEBP") { kind = MediaKind.Image; return true; }
            }

            // PNG / JPEG / BMP
            if (hdr[0] == 0x89 && hdr[1] == 0x50 && hdr[2] == 0x4E && hdr[3] == 0x47) { kind = MediaKind.Image; return true; }
            if (hdr[0] == 0xFF && hdr[1] == 0xD8 && hdr[2] == 0xFF) { kind = MediaKind.Image; return true; }
            if (hdr[0] == (byte)'B' && hdr[1] == (byte)'M') { kind = MediaKind.Image; return true; }

            // FLAC / OGG / MP3 ID3
            if (hdr[0] == (byte)'f' && hdr[1] == (byte)'L' && hdr[2] == (byte)'a' && hdr[3] == (byte)'C') { kind = MediaKind.Audio; return true; }
            if (hdr[0] == (byte)'I' && hdr[1] == (byte)'D' && hdr[2] == (byte)'3') { kind = MediaKind.Audio; return true; }
        }
        catch { }
        return false;
    }

    public static (int Width, int Height, string Label) GetResolution(AspectRatioPreset preset) => preset switch
    {
        AspectRatioPreset.Vertical9x16 => (1080, 1920, "9:16 Vertical"),
        AspectRatioPreset.Square1x1 => (1080, 1080, "1:1 Carré"),
        AspectRatioPreset.Portrait4x5 => (1080, 1350, "4:5 Portrait"),
        AspectRatioPreset.Cinema21x9 => (2560, 1080, "21:9 Cinéma"),
        AspectRatioPreset.Uhd4K => (3840, 2160, "4K UHD 16:9"),
        AspectRatioPreset.Classic4x3 => (1440, 1080, "4:3 Classique"),
        AspectRatioPreset.Portrait3x4 => (1080, 1440, "3:4 Portrait"),
        AspectRatioPreset.Photo3x2 => (1620, 1080, "3:2 Photo"),
        AspectRatioPreset.Photo2x3 => (1080, 1620, "2:3 Photo vertical"),
        AspectRatioPreset.Anamorphic239 => (2580, 1080, "2.39:1 Scope"),
        AspectRatioPreset.Univisium2x1 => (2160, 1080, "2:1 Univisium"),
        AspectRatioPreset.Uhd4KVertical => (2160, 3840, "4K Vertical 9:16"),
        AspectRatioPreset.Dci4K => (4096, 2160, "4K DCI 17:9"),
        _ => (1920, 1080, "16:9 Horizontal")
    };

    public static string GetRatioTag(AspectRatioPreset preset) => preset switch
    {
        AspectRatioPreset.Vertical9x16 => "9:16",
        AspectRatioPreset.Square1x1 => "1:1",
        AspectRatioPreset.Portrait4x5 => "4:5",
        AspectRatioPreset.Cinema21x9 => "21:9",
        AspectRatioPreset.Uhd4K => "4K",
        AspectRatioPreset.Classic4x3 => "4:3",
        AspectRatioPreset.Portrait3x4 => "3:4",
        AspectRatioPreset.Photo3x2 => "3:2",
        AspectRatioPreset.Photo2x3 => "2:3",
        AspectRatioPreset.Anamorphic239 => "2.39:1",
        AspectRatioPreset.Univisium2x1 => "2:1",
        AspectRatioPreset.Uhd4KVertical => "4K 9:16",
        AspectRatioPreset.Dci4K => "17:9",
        _ => "16:9"
    };
}

public enum BlendModeKind
{
    Normal,
    Multiply,
    Screen,
    Overlay,
    SoftLight,
    HardLight,
    ColorDodge,
    ColorBurn,
    Difference,
    Lighten,
    Darken,
    Hue,
    Saturation,
    Color,
    Luminosity
}

public sealed class MediaAsset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Media";
    public string? FilePath { get; set; }
    public string? ProxyFilePath { get; set; }
    public string? CameraProfileId { get; set; }
    public MediaKind Kind { get; set; } = MediaKind.ProceduralVideo;
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public double Fps { get; set; } = 30.0;
    public double DurationSeconds { get; set; } = 5.0;
    public bool HasAudio { get; set; }
    public string? ProceduralPreset { get; set; }
    public float[] AudioPeaks { get; set; } = [];

    public MediaAsset Clone() => new()
    {
        Id = Id,
        Name = Name,
        FilePath = FilePath,
        ProxyFilePath = ProxyFilePath,
        CameraProfileId = CameraProfileId,
        Kind = Kind,
        Width = Width,
        Height = Height,
        Fps = Fps,
        DurationSeconds = DurationSeconds,
        HasAudio = HasAudio,
        ProceduralPreset = ProceduralPreset,
        AudioPeaks = (float[])AudioPeaks.Clone()
    };
}

public enum SpeedRampPreset
{
    Constant,
    Montage,
    HeroMoment,
    BulletTime,
    FlashIn,
    FlashOut,
    JumpCut
}

public sealed class TimelineMarker
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public double TimeSeconds { get; set; }
    public string Label { get; set; } = "Marqueur";
    public string ColorHex { get; set; } = "#00D1E0";

    public TimelineMarker Clone() => new()
    {
        Id = Id,
        TimeSeconds = TimeSeconds,
        Label = Label,
        ColorHex = ColorHex
    };
}

public sealed class ClipTransform
{
    public float PositionX { get; set; }
    public float PositionY { get; set; }
    public float ScaleX { get; set; } = 1.0f;
    public float ScaleY { get; set; } = 1.0f;
    public float RotationDeg { get; set; }
    public float Opacity { get; set; } = 1.0f;
    public BlendModeKind BlendMode { get; set; } = BlendModeKind.Normal;

    public ClipTransform Clone() => new()
    {
        PositionX = PositionX,
        PositionY = PositionY,
        ScaleX = ScaleX,
        ScaleY = ScaleY,
        RotationDeg = RotationDeg,
        Opacity = Opacity,
        BlendMode = BlendMode
    };
}

public sealed class TimelineClip
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string AssetId { get; set; } = string.Empty;
    public string Name { get; set; } = "Clip";
    public string TrackId { get; set; } = string.Empty;
    public double StartSeconds { get; set; }
    public double SourceInSeconds { get; set; }
    public double DurationSeconds { get; set; } = 4.0;
    public double Speed { get; set; } = 1.0;
    public bool Reversed { get; set; }
    public bool IsFrozen { get; set; }
    public SpeedRampPreset SpeedRamp { get; set; } = SpeedRampPreset.Constant;
    public float Volume { get; set; } = 1.0f;
    public float AudioPan { get; set; }
    public double AudioFadeInSec { get; set; }
    public double AudioFadeOutSec { get; set; }
    public bool Muted { get; set; }
    public string ColorHex { get; set; } = "#2F6FED";

    public ClipTransform Transform { get; set; } = new();
    public MotionPreset MotionPreset { get; set; } = MotionPreset.None;
    public float MotionIntensity { get; set; } = 1.0f;
    public TextStyleSettings? TextStyle { get; set; }
    public StickerSettings? Sticker { get; set; }
    public ColorGradeSettings ColorGrade { get; set; } = new();
    public List<ClipFilterNode> Filters { get; set; } = [];
    public List<EffectNode> Effects { get; set; } = [];
    public ClipTransition TransitionIn { get; set; } = new();
    public ClipTransition TransitionOut { get; set; } = new();
    public Dictionary<string, KeyframeTrack> TransformKeyframes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public double EndSeconds => StartSeconds + DurationSeconds;

    public double EvaluateSourceTime(double localTime, double assetDuration)
    {
        if (IsFrozen) return Math.Max(0, SourceInSeconds);
        double dur = Math.Max(0.05, DurationSeconds);
        double u = Math.Clamp(localTime / dur, 0.0, 1.0);

        double warpedU = SpeedRamp switch
        {
            SpeedRampPreset.Montage => u < 0.25 ? u * 2.2 : u < 0.75 ? 0.55 + (u - 0.25) * 0.45 : 0.775 + (u - 0.75) * 0.9,
            SpeedRampPreset.HeroMoment => u < 0.35 ? u * 1.45 : u < 0.65 ? 0.5075 + (u - 0.35) * 0.35 : 0.6125 + (u - 0.65) * 1.1,
            SpeedRampPreset.BulletTime => 0.5 + 0.5 * Math.Pow(Math.Abs(2.0 * u - 1.0), 1.85) * Math.Sign(2.0 * u - 1.0),
            SpeedRampPreset.FlashIn => Math.Pow(u, 0.55),
            SpeedRampPreset.FlashOut => Math.Pow(u, 1.8),
            SpeedRampPreset.JumpCut => Math.Floor(u * 8.0) / 8.0 + (u * 8.0 - Math.Floor(u * 8.0)) * 0.6,
            _ => u
        };
        warpedU = Math.Clamp(warpedU, 0.0, 1.0);

        double span = dur * Math.Max(0.05, Speed);
        double offset = Reversed ? (1.0 - warpedU) * span : warpedU * span;
        double src = SourceInSeconds + offset;
        if (assetDuration > 0.05) src = Math.Clamp(src, 0, Math.Max(0, assetDuration - 0.01));
        return Math.Max(0, src);
    }

    public float GetEvaluatedTransformParam(string key, double localTimeSeconds, float fallback)
    {
        if (TransformKeyframes.TryGetValue(key, out var track) && track.Keyframes.Count > 0)
            return track.Evaluate(localTimeSeconds, fallback);
        return fallback;
    }

    public TimelineClip Clone() => new()
    {
        Id = Id,
        AssetId = AssetId,
        Name = Name,
        TrackId = TrackId,
        StartSeconds = StartSeconds,
        SourceInSeconds = SourceInSeconds,
        DurationSeconds = DurationSeconds,
        Speed = Speed,
        Reversed = Reversed,
        IsFrozen = IsFrozen,
        SpeedRamp = SpeedRamp,
        Volume = Volume,
        AudioPan = AudioPan,
        AudioFadeInSec = AudioFadeInSec,
        AudioFadeOutSec = AudioFadeOutSec,
        Muted = Muted,
        ColorHex = ColorHex,
        Transform = Transform.Clone(),
        MotionPreset = MotionPreset,
        MotionIntensity = MotionIntensity,
        TextStyle = TextStyle?.Clone(),
        Sticker = Sticker?.Clone(),
        ColorGrade = ColorGrade.Clone(),
        Filters = Filters.Select(f => f.Clone()).ToList(),
        Effects = Effects.Select(e => e.Clone()).ToList(),
        TransitionIn = TransitionIn.Clone(),
        TransitionOut = TransitionOut.Clone(),
        TransformKeyframes = TransformKeyframes.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.OrdinalIgnoreCase)
    };
}

public sealed class TimelineTrack
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "V1";
    public TrackKind Kind { get; set; } = TrackKind.Video;
    public bool Muted { get; set; }
    public bool Solo { get; set; }
    public bool Locked { get; set; }
    public bool Visible { get; set; } = true;
    public float Volume { get; set; } = 1.0f;
    public float Pan { get; set; }
    public List<TimelineClip> Clips { get; set; } = [];

    public TimelineTrack Clone() => new()
    {
        Id = Id,
        Name = Name,
        Kind = Kind,
        Muted = Muted,
        Solo = Solo,
        Locked = Locked,
        Visible = Visible,
        Volume = Volume,
        Pan = Pan,
        Clips = Clips.Select(c => c.Clone()).ToList()
    };
}

public sealed class TimelineModel
{
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public double Fps { get; set; } = 30.0;
    public AspectRatioPreset AspectRatio { get; set; } = AspectRatioPreset.Landscape16x9;
    public PreviewQuality PreviewQuality { get; set; } = PreviewQuality.Half;
    public double PlayheadSeconds { get; set; }
    public double? InPointSeconds { get; set; }
    public double? OutPointSeconds { get; set; }
    public string? SelectedClipId { get; set; }
    public float MasterVolume { get; set; } = 1.0f;
    public ColorGradeSettings MasterGrade { get; set; } = new();
    public List<TimelineMarker> Markers { get; set; } = [];
    public List<TimelineTrack> Tracks { get; set; } = [];

    public double TotalDurationSeconds
    {
        get
        {
            double max = 0.0;
            foreach (var t in Tracks)
            {
                foreach (var c in t.Clips)
                {
                    if (c.EndSeconds > max) max = c.EndSeconds;
                }
            }
            return Math.Max(max, 8.0);
        }
    }

    public TimelineClip? FindClip(string? clipId, out TimelineTrack? ownerTrack)
    {
        ownerTrack = null;
        if (string.IsNullOrWhiteSpace(clipId)) return null;
        foreach (var track in Tracks)
        {
            var clip = track.Clips.FirstOrDefault(c => c.Id == clipId);
            if (clip != null)
            {
                ownerTrack = track;
                return clip;
            }
        }
        return null;
    }

    public TimelineModel Clone() => new()
    {
        Width = Width,
        Height = Height,
        Fps = Fps,
        AspectRatio = AspectRatio,
        PreviewQuality = PreviewQuality,
        PlayheadSeconds = PlayheadSeconds,
        InPointSeconds = InPointSeconds,
        OutPointSeconds = OutPointSeconds,
        SelectedClipId = SelectedClipId,
        MasterVolume = MasterVolume,
        MasterGrade = MasterGrade.Clone(),
        Markers = Markers.Select(m => m.Clone()).ToList(),
        Tracks = Tracks.Select(t => t.Clone()).ToList()
    };
}
