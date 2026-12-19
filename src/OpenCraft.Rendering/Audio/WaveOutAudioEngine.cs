using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using OpenCraft.Core.Audio;

namespace OpenCraft.Rendering.Audio;

/// <summary>
/// Cross-platform audio output sink interface (real Windows waveOut PCM, macOS fallback, or deterministic test sink).
/// </summary>
public interface IAudioOutput : IDisposable
{
    int SampleRate { get; }
    bool IsRunning { get; }
    void Start(Func<float[], int, int> fillStereoBlock);
    void Stop();
}

/// <summary>Deterministic silent sink for unit tests and headless environments.</summary>
public sealed class NullAudioOutput : IAudioOutput
{
    public int SampleRate { get; }
    public bool IsRunning { get; private set; }
    public NullAudioOutput(int sampleRate = 48000) => SampleRate = sampleRate;
    public void Start(Func<float[], int, int> fillStereoBlock) => IsRunning = true;
    public void Stop() => IsRunning = false;
    public void Dispose() => Stop();
}

/// <summary>
/// Real-time 48 kHz stereo 16-bit PCM output using native Windows winmm.dll waveOut
/// (zero NuGet dependencies, 4 × 25 ms ring buffers on a dedicated thread, clean instant stop/dispose).
/// </summary>
public sealed class WaveOutAudioOutput : IAudioOutput
{
    public int SampleRate { get; }
    public bool IsRunning => _running;

    private volatile bool _running;
    private Thread? _thread;
    private Func<float[], int, int>? _callback;

    public WaveOutAudioOutput(int sampleRate = 48000) => SampleRate = sampleRate;

    public void Start(Func<float[], int, int> fillStereoBlock)
    {
        Stop();
        _callback = fillStereoBlock;
        _running = true;
        _thread = new Thread(PumpLoop)
        {
            IsBackground = true,
            Name = "LogiPro.WaveOut",
            Priority = ThreadPriority.AboveNormal
        };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        try { _thread?.Join(400); } catch { }
        _thread = null;
    }

    private void PumpLoop()
    {
        if (OperatingSystem.IsWindows())
            PumpWindowsWaveOut();
        else
            PumpHeadlessFallback();
    }

    [SupportedOSPlatform("windows")]
    private void PumpWindowsWaveOut()
    {
        const int bufferCount = 4;
        const int framesPerBuffer = 1024; // ~21.3 ms at 48 kHz
        const int channels = 2;
        const int byteLen = framesPerBuffer * channels * 2;

        var fmt = new WinMmWave.WAVEFORMATEX
        {
            wFormatTag = 1, // PCM
            nChannels = channels,
            nSamplesPerSec = (uint)SampleRate,
            wBitsPerSample = 16,
            nBlockAlign = channels * 2,
            nAvgBytesPerSec = (uint)(SampleRate * channels * 2),
            cbSize = 0
        };

        uint res = WinMmWave.waveOutOpen(out nint hWaveOut, 0xFFFFFFFF, ref fmt, 0, 0, 0);
        if (res != 0 || hWaveOut == 0)
        {
            PumpHeadlessFallback();
            return;
        }

        var pcmBuffers = new byte[bufferCount][];
        var pinned = new GCHandle[bufferCount];
        var hdrPtrs = new nint[bufferCount];
        float[] floatBlock = new float[framesPerBuffer * channels];
        int hdrSize = Marshal.SizeOf<WinMmWave.WAVEHDR>();

        try
        {
            for (int i = 0; i < bufferCount; i++)
            {
                pcmBuffers[i] = new byte[byteLen];
                pinned[i] = GCHandle.Alloc(pcmBuffers[i], GCHandleType.Pinned);
                hdrPtrs[i] = Marshal.AllocHGlobal(hdrSize);
                var hdr = new WinMmWave.WAVEHDR
                {
                    lpData = pinned[i].AddrOfPinnedObject(),
                    dwBufferLength = (uint)byteLen,
                    dwFlags = 0
                };
                Marshal.StructureToPtr(hdr, hdrPtrs[i], false);
                WinMmWave.waveOutPrepareHeader(hWaveOut, hdrPtrs[i], (uint)hdrSize);
            }

            // Prime all buffers
            for (int i = 0; i < bufferCount && _running; i++)
            {
                FillAndWrite(hWaveOut, hdrPtrs[i], pcmBuffers[i], floatBlock, framesPerBuffer, hdrSize);
            }

            while (_running)
            {
                bool anyFed = false;
                for (int i = 0; i < bufferCount && _running; i++)
                {
                    var hdr = Marshal.PtrToStructure<WinMmWave.WAVEHDR>(hdrPtrs[i]);
                    if ((hdr.dwFlags & WinMmWave.WHDR_DONE) != 0)
                    {
                        FillAndWrite(hWaveOut, hdrPtrs[i], pcmBuffers[i], floatBlock, framesPerBuffer, hdrSize);
                        anyFed = true;
                    }
                }
                if (!anyFed) Thread.Sleep(5);
            }
        }
        finally
        {
            try { WinMmWave.waveOutReset(hWaveOut); } catch { }
            for (int i = 0; i < bufferCount; i++)
            {
                if (hdrPtrs[i] != 0)
                {
                    try { WinMmWave.waveOutUnprepareHeader(hWaveOut, hdrPtrs[i], (uint)hdrSize); } catch { }
                    Marshal.FreeHGlobal(hdrPtrs[i]);
                }
                if (pinned[i].IsAllocated) pinned[i].Free();
            }
            try { WinMmWave.waveOutClose(hWaveOut); } catch { }
        }
    }

