using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace OpenCraft.Core.Audio;

public sealed class AudioBuffer
{
    public float[] Samples { get; }
    public int Channels { get; }
    public int SampleRate { get; }
    public int FrameCount => Channels > 0 ? Samples.Length / Channels : 0;
    public double DurationSeconds => SampleRate > 0 ? (double)FrameCount / SampleRate : 0.0;

    public AudioBuffer(float[] samples, int channels, int sampleRate)
    {
        Channels = Math.Clamp(channels, 1, 2);
        SampleRate = Math.Clamp(sampleRate, 8000, 192000);
        int aligned = (samples.Length / Channels) * Channels;
        Samples = aligned == samples.Length ? samples : samples[..aligned];
    }

    public static AudioBuffer CreateSilence(double seconds, int channels = 2, int sampleRate = 48000)
    {
        int frames = Math.Max(1, (int)Math.Round(Math.Clamp(seconds, 0.01, 600.0) * sampleRate));
        return new AudioBuffer(new float[frames * Math.Clamp(channels, 1, 2)], channels, sampleRate);
    }

    public AudioBuffer Clone() => new((float[])Samples.Clone(), Channels, SampleRate);

    public AudioBuffer ToStereo(int targetSampleRate = 48000)
    {
        float[] stereo;
        if (Channels == 2)
        {
            stereo = Samples;
        }
        else
        {
            stereo = new float[FrameCount * 2];
            for (int i = 0; i < FrameCount; i++)
            {
                float s = Samples[i];
                stereo[i * 2] = s;
                stereo[i * 2 + 1] = s;
            }
        }

        if (SampleRate == targetSampleRate)
            return new AudioBuffer(Channels == 2 ? (float[])stereo.Clone() : stereo, 2, targetSampleRate);

        double ratio = (double)SampleRate / targetSampleRate;
        int outFrames = Math.Max(1, (int)Math.Round(FrameCount / ratio));
        float[] resampled = new float[outFrames * 2];
        int srcFrames = FrameCount;

        for (int i = 0; i < outFrames; i++)
        {
            double srcPos = i * ratio;
            int idx0 = Math.Clamp((int)srcPos, 0, srcFrames - 1);
            int idx1 = Math.Clamp(idx0 + 1, 0, srcFrames - 1);
            float frac = (float)(srcPos - idx0);
            resampled[i * 2] = stereo[idx0 * 2] + (stereo[idx1 * 2] - stereo[idx0 * 2]) * frac;
            resampled[i * 2 + 1] = stereo[idx0 * 2 + 1] + (stereo[idx1 * 2 + 1] - stereo[idx0 * 2 + 1]) * frac;
        }

        return new AudioBuffer(resampled, 2, targetSampleRate);
    }
}

/// <summary>
/// Pure managed native WAV codec supporting PCM 16/24/32-bit and IEEE Float 32-bit (mono/stereo).
/// Zero external dependencies — works even when FFmpeg is absent.
/// </summary>
public static class WavCodec
{
    public static AudioBuffer ReadFile(string path)
    {
        using var fs = File.OpenRead(path);
        return Read(fs);
    }

    public static AudioBuffer Read(Stream stream)
    {
        using var br = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        if (stream.Length < 44) throw new InvalidDataException("Fichier WAV trop court.");

        string riff = Encoding.ASCII.GetString(br.ReadBytes(4));
        _ = br.ReadInt32();
        string wave = Encoding.ASCII.GetString(br.ReadBytes(4));
        if (riff != "RIFF" || wave != "WAVE")
            throw new InvalidDataException("En-tête RIFF/WAVE invalide.");

        ushort audioFormat = 1;
        ushort channels = 2;
        int sampleRate = 48000;
        ushort bitsPerSample = 16;
        byte[]? dataBytes = null;

        while (stream.Position + 8 <= stream.Length)
        {
            string chunkId = Encoding.ASCII.GetString(br.ReadBytes(4));
            int chunkSize = br.ReadInt32();
            if (chunkSize < 0 || stream.Position + chunkSize > stream.Length) break;

            if (chunkId == "fmt ")
            {
                long start = stream.Position;
                audioFormat = br.ReadUInt16();
                channels = br.ReadUInt16();
                sampleRate = br.ReadInt32();
                _ = br.ReadInt32(); // byteRate
                _ = br.ReadUInt16(); // blockAlign
                bitsPerSample = br.ReadUInt16();
                if (audioFormat == 0xFFFE && chunkSize >= 40) // WAVE_FORMAT_EXTENSIBLE
                {
                    stream.Position = start + 24;
                    ushort subFmt = br.ReadUInt16();
                    audioFormat = subFmt;
                }
                stream.Position = start + chunkSize;
            }
            else if (chunkId == "data")
            {
                dataBytes = br.ReadBytes(chunkSize);
            }
            else
            {
                stream.Position += chunkSize;
            }

            if ((chunkSize & 1) == 1 && stream.Position < stream.Length)
                stream.Position++;
        }

        if (dataBytes == null || channels == 0 || sampleRate <= 0)
            throw new InvalidDataException("Données PCM WAV introuvables.");

        int bytesPerSample = Math.Max(1, bitsPerSample / 8);
        int totalSamples = dataBytes.Length / bytesPerSample;
        int outCh = Math.Min((int)channels, 2);
        int frames = totalSamples / channels;
        float[] floats = new float[frames * outCh];

        for (int f = 0; f < frames; f++)
        {
            for (int c = 0; c < outCh; c++)
            {
                int byteOffset = (f * channels + c) * bytesPerSample;
                float val = (audioFormat, bitsPerSample) switch
                {
                    (3, 32) => BinaryPrimitives.ReadSingleLittleEndian(dataBytes.AsSpan(byteOffset, 4)),
                    (1, 16) => BinaryPrimitives.ReadInt16LittleEndian(dataBytes.AsSpan(byteOffset, 2)) / 32768f,
                    (1, 24) => ReadInt24(dataBytes, byteOffset) / 8388608f,
                    (1, 32) => BinaryPrimitives.ReadInt32LittleEndian(dataBytes.AsSpan(byteOffset, 4)) / 2147483648f,
                    (1, 8) => (dataBytes[byteOffset] - 128) / 128f,
                    _ => 0f
                };
                floats[f * outCh + c] = float.IsFinite(val) ? Math.Clamp(val, -1f, 1f) : 0f;
            }
        }

        return new AudioBuffer(floats, outCh, sampleRate);
    }

