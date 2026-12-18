using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenCraft.Core.Audio;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Rendering.Audio;

namespace OpenCraft.Desktop.ViewModels;

public sealed partial class AudioEffectItemVm : ObservableObject
{
    private readonly StudioViewModel _studio;
    public AudioEffectNode Node { get; }
    public string Id => Node.Id;
    public string Name => Node.Name;

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private string _param1Label = "Param 1";
    [ObservableProperty] private float _param1Value;
    [ObservableProperty] private float _param1Min;
    [ObservableProperty] private float _param1Max = 1f;
    [ObservableProperty] private string _param2Label = "Param 2";
    [ObservableProperty] private float _param2Value;
    [ObservableProperty] private float _param2Min;
    [ObservableProperty] private float _param2Max = 1f;
    [ObservableProperty] private bool _hasParam2;

    private readonly string _p1Key;
    private readonly string? _p2Key;
    private bool _syncing;

    public AudioEffectItemVm(StudioViewModel studio, AudioEffectNode node)
    {
        _studio = studio;
        Node = node;
        _enabled = node.Enabled;
        (_p1Key, Param1Label, Param1Min, Param1Max, _p2Key, Param2Label, Param2Min, Param2Max) = node.Kind switch
        {
            AudioEffectKind.Equalizer10Band => ("low", "Graves (dB)", -12f, 12f, "high", "Aigus (dB)", -12f, 12f),
            AudioEffectKind.Compressor => ("thresholdDb", "Seuil (dB)", -36f, -2f, "ratio", "Ratio", 1f, 12f),
            AudioEffectKind.Limiter => ("ceilingDb", "Plafond (dB)", -6f, 0f, "driveDb", "Gain Drive", 0f, 12f),
            AudioEffectKind.NoiseGate => ("thresholdDb", "Seuil Gate (dB)", -65f, -12f, null, "", 0f, 1f),
            AudioEffectKind.Reverb => ("mix", "Mix Réverb", 0f, 1f, "room", "Taille Salle", 0.1f, 0.98f),
            AudioEffectKind.DelayEcho => ("mix", "Mix Écho", 0f, 1f, "timeMs", "Temps (ms)", 40f, 900f),
            AudioEffectKind.Chorus => ("mix", "Mix Chorus", 0f, 1f, "rateHz", "Vitesse (Hz)", 0.2f, 8f),
            AudioEffectKind.Distortion => ("drive", "Saturation", 0f, 1f, "bits", "Résolution Bits", 4f, 16f),
            AudioEffectKind.StereoWidth => ("width", "Largeur Stéréo", 0f, 2f, "pan", "Panoramique", -1f, 1f),
            AudioEffectKind.HighLowPass => ("hpHz", "Passe-Haut (Hz)", 20f, 2000f, "lpHz", "Passe-Bas (Hz)", 800f, 19500f),
            AudioEffectKind.NoiseReduction => ("strength", "Réduction Bruit", 0f, 1f, null, "", 0f, 1f),
            _ => ("mix", "Intensité", 0f, 1f, null, "", 0f, 1f)
        };
        HasParam2 = _p2Key != null;
        RefreshFromNode();
    }

    public void RefreshFromNode()
    {
        _syncing = true;
        Enabled = Node.Enabled;
        Param1Value = Node.GetParam(_p1Key, Param1Min);
        if (_p2Key != null) Param2Value = Node.GetParam(_p2Key, Param2Min);
        _syncing = false;
    }

    partial void OnEnabledChanged(bool value) { if (_syncing) return; Node.Enabled = value; _studio.ReprocessAudioEditorPreview(); }
    partial void OnParam1ValueChanged(float value) { if (_syncing) return; Node.Params[_p1Key] = value; _studio.ReprocessAudioEditorPreview(); }
    partial void OnParam2ValueChanged(float value) { if (_syncing || _p2Key == null) return; Node.Params[_p2Key] = value; _studio.ReprocessAudioEditorPreview(); }