    [SupportedOSPlatform("windows")]
    private void FillAndWrite(nint hWaveOut, nint hdrPtr, byte[] pcmBytes, float[] floatBlock, int frames, int hdrSize)
    {
        Array.Clear(floatBlock, 0, floatBlock.Length);
        _callback?.Invoke(floatBlock, frames);
        for (int i = 0; i < floatBlock.Length; i++)
        {
            float s = floatBlock[i];
            if (!float.IsFinite(s)) s = 0f;
            short pcm = (short)Math.Clamp(MathF.Round(s * 32767f), -32768f, 32767f);
            BinaryPrimitives.WriteInt16LittleEndian(pcmBytes.AsSpan(i * 2, 2), pcm);
        }
        WinMmWave.waveOutWrite(hWaveOut, hdrPtr, (uint)hdrSize);
    }

    private void PumpHeadlessFallback()
    {
        float[] block = new float[1024 * 2];
        while (_running)
        {
            Array.Clear(block, 0, block.Length);
            _callback?.Invoke(block, 1024);
            Thread.Sleep(21);
        }
    }

    public void Dispose() => Stop();

    private static class WinMmWave
    {
        public const uint WHDR_DONE = 0x00000001;

        [StructLayout(LayoutKind.Sequential)]
        public struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WAVEHDR
        {
            public nint lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public nint dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public nint lpNext;
            public nint reserved;
        }

        [DllImport("winmm.dll")] public static extern uint waveOutOpen(out nint hWaveOut, uint uDeviceID, ref WAVEFORMATEX lpFormat, nint dwCallback, nint dwInstance, uint fdwOpen);
        [DllImport("winmm.dll")] public static extern uint waveOutPrepareHeader(nint hWaveOut, nint lpWaveOutHdr, uint uSize);
        [DllImport("winmm.dll")] public static extern uint waveOutWrite(nint hWaveOut, nint lpWaveOutHdr, uint uSize);
        [DllImport("winmm.dll")] public static extern uint waveOutUnprepareHeader(nint hWaveOut, nint lpWaveOutHdr, uint uSize);
        [DllImport("winmm.dll")] public static extern uint waveOutReset(nint hWaveOut);
        [DllImport("winmm.dll")] public static extern uint waveOutClose(nint hWaveOut);
    }
}

/// <summary>
/// Real-time 48-voice polyphonic audio playback engine for Logi Pro:
/// plays live Cube triggers (<25 ms), sample-accurate BPM step sequencer, metronome, AND Audio Editor waveform playback.
/// Automatically stops threads when hidden/idle to keep CPU at 0%.
/// </summary>
public sealed class RealtimeAudioEngine : IDisposable
{
    private const int MaxVoices = 48;
    private readonly IAudioOutput _output;
    private readonly object _lock = new();
    private readonly List<ActiveVoice> _voices = new(MaxVoices);
    private readonly Dictionary<string, AudioBuffer> _cubeBufferCache = new(StringComparer.OrdinalIgnoreCase);

    // Waveform editor playback state
    private AudioBuffer? _editorBuffer;
    private int _editorFramePos;
    private bool _editorPlaying;
    private bool _editorLoop;