    private static int ReadInt24(byte[] data, int offset)
    {
        int v = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
        if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
        return v;
    }

    public static void WriteFilePcm16(string path, AudioBuffer buffer)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        using (var fs = File.Create(tmp))
            WritePcm16(fs, buffer);
        File.Move(tmp, path, overwrite: true);
    }

    public static void WritePcm16(Stream stream, AudioBuffer buffer)
    {
        int channels = buffer.Channels;
        int sampleRate = buffer.SampleRate;
        int dataSize = buffer.Samples.Length * 2;
        using var bw = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataSize);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((ushort)1); // PCM
        bw.Write((ushort)channels);
        bw.Write(sampleRate);
        bw.Write(sampleRate * channels * 2);
        bw.Write((ushort)(channels * 2));
        bw.Write((ushort)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataSize);

        // Chunked write to keep RAM flat on long exports
        byte[] chunk = new byte[16384];
        int idx = 0;
        var samples = buffer.Samples;
        while (idx < samples.Length)
        {
            int count = Math.Min(chunk.Length / 2, samples.Length - idx);
            for (int i = 0; i < count; i++)
            {
                float s = samples[idx + i];
                if (!float.IsFinite(s)) s = 0f;
                short pcm = (short)Math.Clamp(MathF.Round(s * 32767f), -32768f, 32767f);
                BinaryPrimitives.WriteInt16LittleEndian(chunk.AsSpan(i * 2, 2), pcm);
            }
            stream.Write(chunk, 0, count * 2);
            idx += count;
        }
    }
}

public enum AudioEffectKind
{
    Equalizer10Band,
    Compressor,
    Limiter,
    NoiseGate,
    Reverb,
    DelayEcho,
    Chorus,
    Distortion,
    StereoWidth,
    HighLowPass,
    NoiseReduction
}

public sealed class AudioEffectNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public AudioEffectKind Kind { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public Dictionary<string, float> Params { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public float GetParam(string key, float fallback = 0f) =>
        Params.TryGetValue(key, out float v) && float.IsFinite(v) ? v : fallback;

    public void ResetToDefault() => Params = CreateDefaultParams(Kind);

    public AudioEffectNode Clone() => new()
    {
        Id = Id,
        Kind = Kind,
        Name = Name,
        Enabled = Enabled,
        Params = new Dictionary<string, float>(Params, StringComparer.OrdinalIgnoreCase)
    };

    public static AudioEffectNode CreateDefault(AudioEffectKind kind, bool enabled = true) => new()
    {
        Kind = kind,
        Name = GetDisplayName(kind),
        Enabled = enabled,
        Params = CreateDefaultParams(kind)
    };

    public static string GetDisplayName(AudioEffectKind kind) => kind switch
    {
        AudioEffectKind.Equalizer10Band => "Égaliseur 10 Bandes",
        AudioEffectKind.Compressor => "Compresseur Dynamique",
        AudioEffectKind.Limiter => "Limiteur Master",
        AudioEffectKind.NoiseGate => "Noise Gate",
        AudioEffectKind.Reverb => "Réverbération Studio",
        AudioEffectKind.DelayEcho => "Écho / Delay Stéréo",
        AudioEffectKind.Chorus => "Chorus Large",
        AudioEffectKind.Distortion => "Saturation / Bitcrush",
        AudioEffectKind.StereoWidth => "Largeur Stéréo & Pan",
        AudioEffectKind.HighLowPass => "Filtre Passe-Haut / Bas",
        AudioEffectKind.NoiseReduction => "Réduction de Bruit",
        _ => kind.ToString()
    };