    [RelayCommand]
    private void ResetEffect()
    {
        Node.ResetToDefault();
        RefreshFromNode();
        _studio.ReprocessAudioEditorPreview();
    }

    [RelayCommand]
    private void RemoveEffect() => _studio.RemoveAudioEffectNode(Id);
}

public sealed partial class ComposerCubeVm : ObservableObject
{
    private readonly StudioViewModel _studio;
    public ComposerCubeSlot Slot { get; }
    public int Index => Slot.Index;
    public string Hotkey => Slot.Hotkey;
    [ObservableProperty] private string _name;
    [ObservableProperty] private string _colorHex;
    [ObservableProperty] private bool _isCustomSample;
    [ObservableProperty] private bool _isFlashing;

    public ComposerCubeVm(StudioViewModel studio, ComposerCubeSlot slot)
    {
        _studio = studio;
        Slot = slot;
        _name = slot.Name;
        _colorHex = slot.ColorHex;
        _isCustomSample = !string.IsNullOrWhiteSpace(slot.CustomAudioPath);
    }

    partial void OnColorHexChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) Slot.ColorHex = value;
    }

    [RelayCommand] private void Trigger() => _studio.TriggerComposerCube(Index);
    [RelayCommand] private void AddToSequencer() => _studio.AddCubeAsSequencerTrack(Index);
}

public sealed partial class SequencerStepVm : ObservableObject
{
    private readonly ComposerTrackVm _owner;
    public int StepIndex { get; }
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private bool _isCurrentPlayhead;
    public bool IsBeatAccent => (StepIndex % 4) == 0;

    public SequencerStepVm(ComposerTrackVm owner, int idx, bool active)
    {
        _owner = owner;
        StepIndex = idx;
        _isActive = active;
    }

    [RelayCommand]
    private void Toggle()
    {
        IsActive = !IsActive;
        _owner.SetStep(StepIndex, IsActive);
    }
}

public sealed partial class ComposerTrackVm : ObservableObject
{
    private readonly StudioViewModel _studio;
    public ComposerTrack Track { get; }
    public string Id => Track.Id;
    public string Name => Track.Name;
    public string ColorHex => Track.ColorHex;
    public ObservableCollection<SequencerStepVm> Steps { get; } = [];

    [ObservableProperty] private float _volume;
    [ObservableProperty] private bool _muted;
    [ObservableProperty] private bool _solo;

    public ComposerTrackVm(StudioViewModel studio, ComposerTrack track)
    {
        _studio = studio;
        Track = track;
        _volume = track.Volume;
        _muted = track.Muted;
        _solo = track.Solo;
        for (int i = 0; i < track.Steps.Length; i++)
            Steps.Add(new SequencerStepVm(this, i, track.Steps[i]));
    }

    public void SetStep(int idx, bool active)
    {
        if (idx >= 0 && idx < Track.Steps.Length) Track.Steps[idx] = active;
    }

    partial void OnVolumeChanged(float value) => Track.Volume = value;
    partial void OnMutedChanged(bool value) => Track.Muted = value;
    partial void OnSoloChanged(bool value) => Track.Solo = value;

    [RelayCommand] private void PreviewSound() => _studio.TriggerComposerCube(Track.CubeIndex);
    [RelayCommand] private void ClearTrackSteps()
    {
        for (int i = 0; i < Steps.Count; i++) { Steps[i].IsActive = false; Track.Steps[i] = false; }
    }
    [RelayCommand] private void DeleteTrack() => _studio.RemoveComposerTrack(Id);
}

public sealed record ComposerKitVm(string Id, string Name, string Style);

public sealed partial class StudioViewModel
{
    private RealtimeAudioEngine? _audioEngine;
    private DispatcherTimer? _audioUiTimer;
    private AudioBuffer? _audioRawBuffer;
    private AudioBuffer? _audioProcessedBuffer;
    private readonly List<AudioEffectNode> _audioEffectNodes = [];
    private ComposerProject _composerProject = ComposerProject.CreateFromKit("trap_808");