    // Composer sequencer playback state
    private ComposerProject? _composer;
    private bool _sequencerPlaying;
    private bool _metronomeEnabled;
    private int _currentStep;
    private int _samplesUntilNextStep;
    private readonly AudioBuffer _clickAccent;
    private readonly AudioBuffer _clickSoft;

    // Live metering snapshot
    public float LeftPeak { get; private set; }
    public float RightPeak { get; private set; }
    public float[] SpectrumBars { get; private set; } = new float[32];
    public double EditorPlayheadSeconds => _editorBuffer != null ? (double)_editorFramePos / _editorBuffer.SampleRate : 0.0;
    public int CurrentSequencerStep => _currentStep;
    public bool IsPlaying => _editorPlaying || _sequencerPlaying;
    public int SampleRate => _output.SampleRate;

    public event Action<int>? SequencerStepChanged;
    public event Action<double>? EditorPlayheadChanged;

    private int _uiThrottleCounter;

    private sealed class ActiveVoice
    {
        public required AudioBuffer Buffer;
        public int FramePos;
        public float GainL;
        public float GainR;
    }

    public RealtimeAudioEngine(IAudioOutput? output = null)
    {
        _output = output ?? new WaveOutAudioOutput(48000);
        _clickAccent = ProAudioSynth.Synthesize(new SoundCubePreset("met_hi", "MetHi", "met", "Met", "#FFF", SynthVoiceKind.Rimshot, 1100f, 0.04f, 0.9f, 0.1f), _output.SampleRate, 0.55f);
        _clickSoft = ProAudioSynth.Synthesize(new SoundCubePreset("met_lo", "MetLo", "met", "Met", "#FFF", SynthVoiceKind.Rimshot, 740f, 0.035f, 0.7f, 0.05f), _output.SampleRate, 0.35f);
    }

    public void EnsureOutputRunning()
    {
        if (!_output.IsRunning)
            _output.Start(MixBlock);
    }

    public void StopOutputAndRelease()
    {
        lock (_lock)
        {
            _editorPlaying = false;
            _sequencerPlaying = false;
            _voices.Clear();
        }
        _output.Stop();
        LeftPeak = 0f;
        RightPeak = 0f;
    }

    public void SetEditorBuffer(AudioBuffer? buffer)
    {
        lock (_lock)
        {
            _editorBuffer = buffer?.ToStereo(SampleRate);
            _editorFramePos = 0;
        }
    }

    public void PlayEditor(double fromSeconds = 0, bool loop = false)
    {
        EnsureOutputRunning();
        lock (_lock)
        {
            if (_editorBuffer == null) return;
            _sequencerPlaying = false;
            _editorLoop = loop;
            _editorFramePos = Math.Clamp((int)(fromSeconds * SampleRate), 0, Math.Max(0, _editorBuffer.FrameCount - 1));
            _editorPlaying = true;
        }
    }

    public void StopEditor()
    {
        lock (_lock) _editorPlaying = false;
    }

    public void AttachComposer(ComposerProject project)
    {
        lock (_lock) _composer = project;
    }

    public void SetMetronome(bool enabled)
    {
        lock (_lock) _metronomeEnabled = enabled;
    }

    public void StartSequencer()
    {
        EnsureOutputRunning();
        lock (_lock)
        {
            _editorPlaying = false;
            _currentStep = -1;
            _samplesUntilNextStep = 0;
            _sequencerPlaying = true;
        }
    }

    public void StopSequencer()
    {
        lock (_lock)
        {
            _sequencerPlaying = false;
            _currentStep = 0;
        }
    }

    public AudioBuffer ResolveCubeBuffer(ComposerCubeSlot slot)
    {
        string key = !string.IsNullOrWhiteSpace(slot.CustomAudioPath)
            ? $"file:{slot.CustomAudioPath}|{slot.PitchSemitones:F1}"
            : $"preset:{slot.SoundPresetId}|{slot.PitchSemitones:F1}";

        lock (_lock)
        {
            if (_cubeBufferCache.TryGetValue(key, out var cached)) return cached;
        }

        AudioBuffer? buf = null;
        if (!string.IsNullOrWhiteSpace(slot.CustomAudioPath) && File.Exists(slot.CustomAudioPath))
        {
            try
            {
                buf = LoadAudioFileAnyFormat(slot.CustomAudioPath, SampleRate);
                if (MathF.Abs(slot.PitchSemitones) > 0.1f)
                    buf = AudioDsp.ResampleSpeed(buf, Math.Pow(2.0, slot.PitchSemitones / 12.0));
            }
            catch { }
        }
        if (buf == null)
        {
            var preset = ProAudioSynth.Catalog.FirstOrDefault(p => p.Id == slot.SoundPresetId) ?? ProAudioSynth.Catalog[0];
            buf = ProAudioSynth.Synthesize(preset, SampleRate, 1f, slot.PitchSemitones);
        }

        lock (_lock)
        {
            if (_cubeBufferCache.Count > 96) _cubeBufferCache.Clear(); // bounded RAM cache
            _cubeBufferCache[key] = buf;
        }
        return buf;
    }