    public static Dictionary<string, float> CreateDefaultParams(AudioEffectKind kind) => kind switch
    {
        AudioEffectKind.Equalizer10Band => new(StringComparer.OrdinalIgnoreCase)
        {
            ["low"] = 0f, ["mid"] = 0f, ["high"] = 0f, ["presence"] = 0f
        },
        AudioEffectKind.Compressor => new(StringComparer.OrdinalIgnoreCase)
        {
            ["thresholdDb"] = -14f, ["ratio"] = 4f, ["makeupDb"] = 2f
        },
        AudioEffectKind.Limiter => new(StringComparer.OrdinalIgnoreCase)
        {
            ["ceilingDb"] = -0.5f, ["driveDb"] = 0f
        },
        AudioEffectKind.NoiseGate => new(StringComparer.OrdinalIgnoreCase)
        {
            ["thresholdDb"] = -42f
        },
        AudioEffectKind.Reverb => new(StringComparer.OrdinalIgnoreCase)
        {
            ["mix"] = 0.25f, ["room"] = 0.65f, ["damp"] = 0.45f
        },
        AudioEffectKind.DelayEcho => new(StringComparer.OrdinalIgnoreCase)
        {
            ["mix"] = 0.22f, ["timeMs"] = 260f, ["feedback"] = 0.35f
        },
        AudioEffectKind.Chorus => new(StringComparer.OrdinalIgnoreCase)
        {
            ["mix"] = 0.3f, ["rateHz"] = 1.4f, ["depthMs"] = 4.5f
        },
        AudioEffectKind.Distortion => new(StringComparer.OrdinalIgnoreCase)
        {
            ["drive"] = 0.35f, ["mix"] = 0.4f, ["bits"] = 16f
        },
        AudioEffectKind.StereoWidth => new(StringComparer.OrdinalIgnoreCase)
        {
            ["width"] = 1.0f, ["pan"] = 0f
        },
        AudioEffectKind.HighLowPass => new(StringComparer.OrdinalIgnoreCase)
        {
            ["hpHz"] = 60f, ["lpHz"] = 18000f
        },
        AudioEffectKind.NoiseReduction => new(StringComparer.OrdinalIgnoreCase)
        {
            ["strength"] = 0.45f
        },
        _ => new(StringComparer.OrdinalIgnoreCase)
    };
}

public sealed record AudioChainPreset(string Id, string Name, string Description, Func<List<AudioEffectNode>> Build);

/// <summary>
/// Pure managed DSP toolkit for Logi Pro Audio Editor & Composer.
/// </summary>
public static class AudioDsp
{
    public static IReadOnlyList<AudioChainPreset> ChainPresets { get; } =
    [
        new("clean_voice", "Voix Claire", "Passe-haut + EQ présence + Compresseur", () =>
        [
            Make(AudioEffectKind.HighLowPass, ("hpHz", 90f), ("lpHz", 16000f)),
            Make(AudioEffectKind.Equalizer10Band, ("low", -2f), ("mid", 1.5f), ("presence", 3.5f), ("high", 2f)),
            Make(AudioEffectKind.Compressor, ("thresholdDb", -16f), ("ratio", 3.5f), ("makeupDb", 3f)),
            Make(AudioEffectKind.Limiter, ("ceilingDb", -1f), ("driveDb", 1f))
        ]),
        new("podcast", "Podcast Pro", "Noise gate + voix chaude + limiteur -1dB", () =>
        [
            Make(AudioEffectKind.NoiseGate, ("thresholdDb", -40f)),
            Make(AudioEffectKind.HighLowPass, ("hpHz", 80f), ("lpHz", 15000f)),
            Make(AudioEffectKind.Equalizer10Band, ("low", 2.5f), ("mid", -1f), ("presence", 3f), ("high", 1.5f)),
            Make(AudioEffectKind.Compressor, ("thresholdDb", -18f), ("ratio", 4.5f), ("makeupDb", 4f)),
            Make(AudioEffectKind.Limiter, ("ceilingDb", -1f), ("driveDb", 2f))
        ]),
        new("radio", "Radio FM", "Compression forte + brillance broadcast", () =>
        [
            Make(AudioEffectKind.HighLowPass, ("hpHz", 110f), ("lpHz", 13000f)),
            Make(AudioEffectKind.Equalizer10Band, ("low", 3f), ("mid", 2f), ("presence", 4f), ("high", 3f)),
            Make(AudioEffectKind.Compressor, ("thresholdDb", -20f), ("ratio", 6f), ("makeupDb", 6f)),
            Make(AudioEffectKind.Limiter, ("ceilingDb", -0.3f), ("driveDb", 3f))
        ]),
        new("telephone", "Téléphone", "Bande 300–3400 Hz + légère saturation", () =>
        [
            Make(AudioEffectKind.HighLowPass, ("hpHz", 320f), ("lpHz", 3300f)),
            Make(AudioEffectKind.Distortion, ("drive", 0.35f), ("mix", 0.35f), ("bits", 10f))
        ]),
        new("cathedral", "Cathédrale", "Grande réverbération cinématique", () =>
        [
            Make(AudioEffectKind.Reverb, ("mix", 0.55f), ("room", 0.92f), ("damp", 0.25f)),
            Make(AudioEffectKind.StereoWidth, ("width", 1.45f), ("pan", 0f))
        ]),
        new("stadium", "Stade Live", "Écho ample + réverbération arène", () =>
        [
            Make(AudioEffectKind.DelayEcho, ("mix", 0.35f), ("timeMs", 310f), ("feedback", 0.45f)),
            Make(AudioEffectKind.Reverb, ("mix", 0.42f), ("room", 0.85f), ("damp", 0.35f))
        ]),
        new("robot", "Robot / Synth", "Chorus rapide + bitcrush métallique", () =>
        [
            Make(AudioEffectKind.Chorus, ("mix", 0.65f), ("rateHz", 7.5f), ("depthMs", 7f)),
            Make(AudioEffectKind.Distortion, ("drive", 0.5f), ("mix", 0.55f), ("bits", 7f))
        ]),
        new("deep_bass", "Basse Profonde", "Boost sub/graves + limiteur punchy", () =>
        [
            Make(AudioEffectKind.Equalizer10Band, ("low", 6.5f), ("mid", -1.5f), ("presence", 0.5f), ("high", 0f)),
            Make(AudioEffectKind.Compressor, ("thresholdDb", -14f), ("ratio", 4f), ("makeupDb", 2.5f)),
            Make(AudioEffectKind.Limiter, ("ceilingDb", -0.5f), ("driveDb", 2f))
        ]),
        new("lofi", "Lo-Fi Vinyle", "Filtre chaud + bitcrush doux + chorus", () =>
        [
            Make(AudioEffectKind.HighLowPass, ("hpHz", 120f), ("lpHz", 5500f)),
            Make(AudioEffectKind.Chorus, ("mix", 0.28f), ("rateHz", 0.9f), ("depthMs", 5f)),
            Make(AudioEffectKind.Distortion, ("drive", 0.22f), ("mix", 0.3f), ("bits", 11f))
        ]),
        new("mastering", "Mastering Final", "Équilibre tonal + largeur + limiteur -0.5dB", () =>
        [
            Make(AudioEffectKind.HighLowPass, ("hpHz", 32f), ("lpHz", 19500f)),
            Make(AudioEffectKind.Equalizer10Band, ("low", 1.2f), ("mid", -0.5f), ("presence", 1.0f), ("high", 1.5f)),
            Make(AudioEffectKind.StereoWidth, ("width", 1.15f), ("pan", 0f)),
            Make(AudioEffectKind.Compressor, ("thresholdDb", -12f), ("ratio", 2.5f), ("makeupDb", 2f)),
            Make(AudioEffectKind.Limiter, ("ceilingDb", -0.5f), ("driveDb", 1.5f))
        ])
    ];

    private static AudioEffectNode Make(AudioEffectKind kind, params (string Key, float Val)[] p)
    {
        var node = AudioEffectNode.CreateDefault(kind, enabled: true);
        foreach (var (k, v) in p) node.Params[k] = v;
        return node;
    }