    // --- Audio Editor Properties ---
    [ObservableProperty] private string _audioSourceTitle = "Aucun audio chargé — importez un WAV/MP3 ou générez un motif depuis Composer";
    [ObservableProperty] private (float Min, float Max)[]? _audioWaveformPeaks;
    [ObservableProperty] private double _audioDurationSeconds = 4.0;
    [ObservableProperty] private double _audioPlayheadSeconds;
    [ObservableProperty] private double _audioSelectionStart;
    [ObservableProperty] private double _audioSelectionEnd;
    [ObservableProperty] private bool _audioEditorPlaying;
    [ObservableProperty] private float _audioGainDb;
    [ObservableProperty] private double _audioSpeedFactor = 1.0;
    [ObservableProperty] private double _audioFadeInSec;
    [ObservableProperty] private double _audioFadeOutSec;
    [ObservableProperty] private string _audioLoudnessDisplay = "LUFS : -- • 48 kHz Stéréo";
    [ObservableProperty] private float[]? _audioSpectrumBars;
    [ObservableProperty] private float _audioLiveMeterLeft;
    [ObservableProperty] private float _audioLiveMeterRight;

    public ObservableCollection<AudioEffectItemVm> AudioEffects { get; } = [];
    public IReadOnlyList<AudioChainPreset> AudioChainPresets => AudioDsp.ChainPresets;
    public IReadOnlyList<AudioEffectKind> AvailableAudioEffects { get; } = Enum.GetValues<AudioEffectKind>();

    // --- Composer Properties ---
    [ObservableProperty] private string _composerProjectName = "Ma Prod Logi Pro";
    [ObservableProperty] private string _selectedComposerKitId = "trap_808";
    [ObservableProperty] private double _composerBpm = 120.0;
    [ObservableProperty] private float _composerSwing = 0.08f;
    [ObservableProperty] private int _composerLoopBars = 4;
    [ObservableProperty] private bool _composerPlaying;
    [ObservableProperty] private bool _composerMetronome;
    [ObservableProperty] private bool _composerRecordLive;
    [ObservableProperty] private int _composerActiveStep = -1;
    [ObservableProperty] private ComposerCubeVm? _selectedComposerCube;
    [ObservableProperty] private string _composerStatusText = "32 Cubes interactifs (160 sons pro + import WAV/MP3 perso) — cliquez un cube ou lancez Lecture";

    public ObservableCollection<ComposerCubeVm> ComposerCubes { get; } = [];
    public ObservableCollection<ComposerTrackVm> ComposerTracks { get; } = [];
    public IReadOnlyList<ComposerKitVm> ComposerKits { get; } = ProAudioSynth.Kits.Select(k => new ComposerKitVm(k.Id, k.Name, k.Style)).ToList();

    private RealtimeAudioEngine GetAudioEngine()
    {
        if (_audioEngine != null) return _audioEngine;
        _audioEngine = new RealtimeAudioEngine();
        _audioEngine.AttachComposer(_composerProject);
        _audioEngine.SequencerStepChanged += step =>
            Dispatcher.UIThread.Post(() => UpdateSequencerPlayheadUi(step), DispatcherPriority.Render);
        _audioEngine.EditorPlayheadChanged += sec =>
            Dispatcher.UIThread.Post(() => AudioPlayheadSeconds = sec, DispatcherPriority.Render);

        _audioUiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _audioUiTimer.Tick += (_, _) =>
        {
            if (_audioEngine == null || !_audioEngine.IsPlaying) return;
            AudioLiveMeterLeft = _audioEngine.LeftPeak;
            AudioLiveMeterRight = _audioEngine.RightPeak;
            AudioSpectrumBars = _audioEngine.SpectrumBars;
            if (!IsAudioWorkspace && !IsComposerWorkspace)
                _audioEngine.StopOutputAndRelease();
        };
        _audioUiTimer.Start();
        RebuildComposerUiCollections();
        return _audioEngine;
    }