    public void TriggerCube(ComposerCubeSlot slot, float velocity = 0.95f, float pan = 0f)
    {
        EnsureOutputRunning();
        var buf = ResolveCubeBuffer(slot);
        float gain = Math.Clamp(slot.Gain * velocity, 0.02f, 1.5f);
        float gL = gain * (pan > 0 ? 1f - pan : 1f);
        float gR = gain * (pan < 0 ? 1f + pan : 1f);
        EnqueueVoice(buf, gL, gR);
    }

    public void ClearCubeCache()
    {
        lock (_lock) _cubeBufferCache.Clear();
    }

    private void EnqueueVoice(AudioBuffer buf, float gainL, float gainR)
    {
        lock (_lock)
        {
            if (_voices.Count >= MaxVoices) _voices.RemoveAt(0); // steal oldest voice
            _voices.Add(new ActiveVoice { Buffer = buf, FramePos = 0, GainL = gainL, GainR = gainR });
        }
    }

    private int MixBlock(float[] outputStereo, int frames)
    {
        int stepHit = -1;
        double? editorSec = null;

        lock (_lock)
        {
            // 1. Sequencer clock & step triggers
            if (_sequencerPlaying && _composer != null)
            {
                int remaining = frames;
                int cursor = 0;
                int stepLen = ComposerProject.SamplesPerStep(_composer.Bpm, SampleRate);
                bool anySolo = _composer.Tracks.Any(t => t.Solo);

                while (remaining > 0)
                {
                    if (_samplesUntilNextStep <= 0)
                    {
                        int stepCount = Math.Max(4, _composer.StepCount);
                        _currentStep = (_currentStep + 1) % stepCount;
                        stepHit = _currentStep;
                        float swingMod = (_currentStep & 1) == 0 ? 1f + _composer.Swing * 0.45f : 1f - _composer.Swing * 0.45f;
                        _samplesUntilNextStep = Math.Max(64, (int)(stepLen * swingMod));

                        if (_metronomeEnabled && (_currentStep % 4 == 0))
                            EnqueueVoice(_currentStep == 0 ? _clickAccent : _clickSoft, 0.6f, 0.6f);

                        foreach (var tr in _composer.Tracks)
                        {
                            if (tr.Muted || (anySolo && !tr.Solo)) continue;
                            if (_currentStep < tr.Steps.Length && tr.Steps[_currentStep] && tr.CubeIndex >= 0 && tr.CubeIndex < _composer.Cubes.Count)
                            {
                                var cube = _composer.Cubes[tr.CubeIndex];
                                var buf = ResolveCubeBuffer(cube);
                                float vel = _currentStep < tr.Velocities.Length ? tr.Velocities[_currentStep] : 0.9f;
                                float vol = tr.Volume * vel * cube.Gain * _composer.MasterVolume;
                                float gL = vol * (tr.Pan > 0 ? 1f - tr.Pan : 1f);
                                float gR = vol * (tr.Pan < 0 ? 1f + tr.Pan : 1f);
                                EnqueueVoice(buf, gL, gR);
                            }
                        }
                    }

                    int chunk = Math.Min(remaining, _samplesUntilNextStep);
                    MixActiveVoices(outputStereo, cursor, chunk);
                    cursor += chunk;
                    remaining -= chunk;
                    _samplesUntilNextStep -= chunk;
                }
            }
            else
            {
                // 2. Editor waveform playback
                if (_editorPlaying && _editorBuffer != null)
                {
                    int srcFrames = _editorBuffer.FrameCount;
                    var src = _editorBuffer.Samples;
                    for (int f = 0; f < frames; f++)
                    {
                        if (_editorFramePos >= srcFrames)
                        {
                            if (_editorLoop) _editorFramePos = 0;
                            else { _editorPlaying = false; break; }
                        }
                        outputStereo[f * 2] += src[_editorFramePos * 2];
                        outputStereo[f * 2 + 1] += src[_editorFramePos * 2 + 1];
                        _editorFramePos++;
                    }
                    editorSec = (double)_editorFramePos / SampleRate;
                }

                // 3. Live cube pad hits even when sequencer stopped
                MixActiveVoices(outputStereo, 0, frames);
            }
        }

        // Soft limiter + metering
        float pkL = 0f, pkR = 0f;
        for (int f = 0; f < frames; f++)
        {
            float l = MathF.Tanh(outputStereo[f * 2]);
            float r = MathF.Tanh(outputStereo[f * 2 + 1]);
            outputStereo[f * 2] = l;
            outputStereo[f * 2 + 1] = r;
            pkL = MathF.Max(pkL, MathF.Abs(l));
            pkR = MathF.Max(pkR, MathF.Abs(r));
        }

        LeftPeak = pkL;
        RightPeak = pkR;

        if (++_uiThrottleCounter % 2 == 0)
            SpectrumBars = AudioDsp.ComputeSpectrumBins(outputStereo, 2, 512, 32);

        if (stepHit >= 0) SequencerStepChanged?.Invoke(stepHit);
        if (editorSec.HasValue) EditorPlayheadChanged?.Invoke(editorSec.Value);
        return frames;
    }