    public static AudioBuffer ApplyChain(AudioBuffer source, IEnumerable<AudioEffectNode> chain)
    {
        var buf = source.ToStereo(source.SampleRate);
        foreach (var fx in chain)
        {
            if (!fx.Enabled) continue;
            ApplyEffectInPlace(buf, fx);
        }
        Sanitize(buf.Samples);
        return buf;
    }

    public static void ApplyEffectInPlace(AudioBuffer buf, AudioEffectNode fx)
    {
        switch (fx.Kind)
        {
            case AudioEffectKind.HighLowPass:
                ApplyHighPass(buf, fx.GetParam("hpHz", 60f));
                ApplyLowPass(buf, fx.GetParam("lpHz", 18000f));
                break;
            case AudioEffectKind.Equalizer10Band:
                ApplyBiquadShelfOrPeak(buf, 110f, fx.GetParam("low", 0f), 0.7f, BiquadMode.LowShelf);
                ApplyBiquadShelfOrPeak(buf, 750f, fx.GetParam("mid", 0f), 1.0f, BiquadMode.Peaking);
                ApplyBiquadShelfOrPeak(buf, 3200f, fx.GetParam("presence", 0f), 1.1f, BiquadMode.Peaking);
                ApplyBiquadShelfOrPeak(buf, 9500f, fx.GetParam("high", 0f), 0.7f, BiquadMode.HighShelf);
                break;
            case AudioEffectKind.NoiseGate:
                ApplyNoiseGate(buf, fx.GetParam("thresholdDb", -42f));
                break;
            case AudioEffectKind.NoiseReduction:
                ApplySpectralNoiseReduction(buf, fx.GetParam("strength", 0.45f));
                break;
            case AudioEffectKind.Compressor:
                ApplyCompressor(buf, fx.GetParam("thresholdDb", -14f), fx.GetParam("ratio", 4f), fx.GetParam("makeupDb", 2f));
                break;
            case AudioEffectKind.Limiter:
                ApplyLimiter(buf, fx.GetParam("ceilingDb", -0.5f), fx.GetParam("driveDb", 0f));
                break;
            case AudioEffectKind.Reverb:
                ApplyFreeverb(buf, fx.GetParam("mix", 0.25f), fx.GetParam("room", 0.65f), fx.GetParam("damp", 0.45f));
                break;
            case AudioEffectKind.DelayEcho:
                ApplyDelay(buf, fx.GetParam("mix", 0.22f), fx.GetParam("timeMs", 260f), fx.GetParam("feedback", 0.35f));
                break;
            case AudioEffectKind.Chorus:
                ApplyChorus(buf, fx.GetParam("mix", 0.3f), fx.GetParam("rateHz", 1.4f), fx.GetParam("depthMs", 4.5f));
                break;
            case AudioEffectKind.Distortion:
                ApplyDistortion(buf, fx.GetParam("drive", 0.35f), fx.GetParam("mix", 0.4f), fx.GetParam("bits", 16f));
                break;
            case AudioEffectKind.StereoWidth:
                ApplyStereoWidth(buf, fx.GetParam("width", 1f), fx.GetParam("pan", 0f));
                break;
        }
    }

    public static void ApplyGainDb(AudioBuffer buf, float gainDb)
    {
        float g = MathF.Pow(10f, Math.Clamp(gainDb, -48f, 36f) / 20f);
        var s = buf.Samples;
        for (int i = 0; i < s.Length; i++) s[i] *= g;
    }

    public static void NormalizePeak(AudioBuffer buf, float targetDb = -0.5f)
    {
        float peak = 0f;
        foreach (float v in buf.Samples)
        {
            float a = MathF.Abs(v);
            if (a > peak) peak = a;
        }
        if (peak < 1e-6f) return;
        float targetLin = MathF.Pow(10f, Math.Clamp(targetDb, -24f, 0f) / 20f);
        float scale = targetLin / peak;
        var s = buf.Samples;
        for (int i = 0; i < s.Length; i++) s[i] *= scale;
    }

    public static void ApplyFade(AudioBuffer buf, double fadeInSec, double fadeOutSec)
    {
        int frames = buf.FrameCount;
        int ch = buf.Channels;
        int inFrames = Math.Clamp((int)(fadeInSec * buf.SampleRate), 0, frames);
        int outFrames = Math.Clamp((int)(fadeOutSec * buf.SampleRate), 0, frames);
        var s = buf.Samples;
        for (int f = 0; f < inFrames; f++)
        {
            float t = (float)f / Math.Max(1, inFrames);
            float g = t * t * (3f - 2f * t);
            for (int c = 0; c < ch; c++) s[f * ch + c] *= g;
        }
        for (int f = 0; f < outFrames; f++)
        {
            int idx = frames - 1 - f;
            float t = (float)f / Math.Max(1, outFrames);
            float g = t * t * (3f - 2f * t);
            for (int c = 0; c < ch; c++) s[idx * ch + c] *= g;
        }
    }

    public static AudioBuffer Trim(AudioBuffer buf, double startSec, double endSec)
    {
        int f0 = Math.Clamp((int)(startSec * buf.SampleRate), 0, Math.Max(0, buf.FrameCount - 1));
        int f1 = Math.Clamp((int)(endSec * buf.SampleRate), f0 + 1, buf.FrameCount);
        int ch = buf.Channels;
        float[] slice = new float[(f1 - f0) * ch];
        Array.Copy(buf.Samples, f0 * ch, slice, 0, slice.Length);
        return new AudioBuffer(slice, ch, buf.SampleRate);
    }

    public static AudioBuffer CutRange(AudioBuffer buf, double startSec, double endSec)
    {
        int f0 = Math.Clamp((int)(startSec * buf.SampleRate), 0, buf.FrameCount);
        int f1 = Math.Clamp((int)(endSec * buf.SampleRate), f0, buf.FrameCount);
        int keep = buf.FrameCount - (f1 - f0);
        if (keep <= 0) return AudioBuffer.CreateSilence(0.1, buf.Channels, buf.SampleRate);
        int ch = buf.Channels;
        float[] outS = new float[keep * ch];
        Array.Copy(buf.Samples, 0, outS, 0, f0 * ch);
        Array.Copy(buf.Samples, f1 * ch, outS, f0 * ch, (buf.FrameCount - f1) * ch);
        return new AudioBuffer(outS, ch, buf.SampleRate);
    }