    partial void StopAudioEngineIfIdle(string activeModule)
    {
        if (activeModule is not (nameof(WorkspaceTab.Audio) or nameof(WorkspaceTab.Composer)))
        {
            _audioEngine?.StopOutputAndRelease();
            AudioEditorPlaying = false;
            ComposerPlaying = false;
            AudioLiveMeterLeft = 0f;
            AudioLiveMeterRight = 0f;
        }
        else
        {
            EnsureComposerInitialized();
        }
    }

    partial void DisposeAudioAndComposer()
    {
        _audioUiTimer?.Stop();
        _audioEngine?.Dispose();
        _audioEngine = null;
    }

    public void EnsureComposerInitialized()
    {
        if (ComposerCubes.Count == 0)
            RebuildComposerUiCollections();
        if (_audioRawBuffer == null)
        {
            // Seed a clean 2-bar demo groove preview in the Audio Editor ONLY if user opens Audio Editor with nothing loaded yet?
            // Better: keep buffer null until user loads a file, bounces from Composer, or clicks "Charger clip timeline"!
        }
    }

    private void RebuildComposerUiCollections()
    {
        ComposerCubes.Clear();
        foreach (var c in _composerProject.Cubes) ComposerCubes.Add(new ComposerCubeVm(this, c));
        SelectedComposerCube = ComposerCubes.FirstOrDefault();

        ComposerTracks.Clear();
        foreach (var t in _composerProject.Tracks) ComposerTracks.Add(new ComposerTrackVm(this, t));

        ComposerProjectName = _composerProject.Name;
        ComposerBpm = _composerProject.Bpm;
        ComposerSwing = _composerProject.Swing;
        ComposerLoopBars = _composerProject.LoopBars;
    }

    private void UpdateSequencerPlayheadUi(int step)
    {
        ComposerActiveStep = step;
        foreach (var tr in ComposerTracks)
        {
            for (int i = 0; i < tr.Steps.Count; i++)
                tr.Steps[i].IsCurrentPlayhead = i == step;
        }
    }

    partial void OnComposerBpmChanged(double value) => _composerProject.Bpm = Math.Clamp(value, 40.0, 220.0);
    partial void OnComposerSwingChanged(float value) => _composerProject.Swing = Math.Clamp(value, 0f, 0.45f);
    partial void OnComposerLoopBarsChanged(int value) => _composerProject.LoopBars = Math.Clamp(value, 1, 32);
    partial void OnComposerMetronomeChanged(bool value) => _audioEngine?.SetMetronome(value);

    // --- Audio Editor Commands ---
    public void LoadAudioFileIntoEditor(string filePath)
    {
        try
        {
            var buf = RealtimeAudioEngine.LoadAudioFileAnyFormat(filePath, 48000);
            _audioRawBuffer = buf;
            AudioSourceTitle = $"{Path.GetFileName(filePath)} ({buf.DurationSeconds:F2} s • 48 kHz)";
            AudioSelectionStart = 0;
            AudioSelectionEnd = buf.DurationSeconds;
            ReprocessAudioEditorPreview();
            ShowToast($"Audio chargé : {Path.GetFileName(filePath)}");
        }
        catch (Exception ex)
        {
            ShowToast($"Erreur audio : {ex.Message}");
        }
    }

