namespace OpenCraft.Core.Time;

/// <summary>
/// Presets for standard broadcast and cinema frame rates.
/// </summary>
public readonly record struct FrameRate(int Numerator, int Denominator)
{
    public static readonly FrameRate Fps23_976 = new(24000, 1001);
    public static readonly FrameRate Fps24 = new(24, 1);
    public static readonly FrameRate Fps25 = new(25, 1);
    public static readonly FrameRate Fps29_97 = new(30000, 1001);
    public static readonly FrameRate Fps30 = new(30, 1);
    public static readonly FrameRate Fps50 = new(50, 1);
    public static readonly FrameRate Fps60 = new(60, 1);

    public double Value => Denominator == 0 ? 30.0 : (double)Numerator / Denominator;

    public static FrameRate FromDouble(double fps)
    {
        if (Math.Abs(fps - 23.976) < 0.02) return Fps23_976;
        if (Math.Abs(fps - 24.0) < 0.02) return Fps24;
        if (Math.Abs(fps - 25.0) < 0.02) return Fps25;
        if (Math.Abs(fps - 29.97) < 0.02) return Fps29_97;
        if (Math.Abs(fps - 30.0) < 0.02) return Fps30;
        if (Math.Abs(fps - 50.0) < 0.02) return Fps50;
        if (Math.Abs(fps - 60.0) < 0.02) return Fps60;
        int rounded = Math.Max(1, (int)Math.Round(fps * 1000.0));
        return new FrameRate(rounded, 1000);
    }
}

/// <summary>
/// Deterministic rational time representation in ticks per rate.
/// </summary>
public readonly record struct RationalTime(long Value, int Rate) : IComparable<RationalTime>
{
    public static RationalTime Zero(int rate = 600) => new(0, Math.Max(1, rate));

    public double ToSeconds() => Rate <= 0 ? 0.0 : (double)Value / Rate;

    public static RationalTime FromSeconds(double seconds, int rate = 600)
    {
        int safeRate = Math.Max(1, rate);
        return new RationalTime((long)Math.Round(seconds * safeRate), safeRate);
    }

    public long ToFrameIndex(FrameRate fps)
    {
        if (Value <= 0) return 0;
        return (long)Math.Floor(ToSeconds() * fps.Value + 1e-6);
    }

    public static RationalTime FromFrameIndex(long frameIndex, FrameRate fps, int rate = 600)
    {
        double seconds = frameIndex / fps.Value;
        return FromSeconds(seconds, rate);
    }

    public string ToTimecode(FrameRate fps)
    {
        long totalFrames = Math.Max(0, ToFrameIndex(fps));
        int nominalFps = Math.Max(1, (int)Math.Round(fps.Value));
        long ff = totalFrames % nominalFps;
        long totalSeconds = totalFrames / nominalFps;
        long ss = totalSeconds % 60;
        long mm = (totalSeconds / 60) % 60;
        long hh = totalSeconds / 3600;
        return $"{hh:D2}:{mm:D2}:{ss:D2}:{ff:D2}";
    }

    public static string FormatSecondsAsTimecode(double seconds, double fpsValue)
    {
        var fps = FrameRate.FromDouble(fpsValue);
        return FromSeconds(Math.Max(0, seconds)).ToTimecode(fps);
    }

    public static double ParseTimecodeToSeconds(string? timecode, double fpsValue)
    {
        if (string.IsNullOrWhiteSpace(timecode)) return 0.0;
        string[] parts = timecode.Trim().Replace(';', ':').Split(':');
        if (parts.Length < 4) return 0.0;
        int hh = int.TryParse(parts[0], out var h) ? h : 0;
        int mm = int.TryParse(parts[1], out var m) ? m : 0;
        int ss = int.TryParse(parts[2], out var s) ? s : 0;
        int ff = int.TryParse(parts[3], out var f) ? f : 0;
        double fps = Math.Max(1.0, fpsValue);
        return hh * 3600.0 + mm * 60.0 + ss + ff / fps;
    }

    public RationalTime Rescale(int targetRate)
    {
        if (targetRate <= 0 || targetRate == Rate) return this;
        return FromSeconds(ToSeconds(), targetRate);
    }

    public static RationalTime operator +(RationalTime a, RationalTime b)
    {
        if (a.Rate == b.Rate) return new RationalTime(a.Value + b.Value, a.Rate);
        int commonRate = Math.Max(a.Rate, b.Rate);
        return FromSeconds(a.ToSeconds() + b.ToSeconds(), commonRate);
    }

    public static RationalTime operator -(RationalTime a, RationalTime b)
    {
        if (a.Rate == b.Rate) return new RationalTime(a.Value - b.Value, a.Rate);
        int commonRate = Math.Max(a.Rate, b.Rate);
        return FromSeconds(a.ToSeconds() - b.ToSeconds(), commonRate);
    }

    public int CompareTo(RationalTime other) => ToSeconds().CompareTo(other.ToSeconds());
}