    public static void SilenceRange(AudioBuffer buf, double startSec, double endSec)
    {
        int f0 = Math.Clamp((int)(startSec * buf.SampleRate), 0, buf.FrameCount);
        int f1 = Math.Clamp((int)(endSec * buf.SampleRate), f0, buf.FrameCount);
        Array.Clear(buf.Samples, f0 * buf.Channels, (f1 - f0) * buf.Channels);
    }

    public static AudioBuffer Reverse(AudioBuffer buf)
    {
        int frames = buf.FrameCount;
        int ch = buf.Channels;
        float[] outS = new float[buf.Samples.Length];
        for (int f = 0; f < frames; f++)
        {
            int dst = frames - 1 - f;
            for (int c = 0; c < ch; c++)
                outS[dst * ch + c] = buf.Samples[f * ch + c];
        }
        return new AudioBuffer(outS, ch, buf.SampleRate);
    }

    public static AudioBuffer ResampleSpeed(AudioBuffer buf, double speedFactor)
    {
        double spd = Math.Clamp(speedFactor, 0.25, 4.0);
        int outFrames = Math.Max(1, (int)Math.Round(buf.FrameCount / spd));
        int ch = buf.Channels;
        float[] outS = new float[outFrames * ch];
        for (int i = 0; i < outFrames; i++)
        {
            double pos = i * spd;
            int i0 = Math.Clamp((int)pos, 0, buf.FrameCount - 1);
            int i1 = Math.Clamp(i0 + 1, 0, buf.FrameCount - 1);
            float frac = (float)(pos - i0);
            for (int c = 0; c < ch; c++)
                outS[i * ch + c] = buf.Samples[i0 * ch + c] + (buf.Samples[i1 * ch + c] - buf.Samples[i0 * ch + c]) * frac;
        }
        return new AudioBuffer(outS, ch, buf.SampleRate);
    }

    /// <summary>WSOLA pitch-preserving time stretch (speed 0.5..2.0).</summary>
    public static AudioBuffer TimeStretchWsola(AudioBuffer buf, double tempoFactor)
    {
        double tempo = Math.Clamp(tempoFactor, 0.5, 2.0);
        if (Math.Abs(tempo - 1.0) < 0.01 || buf.FrameCount < 2048) return buf.Clone();
        int ch = buf.Channels;
        int win = Math.Clamp(buf.SampleRate / 25, 512, 2048); // ~40ms
        int hopOut = win / 2;
        int outFrames = Math.Max(win, (int)Math.Round(buf.FrameCount / tempo));
        float[] outS = new float[outFrames * ch];
        float[] norm = new float[outFrames];

        int search = Math.Min(hopOut / 2, 256);
        int prevSrc = 0;

        for (int outPos = 0; outPos + win <= outFrames; outPos += hopOut)
        {
            int nominalSrc = Math.Clamp((int)Math.Round(outPos * tempo), 0, Math.Max(0, buf.FrameCount - win));
            int bestSrc = nominalSrc;
            if (outPos > 0)
            {
                int refPos = Math.Clamp(prevSrc + hopOut, 0, Math.Max(0, buf.FrameCount - win));
                double bestCorr = double.NegativeInfinity;
                int lo = Math.Max(0, nominalSrc - search);
                int hi = Math.Min(Math.Max(0, buf.FrameCount - win), nominalSrc + search);
                for (int cand = lo; cand <= hi; cand += 4)
                {
                    double corr = 0;
                    for (int k = 0; k < hopOut; k += 4)
                        corr += buf.Samples[(cand + k) * ch] * buf.Samples[(refPos + k) * ch];
                    if (corr > bestCorr) { bestCorr = corr; bestSrc = cand; }
                }
            }

            for (int k = 0; k < win; k++)
            {
                float w = 0.5f * (1f - MathF.Cos(2f * MathF.PI * k / (win - 1)));
                int dst = outPos + k;
                int src = bestSrc + k;
                norm[dst] += w;
                for (int c = 0; c < ch; c++)
                    outS[dst * ch + c] += buf.Samples[src * ch + c] * w;
            }
            prevSrc = bestSrc;
        }

        for (int f = 0; f < outFrames; f++)
        {
            if (norm[f] > 1e-4f)
            {
                float inv = 1f / norm[f];
                for (int c = 0; c < ch; c++) outS[f * ch + c] *= inv;
            }
        }
        return new AudioBuffer(outS, ch, buf.SampleRate);
    }

    private enum BiquadMode { LowShelf, HighShelf, Peaking, LowPass, HighPass }

    public static void ApplyHighPass(AudioBuffer buf, float hz)
    {
        if (hz <= 20f) return;
        ApplyBiquadShelfOrPeak(buf, Math.Clamp(hz, 20f, buf.SampleRate * 0.45f), 0f, 0.707f, BiquadMode.HighPass);
    }

    public static void ApplyLowPass(AudioBuffer buf, float hz)
    {
        if (hz >= buf.SampleRate * 0.44f) return;
        ApplyBiquadShelfOrPeak(buf, Math.Clamp(hz, 80f, buf.SampleRate * 0.45f), 0f, 0.707f, BiquadMode.LowPass);
    }