    [RelayCommand]
    private void LoadSelectedTimelineAudioIntoEditor()
    {
        var clip = Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _);
        var asset = clip != null ? Session.Project.MediaBin.FirstOrDefault(a => a.Id == clip.AssetId) : Session.Project.MediaBin.FirstOrDefault(a => a.HasAudio || a.Kind == MediaKind.Audio);
        if (asset?.FilePath != null && File.Exists(asset.FilePath))
        {
            LoadAudioFileIntoEditor(asset.FilePath);
            return;
        }
        ShowToast("Aucun clip audio avec fichier WAV/MP3 sur la timeline — importez un fichier ou créez une prod dans Composer.");
    }

    public void ReprocessAudioEditorPreview()
    {
        if (_audioRawBuffer == null) return;
        var working = _audioRawBuffer.Clone();
        if (Math.Abs(AudioSpeedFactor - 1.0) > 0.02)
            working = AudioDsp.TimeStretchWsola(working, AudioSpeedFactor);
        if (MathF.Abs(AudioGainDb) > 0.05f)
            AudioDsp.ApplyGainDb(working, AudioGainDb);
        if (AudioFadeInSec > 0.01 || AudioFadeOutSec > 0.01)
            AudioDsp.ApplyFade(working, AudioFadeInSec, AudioFadeOutSec);
        working = AudioDsp.ApplyChain(working, _audioEffectNodes);

        _audioProcessedBuffer = working;
        AudioDurationSeconds = Math.Max(0.05, working.DurationSeconds);
        AudioWaveformPeaks = AudioDsp.ExtractWaveformPeaks(working, 320);
        double lufs = AudioDsp.MeasureLoudnessLufsApprox(working);
        AudioLoudnessDisplay = $"LUFS : {lufs:F1} dB • {working.DurationSeconds:F2} s • {working.SampleRate / 1000} kHz";
        GetAudioEngine().SetEditorBuffer(working);
    }

    [RelayCommand]
    private void ToggleAudioEditorPlay()
    {
        var eng = GetAudioEngine();
        if (_audioProcessedBuffer == null)
        {
            ShowToast("Chargez un fichier audio ou cliquez « Envoyer vers Éditeur » depuis Composer.");
            return;
        }
        if (AudioEditorPlaying)
        {
            eng.StopEditor();
            AudioEditorPlaying = false;
        }
        else
        {
            eng.SetEditorBuffer(_audioProcessedBuffer);
            eng.PlayEditor(AudioPlayheadSeconds >= AudioDurationSeconds - 0.05 ? 0 : AudioPlayheadSeconds, loop: false);
            AudioEditorPlaying = true;
            ComposerPlaying = false;
        }
    }

    public void SeekAudioEditor(double sec)
    {
        AudioPlayheadSeconds = Math.Clamp(sec, 0, Math.Max(0.01, AudioDurationSeconds));
        if (AudioEditorPlaying) GetAudioEngine().PlayEditor(AudioPlayheadSeconds);
    }

    [RelayCommand]
    private void AddAudioEffect(AudioEffectKind kind)
    {
        var existing = _audioEffectNodes.FirstOrDefault(n => n.Kind == kind);
        if (existing != null)
        {
            existing.Enabled = !existing.Enabled;
            SyncAudioEffectsVm();
            ReprocessAudioEditorPreview();
            ShowToast($"{existing.Name} {(existing.Enabled ? "activé" : "désactivé")}");
            return;
        }
        var node = AudioEffectNode.CreateDefault(kind, enabled: true);
        _audioEffectNodes.Add(node);
        SyncAudioEffectsVm();
        ReprocessAudioEditorPreview();
        ShowToast($"Effet audio « {node.Name} » ajouté");
    }

    public void RemoveAudioEffectNode(string id)
    {
        _audioEffectNodes.RemoveAll(n => n.Id == id);
        SyncAudioEffectsVm();
        ReprocessAudioEditorPreview();
    }

    [RelayCommand]
    private void ApplyAudioChainPreset(string presetId)
    {
        var preset = AudioDsp.ChainPresets.FirstOrDefault(p => p.Id == presetId);
        if (preset == null) return;
        _audioEffectNodes.Clear();
        _audioEffectNodes.AddRange(preset.Build());
        SyncAudioEffectsVm();
        ReprocessAudioEditorPreview();
        ShowToast($"Preset audio « {preset.Name} » appliqué");
    }

    [RelayCommand]
    private void ResetAllAudioEffects()
    {
        _audioEffectNodes.Clear();
        AudioGainDb = 0f;
        AudioSpeedFactor = 1.0;
        AudioFadeInSec = 0;
        AudioFadeOutSec = 0;
        SyncAudioEffectsVm();
        ReprocessAudioEditorPreview();
        ShowToast("Chaîne audio réinitialisée");
    }

    private void SyncAudioEffectsVm()
    {
        AudioEffects.Clear();
        foreach (var n in _audioEffectNodes) AudioEffects.Add(new AudioEffectItemVm(this, n));
    }

    [RelayCommand]
    private void AudioEditAction(string action)
    {
        if (_audioRawBuffer == null) { ShowToast("Aucun audio chargé."); return; }
        double s0 = Math.Min(AudioSelectionStart, AudioSelectionEnd);
        double s1 = Math.Max(AudioSelectionStart, AudioSelectionEnd);
        bool hasRange = (s1 - s0) > 0.05;

        switch (action)
        {
            case "normalize":
                AudioDsp.NormalizePeak(_audioRawBuffer, -0.5f);
                ShowToast("Audio normalisé à -0,5 dB");
                break;
            case "reverse":
                _audioRawBuffer = AudioDsp.Reverse(_audioRawBuffer);
                ShowToast("Audio inversé");
                break;
            case "trim":
                if (!hasRange) { ShowToast("Sélectionnez une zone sur la forme d'onde."); return; }
                _audioRawBuffer = AudioDsp.Trim(_audioRawBuffer, s0, s1);
                AudioSelectionStart = 0; AudioSelectionEnd = _audioRawBuffer.DurationSeconds;
                ShowToast("Découpe sur sélection effectuée");
                break;
            case "cut":
                if (!hasRange) { ShowToast("Sélectionnez une zone à couper."); return; }
                _audioRawBuffer = AudioDsp.CutRange(_audioRawBuffer, s0, s1);
                AudioSelectionStart = 0; AudioSelectionEnd = 0;
                ShowToast("Zone coupée");
                break;
            case "silence":
                if (!hasRange) { ShowToast("Sélectionnez une zone à rendre muette."); return; }
                AudioDsp.SilenceRange(_audioRawBuffer, s0, s1);
                ShowToast("Silence appliqué sur la sélection");
                break;
            case "denoise":
                AudioDsp.ApplySpectralNoiseReduction(_audioRawBuffer, 0.55f);
                ShowToast("Réduction de bruit appliquée");
                break;
        }
        ReprocessAudioEditorPreview();
    }

    [RelayCommand]
    private void SendAudioEditorToTimeline()
    {
        if (_audioProcessedBuffer == null) { ShowToast("Aucun audio à envoyer."); return; }
        string audioDir = GetProjectAudioCacheDir();
        string outPath = Path.Combine(audioDir, $"audio_edit_{DateTime.Now:HHmmss}.wav");
        WavCodec.WriteFilePcm16(outPath, _audioProcessedBuffer);
        EnforceAudioDiskCap(audioDir);
        AddWavToProjectTimeline(outPath, $"Audio Édité {DateTime.Now:HH:mm}");
    }

    public void ExportAudioEditorWav(string destPath)
    {
        if (_audioProcessedBuffer == null) { ShowToast("Aucun audio à exporter."); return; }
        WavCodec.WriteFilePcm16(destPath, _audioProcessedBuffer);
        ShowToast($"WAV exporté : {Path.GetFileName(destPath)}");
    }

    // --- Composer Commands ---
    [RelayCommand]
    private void SelectComposerKit(string kitId)
    {
        SelectedComposerKitId = kitId;
        var fresh = ComposerProject.CreateFromKit(kitId);
        fresh.Bpm = ComposerBpm;
        fresh.Swing = ComposerSwing;
        fresh.LoopBars = ComposerLoopBars;
        _composerProject = fresh;
        GetAudioEngine().ClearCubeCache();
        GetAudioEngine().AttachComposer(_composerProject);
        RebuildComposerUiCollections();
        ShowToast($"Kit « {ProAudioSynth.Kits.FirstOrDefault(k => k.Id == kitId).Name ?? kitId} » chargé (32 Cubes prêts)");
    }

    public void TriggerComposerCube(int cubeIndex)
    {
        if (cubeIndex < 0 || cubeIndex >= _composerProject.Cubes.Count) return;
        var slot = _composerProject.Cubes[cubeIndex];
        SelectedComposerCube = ComposerCubes.FirstOrDefault(c => c.Index == cubeIndex);
        GetAudioEngine().TriggerCube(slot, 0.95f);

        // Live record into active step when Record + Playing
        if (ComposerRecordLive && ComposerPlaying && ComposerActiveStep >= 0)
        {
            var trackVm = ComposerTracks.FirstOrDefault(t => t.Track.CubeIndex == cubeIndex);
            if (trackVm == null)
            {
                AddCubeAsSequencerTrack(cubeIndex);
                trackVm = ComposerTracks.FirstOrDefault(t => t.Track.CubeIndex == cubeIndex);
            }
            if (trackVm != null && ComposerActiveStep < trackVm.Steps.Count)
            {
                trackVm.Steps[ComposerActiveStep].IsActive = true;
                trackVm.SetStep(ComposerActiveStep, true);
            }
        }
    }

    public void AddCubeAsSequencerTrack(int cubeIndex)
    {
        if (cubeIndex < 0 || cubeIndex >= _composerProject.Cubes.Count) return;
        var slot = _composerProject.Cubes[cubeIndex];
        var tr = new ComposerTrack
        {
            Name = slot.Name,
            ColorHex = slot.ColorHex,
            CubeIndex = cubeIndex,
            Steps = new bool[_composerProject.StepCount],
            Velocities = Enumerable.Repeat(0.9f, _composerProject.StepCount).ToArray()
        };
        _composerProject.Tracks.Add(tr);
        ComposerTracks.Add(new ComposerTrackVm(this, tr));
        ShowToast($"Piste séquenceur « {slot.Name} » ajoutée");
    }

    public void RemoveComposerTrack(string trackId)
    {
        _composerProject.Tracks.RemoveAll(t => t.Id == trackId);
        var vm = ComposerTracks.FirstOrDefault(t => t.Id == trackId);
        if (vm != null) ComposerTracks.Remove(vm);
    }

    public void AssignCustomSoundToCube(int cubeIndex, string filePath)
    {
        if (cubeIndex < 0 || cubeIndex >= _composerProject.Cubes.Count || !File.Exists(filePath)) return;
        try
        {
            // Validate decoding immediately
            _ = RealtimeAudioEngine.LoadAudioFileAnyFormat(filePath, 48000);
            var slot = _composerProject.Cubes[cubeIndex];
            slot.CustomAudioPath = filePath;
            slot.Name = Path.GetFileNameWithoutExtension(filePath);
            GetAudioEngine().ClearCubeCache();
            var vm = ComposerCubes.FirstOrDefault(c => c.Index == cubeIndex);
            if (vm != null) { vm.Name = slot.Name; vm.IsCustomSample = true; }
            TriggerComposerCube(cubeIndex);
            ShowToast($"Son perso « {slot.Name} » assigné au Cube #{cubeIndex + 1}");
        }
        catch (Exception ex)
        {
            ShowToast($"Son non compatible : {ex.Message}");
        }
    }

    public void ImportCustomSoundsFolderToCubes(string folderPath)
    {
        if (!Directory.Exists(folderPath)) return;
        string[] exts = [".wav", ".mp3", ".flac", ".ogg", ".m4a", ".aac"];
        var files = Directory.EnumerateFiles(folderPath)
            .Where(f => exts.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .Take(16)
            .ToList();
        int loaded = 0;
        for (int i = 0; i < files.Count && (16 + i) < _composerProject.Cubes.Count; i++)
        {
            try
            {
                AssignCustomSoundToCube(16 + i, files[i]);
                loaded++;
            }
            catch { }
        }
        ShowToast(loaded > 0 ? $"{loaded} sons importés dans les Cubes 17–32" : "Aucun fichier WAV/MP3 trouvé dans ce dossier.");
    }

    [RelayCommand]
    private void ToggleComposerPlay()
    {
        var eng = GetAudioEngine();
        eng.AttachComposer(_composerProject);
        if (ComposerPlaying)
        {
            eng.StopSequencer();
            ComposerPlaying = false;
            UpdateSequencerPlayheadUi(-1);
        }
        else
        {
            eng.SetMetronome(ComposerMetronome);
            eng.StartSequencer();
            ComposerPlaying = true;
            AudioEditorPlaying = false;
        }
    }

    [RelayCommand]
    private void ClearAllComposerSteps()
    {
        foreach (var tr in ComposerTracks)
            tr.ClearTrackStepsCommand.Execute(null);
        ShowToast("Grille séquenceur vidée");
    }

    [RelayCommand]
    private void SendComposerToAudioEditor()
    {
        var bounced = _composerProject.RenderOffline(ComposerLoopBars, 48000, slot => GetAudioEngine().ResolveCubeBuffer(slot));
        _audioRawBuffer = bounced;
        AudioSourceTitle = $"{ComposerProjectName} ({ComposerBpm:F0} BPM • {ComposerLoopBars} mesures)";
        AudioSelectionStart = 0;
        AudioSelectionEnd = bounced.DurationSeconds;
        ReprocessAudioEditorPreview();
        ActiveWorkspace = WorkspaceTab.Audio;
        ShowToast("Composition envoyée vers l'Éditeur Audio");
    }

    [RelayCommand]
    private void BounceComposerToTimeline()
    {
        var bounced = _composerProject.RenderOffline(ComposerLoopBars, 48000, slot => GetAudioEngine().ResolveCubeBuffer(slot));
        string audioDir = GetProjectAudioCacheDir();
        string outPath = Path.Combine(audioDir, $"prod_{DateTime.Now:HHmmss}.wav");
        WavCodec.WriteFilePcm16(outPath, bounced);
        EnforceAudioDiskCap(audioDir);
        AddWavToProjectTimeline(outPath, $"{ComposerProjectName} ({ComposerBpm:F0} BPM)");
    }

    public void ExportComposerWav(string destPath)
    {
        var bounced = _composerProject.RenderOffline(ComposerLoopBars, 48000, slot => GetAudioEngine().ResolveCubeBuffer(slot));
        WavCodec.WriteFilePcm16(destPath, bounced);
        ShowToast($"Production WAV exportée ({bounced.DurationSeconds:F1} s)");
    }

    private string GetProjectAudioCacheDir()
    {
        string dir = Path.Combine(_workspaceConfig.CacheFolder, "AudioBounced");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private void EnforceAudioDiskCap(string dir)
    {
        long cap = Math.Max(128L, MaxDiskCacheMb) * 1024L * 1024L;
        StudioResourceGovernor.EnforceDiskCacheLimit(dir, cap);
    }

    private void AddWavToProjectTimeline(string wavPath, string clipName)
    {
        var buf = WavCodec.ReadFile(wavPath);
        var asset = new MediaAsset
        {
            Name = clipName,
            FilePath = wavPath,
            Kind = MediaKind.Audio,
            DurationSeconds = Math.Max(0.5, buf.DurationSeconds),
            HasAudio = true,
            AudioPeaks = AudioDsp.ExtractWaveformPeaks(buf, 96).Select(p => MathF.Max(MathF.Abs(p.Min), MathF.Abs(p.Max))).ToArray()
        };
        Session.Project.MediaBin.Add(asset);
        var audioTrack = Session.Project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Audio);
        if (audioTrack == null)
        {
            Exec("timeline.add_track", new { kind = "audio", name = "A1 Audio" });
            audioTrack = Session.Project.Timeline.Tracks.FirstOrDefault(t => t.Kind == TrackKind.Audio);
        }
        if (audioTrack != null)
        {
            Exec("timeline.add_clip", new
            {
                assetId = asset.Id,
                trackId = audioTrack.Id,
                startSeconds = Session.Project.Timeline.PlayheadSeconds,
                durationSeconds = asset.DurationSeconds
            });
        }
        RefreshAllFromSession("audio.bounce");
        ActiveWorkspace = WorkspaceTab.Edit;
        ShowToast($"« {clipName} » ajouté sur la timeline audio ({asset.DurationSeconds:F1} s)");
    }
}