    private void MixActiveVoices(float[] outputStereo, int startFrame, int count)
    {
        for (int v = _voices.Count - 1; v >= 0; v--)
        {
            var voice = _voices[v];
            var src = voice.Buffer.Samples;
            int avail = voice.Buffer.FrameCount - voice.FramePos;
            int n = Math.Min(count, avail);
            for (int f = 0; f < n; f++)
            {
                int dst = (startFrame + f) * 2;
                int sp = (voice.FramePos + f) * 2;
                outputStereo[dst] += src[sp] * voice.GainL;
                outputStereo[dst + 1] += src[sp + 1] * voice.GainR;
            }
            voice.FramePos += n;
            if (voice.FramePos >= voice.Buffer.FrameCount)
                _voices.RemoveAt(v);
        }
    }

    /// <summary>Loads native WAV directly, or decodes MP3/AAC/FLAC/OGG/M4A via FFmpeg if installed.</summary>
    public static AudioBuffer LoadAudioFileAnyFormat(string path, int targetSampleRate = 48000)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new FileNotFoundException("Fichier audio introuvable.", path);

        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".wav")
            return WavCodec.ReadFile(path).ToStereo(targetSampleRate);

        string tmpWav = Path.Combine(Path.GetTempPath(), $"logipro_dec_{Guid.NewGuid():N}.wav");
        try
        {
            string? ffmpeg = Media.FfmpegBridge.FindFfmpegPath();
            if (string.IsNullOrWhiteSpace(ffmpeg))
            {
                if (Media.FfmpegBridge.TryExtractAudioWavWithMacAvHelper(path, tmpWav))
                    return WavCodec.ReadFile(tmpWav).ToStereo(targetSampleRate);
                throw new NotSupportedException($"Format « {ext} » requiert FFmpeg (absent). Convertissez en .wav ou installez FFmpeg.");
            }
            var psi = new ProcessStartInfo
            {
                FileName = ffmpeg,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("-y");
            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(path);
            psi.ArgumentList.Add("-vn");
            psi.ArgumentList.Add("-ac");
            psi.ArgumentList.Add("2");
            psi.ArgumentList.Add("-ar");
            psi.ArgumentList.Add(targetSampleRate.ToString());
            psi.ArgumentList.Add("-c:a");
            psi.ArgumentList.Add("pcm_s16le");
            psi.ArgumentList.Add(tmpWav);

            using var proc = Process.Start(psi);
            proc?.WaitForExit(15000);
            if (!File.Exists(tmpWav))
                throw new InvalidDataException("Impossible de décoder le fichier audio via FFmpeg.");
            return WavCodec.ReadFile(tmpWav).ToStereo(targetSampleRate);
        }
        finally
        {
            try { if (File.Exists(tmpWav)) File.Delete(tmpWav); } catch { }
        }
    }

    public void Dispose()
    {
        StopOutputAndRelease();
        _output.Dispose();
    }
}