    private static void ApplyBiquadShelfOrPeak(AudioBuffer buf, float freqHz, float gainDb, float q, BiquadMode mode)
    {
        if (mode is BiquadMode.LowShelf or BiquadMode.HighShelf or BiquadMode.Peaking && MathF.Abs(gainDb) < 0.05f)
            return;

        double w0 = 2.0 * Math.PI * Math.Clamp(freqHz, 20.0, buf.SampleRate * 0.45) / buf.SampleRate;
        double cosw = Math.Cos(w0);
        double sinw = Math.Sin(w0);
        double alpha = sinw / (2.0 * Math.Max(0.1, q));
        double a = Math.Pow(10.0, Math.Clamp(gainDb, -24f, 24f) / 40.0);
        double sqrtA2Alpha = 2.0 * Math.Sqrt(a) * alpha;

        double b0, b1, b2, a0, a1, a2;
        switch (mode)
        {
            case BiquadMode.LowShelf:
                b0 = a * ((a + 1) - (a - 1) * cosw + sqrtA2Alpha);
                b1 = 2 * a * ((a - 1) - (a + 1) * cosw);
                b2 = a * ((a + 1) - (a - 1) * cosw - sqrtA2Alpha);
                a0 = (a + 1) + (a - 1) * cosw + sqrtA2Alpha;
                a1 = -2 * ((a - 1) + (a + 1) * cosw);
                a2 = (a + 1) + (a - 1) * cosw - sqrtA2Alpha;
                break;
            case BiquadMode.HighShelf:
                b0 = a * ((a + 1) + (a - 1) * cosw + sqrtA2Alpha);
                b1 = -2 * a * ((a - 1) + (a + 1) * cosw);
                b2 = a * ((a + 1) + (a - 1) * cosw - sqrtA2Alpha);
                a0 = (a + 1) - (a - 1) * cosw + sqrtA2Alpha;
                a1 = 2 * ((a - 1) - (a + 1) * cosw);
                a2 = (a + 1) - (a - 1) * cosw - sqrtA2Alpha;
                break;
            case BiquadMode.Peaking:
                b0 = 1 + alpha * a;
                b1 = -2 * cosw;
                b2 = 1 - alpha * a;
                a0 = 1 + alpha / a;
                a1 = -2 * cosw;
                a2 = 1 - alpha / a;
                break;
            case BiquadMode.LowPass:
                b0 = (1 - cosw) / 2; b1 = 1 - cosw; b2 = (1 - cosw) / 2;
                a0 = 1 + alpha; a1 = -2 * cosw; a2 = 1 - alpha;
                break;
            default: // HighPass
                b0 = (1 + cosw) / 2; b1 = -(1 + cosw); b2 = (1 + cosw) / 2;
                a0 = 1 + alpha; a1 = -2 * cosw; a2 = 1 - alpha;
                break;
        }

        double nb0 = b0 / a0, nb1 = b1 / a0, nb2 = b2 / a0, na1 = a1 / a0, na2 = a2 / a0;
        int ch = buf.Channels;
        int frames = buf.FrameCount;
        var s = buf.Samples;
        for (int c = 0; c < ch; c++)
        {
            double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
            for (int f = 0; f < frames; f++)
            {
                int idx = f * ch + c;
                double x0 = s[idx];
                double y0 = nb0 * x0 + nb1 * x1 + nb2 * x2 - na1 * y1 - na2 * y2;
                x2 = x1; x1 = x0; y2 = y1; y1 = y0;
                s[idx] = (float)y0;
            }
        }
    }

    public static void ApplyCompressor(AudioBuffer buf, float thresholdDb, float ratio, float makeupDb)
    {
        float thresh = MathF.Pow(10f, Math.Clamp(thresholdDb, -48f, -1f) / 20f);
        float r = Math.Clamp(ratio, 1f, 20f);
        float makeup = MathF.Pow(10f, Math.Clamp(makeupDb, -12f, 24f) / 20f);
        float env = 0f;
        float att = MathF.Exp(-1f / (0.006f * buf.SampleRate));
        float rel = MathF.Exp(-1f / (0.08f * buf.SampleRate));
        int ch = buf.Channels;
        int frames = buf.FrameCount;
        var s = buf.Samples;

        for (int f = 0; f < frames; f++)
        {
            float peak = 0f;
            for (int c = 0; c < ch; c++) peak = MathF.Max(peak, MathF.Abs(s[f * ch + c]));
            env = peak > env ? att * env + (1f - att) * peak : rel * env + (1f - rel) * peak;
            float gain = 1f;
            if (env > thresh)
            {
                float overDb = 20f * MathF.Log10(env / thresh);
                float reducedDb = overDb / r;
                gain = MathF.Pow(10f, (reducedDb - overDb) / 20f);
            }
            float totalGain = gain * makeup;
            for (int c = 0; c < ch; c++) s[f * ch + c] *= totalGain;
        }
    }

    public static void ApplyLimiter(AudioBuffer buf, float ceilingDb, float driveDb)
    {
        float ceiling = MathF.Pow(10f, Math.Clamp(ceilingDb, -12f, 0f) / 20f);
        float drive = MathF.Pow(10f, Math.Clamp(driveDb, 0f, 18f) / 20f);
        float gain = 1f;
        float rel = MathF.Exp(-1f / (0.04f * buf.SampleRate));
        int ch = buf.Channels;
        var s = buf.Samples;

        for (int f = 0; f < buf.FrameCount; f++)
        {
            float peak = 0f;
            for (int c = 0; c < ch; c++)
            {
                float v = s[f * ch + c] * drive;
                s[f * ch + c] = v;
                peak = MathF.Max(peak, MathF.Abs(v));
            }
            float targetGain = peak > ceiling ? ceiling / peak : 1f;
            gain = targetGain < gain ? targetGain : rel * gain + (1f - rel) * targetGain;
            for (int c = 0; c < ch; c++)
                s[f * ch + c] = Math.Clamp(s[f * ch + c] * gain, -ceiling, ceiling);
        }
    }

    public static void ApplyNoiseGate(AudioBuffer buf, float thresholdDb)
    {
        float thresh = MathF.Pow(10f, Math.Clamp(thresholdDb, -72f, -6f) / 20f);
        float env = 0f, gate = 0f;
        float att = MathF.Exp(-1f / (0.005f * buf.SampleRate));
        float rel = MathF.Exp(-1f / (0.06f * buf.SampleRate));
        int ch = buf.Channels;
        var s = buf.Samples;

        for (int f = 0; f < buf.FrameCount; f++)
        {
            float peak = 0f;
            for (int c = 0; c < ch; c++) peak = MathF.Max(peak, MathF.Abs(s[f * ch + c]));
            env = peak > env ? att * env + (1f - att) * peak : rel * env + (1f - rel) * peak;
            float target = env >= thresh ? 1f : 0f;
            gate += (target - gate) * 0.015f;
            for (int c = 0; c < ch; c++) s[f * ch + c] *= gate;
        }
    }

    public static void ApplySpectralNoiseReduction(AudioBuffer buf, float strength)
    {
        float amt = Math.Clamp(strength, 0f, 1f);
        if (amt < 0.01f) return;
        // Soft downward expander on quiet frames + gentle high-frequency hiss attenuation
        ApplyNoiseGate(buf, -54f + amt * 18f);
        ApplyLowPass(buf, 18000f - amt * 4500f);
    }

    public static void ApplyFreeverb(AudioBuffer buf, float mix, float room, float damp)
    {
        float wet = Math.Clamp(mix, 0f, 1f);
        if (wet < 0.01f) return;
        float fb = Math.Clamp(0.55f + room * 0.36f, 0.4f, 0.94f);
        float d1 = Math.Clamp(damp * 0.55f, 0.05f, 0.7f);
        float d2 = 1f - d1;
        float srScale = buf.SampleRate / 44100f;
        int[] combLens = [1116, 1188, 1277, 1356];
        float[][] combsL = combLens.Select(l => new float[Math.Max(64, (int)(l * srScale))]).ToArray();
        float[][] combsR = combLens.Select(l => new float[Math.Max(64, (int)((l + 23) * srScale))]).ToArray();
        int[] idxL = new int[4], idxR = new int[4];
        float[] filtL = new float[4], filtR = new float[4];
        int frames = buf.FrameCount;
        var s = buf.Samples;
        int ch = buf.Channels;

        for (int f = 0; f < frames; f++)
        {
            float inL = s[f * ch];
            float inR = ch > 1 ? s[f * ch + 1] : inL;
            float mono = (inL + inR) * 0.25f;
            float outL = 0f, outR = 0f;

            for (int k = 0; k < 4; k++)
            {
                float yL = combsL[k][idxL[k]];
                filtL[k] = yL * d2 + filtL[k] * d1;
                combsL[k][idxL[k]] = mono + filtL[k] * fb;
                if (++idxL[k] >= combsL[k].Length) idxL[k] = 0;
                outL += yL;

                float yR = combsR[k][idxR[k]];
                filtR[k] = yR * d2 + filtR[k] * d1;
                combsR[k][idxR[k]] = mono + filtR[k] * fb;
                if (++idxR[k] >= combsR[k].Length) idxR[k] = 0;
                outR += yR;
            }

            s[f * ch] = inL * (1f - wet * 0.5f) + outL * wet * 0.45f;
            if (ch > 1) s[f * ch + 1] = inR * (1f - wet * 0.5f) + outR * wet * 0.45f;
        }
    }

    public static void ApplyDelay(AudioBuffer buf, float mix, float timeMs, float feedback)
    {
        float wet = Math.Clamp(mix, 0f, 1f);
        if (wet < 0.01f) return;
        int delayFrames = Math.Clamp((int)(timeMs * 0.001f * buf.SampleRate), 64, buf.SampleRate * 2);
        float fb = Math.Clamp(feedback, 0f, 0.85f);
        float[] dL = new float[delayFrames];
        float[] dR = new float[delayFrames];
        int pos = 0;
        int ch = buf.Channels;
        var s = buf.Samples;

        for (int f = 0; f < buf.FrameCount; f++)
        {
            float inL = s[f * ch];
            float inR = ch > 1 ? s[f * ch + 1] : inL;
            float tapL = dL[pos];
            float tapR = dR[pos];
            dL[pos] = inL + tapR * fb; // ping-pong stereo
            dR[pos] = inR + tapL * fb;
            if (++pos >= delayFrames) pos = 0;
            s[f * ch] = inL + tapL * wet;
            if (ch > 1) s[f * ch + 1] = inR + tapR * wet;
        }
    }

    public static void ApplyChorus(AudioBuffer buf, float mix, float rateHz, float depthMs)
    {
        float wet = Math.Clamp(mix, 0f, 1f);
        if (wet < 0.01f) return;
        int maxDelay = Math.Clamp((int)((depthMs * 2.5f + 12f) * 0.001f * buf.SampleRate), 128, 4096);
        float[] ringL = new float[maxDelay];
        float[] ringR = new float[maxDelay];
        int writePos = 0;
        int ch = buf.Channels;
        var s = buf.Samples;
        float depthSamp = depthMs * 0.001f * buf.SampleRate;
        float baseSamp = Math.Min(maxDelay * 0.45f, depthSamp + 0.008f * buf.SampleRate);
        double phaseStep = 2.0 * Math.PI * Math.Clamp(rateHz, 0.1f, 12f) / buf.SampleRate;

        for (int f = 0; f < buf.FrameCount; f++)
        {
            float inL = s[f * ch];
            float inR = ch > 1 ? s[f * ch + 1] : inL;
            ringL[writePos] = inL;
            ringR[writePos] = inR;

            float modL = baseSamp + MathF.Sin((float)(f * phaseStep)) * depthSamp;
            float modR = baseSamp + MathF.Cos((float)(f * phaseStep)) * depthSamp;
            int rL = (writePos - (int)modL + maxDelay) % maxDelay;
            int rR = (writePos - (int)modR + maxDelay) % maxDelay;

            s[f * ch] = inL * (1f - wet * 0.5f) + ringL[rL] * wet;
            if (ch > 1) s[f * ch + 1] = inR * (1f - wet * 0.5f) + ringR[rR] * wet;
            if (++writePos >= maxDelay) writePos = 0;
        }
    }

    public static void ApplyDistortion(AudioBuffer buf, float drive, float mix, float bits)
    {
        float wet = Math.Clamp(mix, 0f, 1f);
        if (wet < 0.01f) return;
        float pre = 1f + Math.Clamp(drive, 0f, 1f) * 14f;
        float steps = MathF.Pow(2f, Math.Clamp(bits, 3f, 16f) - 1f);
        var s = buf.Samples;
        for (int i = 0; i < s.Length; i++)
        {
            float dry = s[i];
            float sat = MathF.Tanh(dry * pre);
            if (bits < 15.5f) sat = MathF.Round(sat * steps) / steps;
            s[i] = dry * (1f - wet) + sat * wet;
        }
    }

    public static void ApplyStereoWidth(AudioBuffer buf, float width, float pan)
    {
        if (buf.Channels < 2) return;
        float w = Math.Clamp(width, 0f, 2f);
        float p = Math.Clamp(pan, -1f, 1f);
        float gainL = p > 0 ? 1f - p : 1f;
        float gainR = p < 0 ? 1f + p : 1f;
        var s = buf.Samples;
        for (int f = 0; f < buf.FrameCount; f++)
        {
            float l = s[f * 2];
            float r = s[f * 2 + 1];
            float mid = (l + r) * 0.5f;
            float side = (l - r) * 0.5f * w;
            s[f * 2] = (mid + side) * gainL;
            s[f * 2 + 1] = (mid - side) * gainR;
        }
    }

    public static (float Min, float Max)[] ExtractWaveformPeaks(AudioBuffer buf, int buckets)
    {
        int count = Math.Clamp(buckets, 16, 4096);
        var res = new (float Min, float Max)[count];
        int frames = buf.FrameCount;
        if (frames == 0) return res;
        int ch = buf.Channels;
        var s = buf.Samples;

        for (int b = 0; b < count; b++)
        {
            int f0 = (int)((long)b * frames / count);
            int f1 = Math.Max(f0 + 1, (int)((long)(b + 1) * frames / count));
            int step = Math.Max(1, (f1 - f0) / 64);
            float mn = 0f, mx = 0f;
            for (int f = f0; f < f1 && f < frames; f += step)
            {
                float v = ch == 2 ? (s[f * 2] + s[f * 2 + 1]) * 0.5f : s[f];
                if (v < mn) mn = v;
                if (v > mx) mx = v;
            }
            res[b] = (mn, mx);
        }
        return res;
    }

    /// <summary>Computes normalized 0..1 spectrum magnitudes (radix-2 FFT) from stereo/mono samples.</summary>
    public static float[] ComputeSpectrumBins(ReadOnlySpan<float> samples, int channels, int fftSize = 512, int barCount = 32)
    {
        int n = 1;
        while (n * 2 <= fftSize) n *= 2;
        var data = new Complex[n];
        int frames = Math.Min(n, samples.Length / Math.Max(1, channels));
        for (int i = 0; i < frames; i++)
        {
            float v = channels == 2 ? (samples[i * 2] + samples[i * 2 + 1]) * 0.5f : samples[i];
            float win = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (n - 1)));
            data[i] = new Complex(v * win, 0);
        }

        FftInPlace(data);

        float[] bars = new float[barCount];
        int half = n / 2;
        for (int b = 0; b < barCount; b++)
        {
            int lo = Math.Clamp((int)Math.Pow(half, (double)b / barCount), 1, half - 1);
            int hi = Math.Clamp((int)Math.Pow(half, (double)(b + 1) / barCount), lo + 1, half);
            double sum = 0;
            for (int k = lo; k < hi; k++) sum += data[k].Magnitude;
            double avg = sum / Math.Max(1, hi - lo);
            double db = 20.0 * Math.Log10(avg / (n * 0.25) + 1e-6);
            bars[b] = (float)Math.Clamp((db + 64.0) / 64.0, 0.0, 1.0);
        }
        return bars;
    }

    public static double MeasureDominantFrequencyHz(AudioBuffer buf, int fftSize = 4096)
    {
        int n = 1;
        while (n * 2 <= fftSize) n *= 2;
        var data = new Complex[n];
        int frames = Math.Min(n, buf.FrameCount);
        for (int i = 0; i < frames; i++)
        {
            float v = buf.Channels == 2 ? (buf.Samples[i * 2] + buf.Samples[i * 2 + 1]) * 0.5f : buf.Samples[i];
            float win = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (n - 1)));
            data[i] = new Complex(v * win, 0);
        }
        FftInPlace(data);
        int bestBin = 1;
        double bestMag = -1;
        for (int k = 1; k < n / 2; k++)
        {
            double m = data[k].Magnitude;
            if (m > bestMag) { bestMag = m; bestBin = k; }
        }
        return (double)bestBin * buf.SampleRate / n;
    }

    public static double MeasureLoudnessLufsApprox(AudioBuffer buf)
    {
        if (buf.Samples.Length == 0) return -70.0;
        double sumSq = 0;
        foreach (float v in buf.Samples) sumSq += v * v;
        double rms = Math.Sqrt(sumSq / buf.Samples.Length);
        return Math.Clamp(20.0 * Math.Log10(rms + 1e-7) - 0.691, -70.0, 0.0);
    }

    private static void FftInPlace(Complex[] x)
    {
        int n = x.Length;
        int j = 0;
        for (int i = 1; i < n; i++)
        {
            int bit = n >> 1;
            while ((j & bit) != 0) { j ^= bit; bit >>= 1; }
            j ^= bit;
            if (i < j) (x[i], x[j]) = (x[j], x[i]);
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2.0 * Math.PI / len;
            var wLen = new Complex(Math.Cos(ang), Math.Sin(ang));
            for (int i = 0; i < n; i += len)
            {
                var w = Complex.One;
                for (int k = 0; k < len / 2; k++)
                {
                    var u = x[i + k];
                    var v = x[i + k + len / 2] * w;
                    x[i + k] = u + v;
                    x[i + k + len / 2] = u - v;
                    w *= wLen;
                }
            }
        }
    }

    private static void Sanitize(float[] samples)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            if (!float.IsFinite(samples[i])) samples[i] = 0f;
            else if (samples[i] > 1.5f) samples[i] = 1.5f;
            else if (samples[i] < -1.5f) samples[i] = -1.5f;
        }
    }
}
