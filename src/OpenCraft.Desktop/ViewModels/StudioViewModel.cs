using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenCraft.Automation.Hardware;
using OpenCraft.Core;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Interchange;
using OpenCraft.Core.Photo;
using OpenCraft.Core.Serialization;
using OpenCraft.Core.Text;
using OpenCraft.Core.Time;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.Services;
using OpenCraft.Engine;
using OpenCraft.Engine.Commands;
using OpenCraft.Rendering;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Media;
using OpenCraft.Rendering.Scopes;
using OpenCraft.Rendering.Shaders;
using OpenCraft.Rendering.Text;
using SkiaSharp;

namespace OpenCraft.Desktop.ViewModels;

public enum WorkspaceTab
{
    Edit,
    Photo,
    Color,
    Effects,
    Webcam,
    HardwareSync,
    Export,
    Audio,
    Composer
}

public sealed class DraftProjectVm
{
    public ProjectDraftSummary Summary { get; }
    public string Id => Summary.Id;
    public string Name => Summary.Name;
    public string FolderPath => Summary.FolderPath;
    public string ProjectFilePath => Summary.ProjectFilePath;
    public string Mode => Summary.Mode;
    public string RatioTag => Summary.RatioTag;
    public string MetaLine => $"{Summary.Resolution} • {Summary.Fps:0}fps • {Summary.MediaCount} médias • {(Summary.SizeBytes / 1024.0 / 1024.0):0.0} Mo";
    public string ModifiedText => Summary.ModifiedUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
    public bool InTrash => Summary.InTrash;
    public Bitmap? Thumbnail { get; }
    public bool HasThumbnail => Thumbnail != null;

    public DraftProjectVm(ProjectDraftSummary summary)
    {
        Summary = summary;
        if (!string.IsNullOrWhiteSpace(summary.ThumbnailPath) && File.Exists(summary.ThumbnailPath))
        {
            try
            {
                using var fs = File.OpenRead(summary.ThumbnailPath);
                Thumbnail = Bitmap.DecodeToWidth(fs, 320);
            }
            catch { }
        }
    }
}

public enum PhotoToolMode
{
    Select,
    Brush,
    Eraser,
    MaskBrush,
    Text,
    Crop
}

public sealed partial class MediaItemVm : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string DurationLabel { get; init; } = "MEDIA";
    public MediaKind Kind { get; init; }
    [ObservableProperty] private Bitmap? _thumbnail;
}

public sealed partial class TransitionPresetVm : ObservableObject
{
    public TransitionType Type { get; }
    public string DisplayName { get; }
    public string Category { get; }
    [ObservableProperty] private Bitmap? _thumbnail;

    public TransitionPresetVm(TransitionType type, string displayName, string category)
    {
        Type = type;
        DisplayName = displayName;
        Category = category;
    }
}

public sealed partial class TextTemplateVm : ObservableObject
{
    public string PresetId { get; }
    public string DisplayName { get; }
    public string Category { get; }
    [ObservableProperty] private Bitmap? _thumbnail;

    public TextTemplateVm(string presetId, string displayName, string category)
    {
        PresetId = presetId;
        DisplayName = displayName;
        Category = category;
    }
}

public sealed partial class LutPresetVm : ObservableObject
{
    public string Id { get; }
    public string Name { get; }
    public string Category { get; }
    public string Description { get; }
    [ObservableProperty] private Bitmap? _thumbnail;

    public LutPresetVm(string id, string name, string category, string description)
    {
        Id = id;
        Name = name;
        Category = category;
        Description = description;
    }
}

public sealed partial class EffectCatalogItemVm : ObservableObject
{
    public EffectType Type { get; }
    public string DisplayName { get; }
    public string Category { get; }
    [ObservableProperty] private Bitmap? _thumbnail;

    public EffectCatalogItemVm(EffectType type, string displayName, string category)
    {
        Type = type;
        DisplayName = displayName;
        Category = category;
    }
}

public sealed partial class PhotoFilterVm : ObservableObject
{
    public PhotoFilterPreset Preset { get; }
    public string DisplayName { get; }
    [ObservableProperty] private Bitmap? _thumbnail;

    public PhotoFilterVm(PhotoFilterPreset preset, string displayName)
    {
        Preset = preset;
        DisplayName = displayName;
    }
}

public sealed partial class PhotoLayerItemVm : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string KindLabel { get; init; } = string.Empty;
    public bool Visible { get; init; }
    public bool HasMask { get; init; }
    public float Opacity { get; init; }
    public BlendModeKind BlendMode { get; init; }
    public bool IsActive { get; init; }
}

public sealed partial class EffectParamVm : ObservableObject
{
    private readonly StudioViewModel _studio;
    public string EffectId { get; }
    public string Key { get; }
    public string Label { get; }
    public float Min { get; }
    public float Max { get; }

    [ObservableProperty]
    private float _value;

    public EffectParamVm(StudioViewModel studio, string effectId, EffectParamDefinition def, float currentVal)
    {
        _studio = studio;
        EffectId = effectId;
        Key = def.Key;
        Label = def.Label;
        Min = def.Min;
        Max = def.Max;
        _value = currentVal;
    }

    partial void OnValueChanged(float value) => _studio.UpdateEffectParam(EffectId, Key, value);

    [RelayCommand]
    private void AddKeyframe() => _studio.AddEffectKeyframe(EffectId, Key, Value);
}

public sealed partial class EffectItemVm : ObservableObject
{
    private readonly StudioViewModel _studio;
    private readonly bool _init;
    public string Id { get; }
    public string Name { get; }
    [ObservableProperty] private bool _enabled;
    public ObservableCollection<EffectParamVm> Params { get; } = [];

    public EffectItemVm(StudioViewModel studio, EffectNode node, double evalTime)
    {
        _studio = studio;
        Id = node.Id;
        Name = node.Name;
        _enabled = node.Enabled;
        foreach (var def in EffectNode.GetDefinitions(node.Type))
            Params.Add(new EffectParamVm(studio, node.Id, def, node.GetEvaluatedParam(def.Key, evalTime)));
        _init = true;
    }

    partial void OnEnabledChanged(bool value)
    {
        if (_init) _studio.ToggleEffect(Id);
    }

    [RelayCommand] private void Toggle() => _studio.ToggleEffect(Id);
    [RelayCommand] private void ResetNode() => _studio.ResetSingleEffectNode(Id);
    [RelayCommand] private void MoveUp() => _studio.MoveEffect(Id, -1);
    [RelayCommand] private void MoveDown() => _studio.MoveEffect(Id, 1);
    [RelayCommand] private void Remove() => _studio.RemoveEffect(Id);
}

public sealed record HslBandVm(HslColorBand Band, string DisplayName, string AccentHex);
public sealed record ExportPresetVm(string Title, string Subtitle, ExportFormat Format, int Width, int Height, double Fps, int BitrateKbps, string Codec);
public sealed record CommandCatalogItemVm(string Id, string Category, string Description, string Schema);
public sealed record MotionPresetVm(MotionPreset Preset, string DisplayName);
public sealed record AspectRatioOptionVm(AspectRatioPreset Preset, string Label, string RatioTag);
public sealed record PreviewQualityOptionVm(PreviewQuality Quality, string Label);

public sealed partial class StudioViewModel : ObservableObject, IDisposable
{
    private readonly SkiaFrameCompositor _compositor = new();
    private readonly DispatcherTimer _playbackTimer;
    private readonly System.Diagnostics.Stopwatch _playbackClock = new();
    private double _playbackStartSec;
    private readonly System.Diagnostics.Stopwatch _fpsMeterClock = System.Diagnostics.Stopwatch.StartNew();
    private int _fpsMeterFrames;
    private readonly DispatcherTimer _autoSaveTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly WebcamCaptureService _webcam = new();
    private readonly OscHardwareBridge _osc = new();
    private readonly RemoteDeckServer _deckServer = new();
    private readonly MidiControlSurface _midi = new();
    private readonly CameraWatchFolderService _watchFolder = new();
    private AppWorkspaceConfig _workspaceConfig;
    private bool _suppressSync;
    private readonly object _renderStateLock = new();
    private SKImage? _latestFrame;
    private SKImage? _latestWebcamRaw;
    private SKImage? _latestWebcamGraded;
    private SKImage? _cachedWebcamBg;
    private string? _cachedWebcamBgPath;
    private int _renderDirty;
    private int _renderRunning;
    private int _webcamBusy;
    private string _lastMediaSignature = string.Empty;
    private int _lutsLoaded;
    private int _photoFiltersLoaded;
    private int _textThumbsLoaded;
    private int _effectThumbsLoaded;
    private int _transitionThumbsLoaded;
    private bool _disposed;

    public StudioSession Session { get; }

    public event EventHandler<SKImage?>? FrameRendered;
    public event EventHandler<SKImage?>? WebcamFrameRendered;
    public event EventHandler<VideoScopeData?>? ScopesUpdated;
    public event EventHandler? TimelineUpdated;
    public event EventHandler<double>? PlayheadTicked;
    public event EventHandler<ColorGradeSettings>? ColorDeckSynced;
    public event EventHandler? CleanFeedRequested;

    // Hub, Modals & Header state
    [ObservableProperty] private bool _isWelcomeHubOpen = true;
    [ObservableProperty] private WorkspaceTab _activeWorkspace = WorkspaceTab.Edit;
    [ObservableProperty] private string _projectTitle = "Sans titre";
    [ObservableProperty] private string _statusMessage = "Prêt";
    [ObservableProperty] private string _timecodeDisplay = "00:00:00:00";
    [ObservableProperty] private string _totalDurationDisplay = "00:00:00:00";
    [ObservableProperty] private string _projectResolutionLabel = "1920 × 1080";
    [ObservableProperty] private string _projectFpsLabel = "30.00 fps";
    [ObservableProperty] private string _projectRatioTag = "16:9";
    [ObservableProperty] private int _commandCount;
    [ObservableProperty] private string _ffmpegStatusText = "";
    [ObservableProperty] private bool _canUndo;
    [ObservableProperty] private bool _canRedo;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _loopPlayback = true;
    [ObservableProperty] private bool _showSplitComparison;
    [ObservableProperty] private float _splitPosition = 0.5f;
    [ObservableProperty] private bool _showSafeAreas;
    [ObservableProperty] private bool _showTransformGizmo = true;
    [ObservableProperty] private int _projectWidth = 1920;
    [ObservableProperty] private int _projectHeight = 1080;
    [ObservableProperty] private string _toastMessage = string.Empty;
    [ObservableProperty] private bool _isToastVisible;
    [ObservableProperty] private bool _isExternalFileDragActive;
    [ObservableProperty] private string _externalDragHint = "Relâchez pour importer vos médias, projets (.ocproj) ou LUTs (.cube)";
    [ObservableProperty] private bool _isCommandPaletteOpen;
    [ObservableProperty] private bool _isSettingsOpen;
    [ObservableProperty] private bool _isShortcutsOpen;
    [ObservableProperty] private int _settingsTabIndex;
    [ObservableProperty] private bool _autoClearCache = true;
    [ObservableProperty] private string _defaultProjectsFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
    [ObservableProperty] private string _baseDraftsFolder = string.Empty;
    [ObservableProperty] private string _presetsFolder = string.Empty;
    [ObservableProperty] private bool _isFirstRunFolderPromptVisible;
    [ObservableProperty] private int _autoSaveIntervalSeconds = 30;
    [ObservableProperty] private bool _isNewProjectModalOpen;
    [ObservableProperty] private string _newProjectName = "Mon Projet";
    [ObservableProperty] private int _newProjectAspectIndex;
    [ObservableProperty] private double _newProjectFps = 30.0;
    [ObservableProperty] private string _newProjectMode = "Video";
    [ObservableProperty] private string _projectSearchQuery = string.Empty;
    [ObservableProperty] private bool _showTrashProjects;
    [ObservableProperty] private string _draftCountLabel = "Projets (0)";
    [ObservableProperty] private bool _hasNoDraftProjects = true;
    [ObservableProperty] private bool _isMediaBinEmpty = true;
    [ObservableProperty] private bool _isTimelineEmpty = true;
    [ObservableProperty] private bool _hasSelectedClip;
    [ObservableProperty] private bool _isPhotoBlank = true;
    [ObservableProperty] private string _commandSearchQuery = string.Empty;
    [ObservableProperty] private string _commandJsonArgs = "{}";
    [ObservableProperty] private int _selectedAspectIndex;
    [ObservableProperty] private int _selectedQualityIndex = 1;

    // Hardware Sync state
    [ObservableProperty] private int _oscListenPort = 9000;
    [ObservableProperty] private int _oscFeedbackPort = 9001;
    [ObservableProperty] private string _oscStatusText = "OSC prêt (inactif)";
    [ObservableProperty] private string _oscToggleLabel = "Activer OSC";
    [ObservableProperty] private string _lastOscActivity = "Aucun message OSC reçu";
    [ObservableProperty] private int _remoteDeckPort = 17890;
    [ObservableProperty] private string _remoteDeckUrl = "http://127.0.0.1:17890/";
    [ObservableProperty] private string _remoteDeckStatusText = "Web Deck prêt (inactif)";
    [ObservableProperty] private string _remoteDeckToggleLabel = "Démarrer Deck";
    [ObservableProperty] private MidiDeviceInfo? _selectedMidiDevice;
    [ObservableProperty] private string _midiStatusText = "MIDI prêt";
    [ObservableProperty] private string _midiToggleLabel = "Connecter MIDI";
    [ObservableProperty] private string _watchFolderPath = string.Empty;
    [ObservableProperty] private string _watchFolderStatusText = "Surveillance inactive";
    [ObservableProperty] private string _watchFolderToggleLabel = "Surveiller";

    // CapCut Edit Workspace Drawers, Filters & Timeline Controls
    [ObservableProperty] private int _editDrawerTabIndex; // 0=Media, 1=Text, 2=Transitions, 3=Filters, 4=Effects, 5=Animations
    [ObservableProperty] private int _rightInspectorTabIndex; // 0=Vidéo, 1=Texte, 2=Audio, 3=Détails
    [ObservableProperty] private TimelineToolMode _timelineTool = TimelineToolMode.Select;
    [ObservableProperty] private double _timelineZoom = 88.0;
    [ObservableProperty] private bool _snapEnabled = true;

    [ObservableProperty] private string _selectedTransitionCategory = "Toutes";
    [ObservableProperty] private string _transitionSearchQuery = string.Empty;
    [ObservableProperty] private string _selectedTextCategory = "Tous";
    [ObservableProperty] private string _selectedEffectCategory = "Tous";

    // Selected Clip
    [ObservableProperty] private string _selectedClipName = "Aucun clip";
    [ObservableProperty] private bool _isTextClipSelected;
    [ObservableProperty] private float _clipPosX;
    [ObservableProperty] private float _clipPosY;
    [ObservableProperty] private float _clipScaleX = 1f;
    [ObservableProperty] private float _clipScaleY = 1f;
    [ObservableProperty] private float _clipRotation;
    [ObservableProperty] private float _clipOpacity = 1f;
    [ObservableProperty] private double _clipSpeed = 1.0;
    [ObservableProperty] private bool _clipReversed;
    [ObservableProperty] private SpeedRampPreset _clipSpeedRamp = SpeedRampPreset.Constant;
    [ObservableProperty] private float _clipVolume = 1f;
    [ObservableProperty] private float _clipAudioPan;
    [ObservableProperty] private float _masterAudioVolume = 1f;
    [ObservableProperty] private float _audioMeterLeft;
    [ObservableProperty] private float _audioMeterRight;
    [ObservableProperty] private bool _hasCopiedColorGrade;
    private ColorGradeSettings? _copiedColorGrade;
    [ObservableProperty] private double _clipAudioFadeIn;
    [ObservableProperty] private double _clipAudioFadeOut;
    [ObservableProperty] private bool _clipMuted;
    [ObservableProperty] private BlendModeKind _clipBlendMode = BlendModeKind.Normal;
    [ObservableProperty] private TransitionType _clipTransitionIn = TransitionType.None;
    [ObservableProperty] private TransitionType _clipTransitionOut = TransitionType.None;

    // Rich Text
    [ObservableProperty] private string _textEditContent = "OPENCRAFT STUDIO";
    [ObservableProperty] private string _textFontFamily = "Segoe UI";
    [ObservableProperty] private float _textFontSize = 68f;
    [ObservableProperty] private bool _textBold = true;
    [ObservableProperty] private bool _textItalic;
    [ObservableProperty] private string _textFillColor = "#FFFFFF";
    [ObservableProperty] private string _textStrokeColor = "#111318";
    [ObservableProperty] private float _textStrokeWidth = 4f;
    [ObservableProperty] private bool _textBoxEnabled;
    [ObservableProperty] private TextAnimationKind _textAnimation = TextAnimationKind.PopBounce;

    // Photo Workspace
    [ObservableProperty] private PhotoToolMode _photoTool = PhotoToolMode.Brush;
    [ObservableProperty] private float _brushSize = 26f;
    [ObservableProperty] private float _brushHardness = 0.8f;
    [ObservableProperty] private float _brushOpacity = 1.0f;
    [ObservableProperty] private string _brushColorHex = "#00C6D7";
    [ObservableProperty] private string _activeLayerName = "";
    [ObservableProperty] private float _activeLayerOpacity = 1f;
    [ObservableProperty] private BlendModeKind _activeLayerBlendMode = BlendModeKind.Normal;
    [ObservableProperty] private float _activeLayerOffsetX;
    [ObservableProperty] private float _activeLayerOffsetY;
    [ObservableProperty] private float _activeLayerScaleX = 1f;
    [ObservableProperty] private float _activeLayerScaleY = 1f;
    [ObservableProperty] private float _activeLayerRotation;
    [ObservableProperty] private bool _isTextLayerSelected;

    // Color Workspace
    [ObservableProperty] private int _colorTargetIndex;
    [ObservableProperty] private int _colorDeckTabIndex;
    [ObservableProperty] private VideoScopeMode _scopeMode = VideoScopeMode.Quad;
    [ObservableProperty] private bool _gradeBypassed;
    [ObservableProperty] private float _gradeExposure;
    [ObservableProperty] private float _gradeContrast;
    [ObservableProperty] private float _gradePivot = 0.435f;
    [ObservableProperty] private float _gradeTemperature;
    [ObservableProperty] private float _gradeTint;
    [ObservableProperty] private float _gradeHighlights;
    [ObservableProperty] private float _gradeShadows;
    [ObservableProperty] private float _gradeWhites;
    [ObservableProperty] private float _gradeBlacks;
    [ObservableProperty] private float _gradeSaturation = 1f;
    [ObservableProperty] private float _gradeVibrance;
    [ObservableProperty] private float _gradeVignette;
    [ObservableProperty] private float _gradeGrain;
    [ObservableProperty] private float _gradeHalation;
    [ObservableProperty] private float _lutIntensity = 1f;
    [ObservableProperty] private string _activeLutName = "Aucun filtre";
    [ObservableProperty] private int _selectedHslBandIndex;
    [ObservableProperty] private float _hslHueShift;
    [ObservableProperty] private float _hslSat;
    [ObservableProperty] private float _hslLum;
    [ObservableProperty] private int _selectedCurveChannelIndex;

    // Webcam Live
    [ObservableProperty] private WebcamDeviceInfo? _selectedWebcamDevice;
    [ObservableProperty] private bool _isWebcamActive;
    [ObservableProperty] private string _webcamStatus = "Caméra arrêtée — sélectionnez une source puis cliquez Démarrer";
    [ObservableProperty] private bool _webcamChromaKeyEnabled;
    [ObservableProperty] private float _webcamChromaSimilarity = 0.30f;
    [ObservableProperty] private bool _webcamPortraitGlowEnabled;
    [ObservableProperty] private string _webcamLutId = "";
    [ObservableProperty] private string _webcamBackgroundPreset = "";

    // Export
    [ObservableProperty] private string _exportOutputPath = "";
    [ObservableProperty] private ExportFormat _exportFormat = ExportFormat.Mp4;
    [ObservableProperty] private int _exportWidth = 1920;
    [ObservableProperty] private int _exportHeight = 1080;
    [ObservableProperty] private double _exportFps = 30.0;
    [ObservableProperty] private int _exportBitrateKbps = 18000;
    [ObservableProperty] private int _exportQuality = 95;
    [ObservableProperty] private bool _isExporting;
    [ObservableProperty] private double _exportProgress;
    [ObservableProperty] private string _exportLog = "Prêt pour l'export.";

    // Collections
    public ObservableCollection<MediaItemVm> MediaItems { get; } = [];
    public ObservableCollection<DraftProjectVm> FilteredDraftProjects { get; } = [];
    public ObservableCollection<MidiDeviceInfo> MidiDevices { get; } = [];
    public ObservableCollection<CameraCardFile> DetectedCameraFiles { get; } = [];
    public ObservableCollection<PhotoLayerItemVm> PhotoLayers { get; } = [];
    public ObservableCollection<EffectItemVm> ActiveEffects { get; } = [];
    public ObservableCollection<CommandCatalogItemVm> FilteredCommands { get; } = [];
    public ObservableCollection<WebcamDeviceInfo> WebcamDevices { get; } = [];
    public ObservableCollection<TransitionPresetVm> FilteredTransitions { get; } = [];
    public ObservableCollection<TextTemplateVm> FilteredTextTemplates { get; } = [];
    public ObservableCollection<EffectCatalogItemVm> FilteredEffectCatalog { get; } = [];

    public IReadOnlyList<TransitionPresetVm> AllTransitionVms { get; }
    public IReadOnlyList<TextTemplateVm> AllTextTemplateVms { get; }
    public IReadOnlyList<EffectCatalogItemVm> AllEffectCatalogVms { get; }
    public IReadOnlyList<LutPresetVm> BuiltInLutPresets { get; }
    public IReadOnlyList<PhotoFilterVm> PhotoFilters { get; }

    public IReadOnlyList<string> InstalledFonts { get; }
    public IReadOnlyList<BlendModeKind> AllBlendModes { get; } = Enum.GetValues<BlendModeKind>();
    public IReadOnlyList<TransitionType> AllTransitions { get; } = Enum.GetValues<TransitionType>();
    public IReadOnlyList<TextAnimationKind> AllTextAnimations { get; } = Enum.GetValues<TextAnimationKind>();
    public IReadOnlyList<ExportFormat> AllExportFormats { get; } = Enum.GetValues<ExportFormat>();
    public IReadOnlyList<VideoScopeMode> AllScopeModes { get; } = Enum.GetValues<VideoScopeMode>();
    public IReadOnlyList<SpeedRampPreset> AllSpeedRamps { get; } = Enum.GetValues<SpeedRampPreset>();

    public IReadOnlyList<string> TransitionCategories { get; } =
        ["Toutes", "Tendances", "Basique", "Caméra", "Lumière", "Flou", "Glitch", "Formes", "Distorsion"];

    public IReadOnlyList<string> TextCategories { get; } = ["Tous", "Titres", "Cinéma & Luxe", "Sous-titres", "Manuscrit & Vlog", "Gaming & Techno", "Bandeaux", "Animés"];
    public IReadOnlyList<string> EffectCategories { get; } = ["Tous", "Flous & Optique", "Rétro & Pellicule", "Glitch & Distorsion", "Lumière & Art"];

    public IReadOnlyList<double> AllFpsOptions { get; } = [24.0, 25.0, 30.0, 50.0, 60.0];
    public IReadOnlyList<string> ProjectModes { get; } = ["Video", "Photo", "Color"];

    public IReadOnlyList<AspectRatioOptionVm> AspectRatioOptions { get; } =
        Enum.GetValues<AspectRatioPreset>()
            .Select(p => { var (_, _, lbl) = MediaFormats.GetResolution(p); return new AspectRatioOptionVm(p, lbl, MediaFormats.GetRatioTag(p)); })
            .ToList();

    public IReadOnlyList<PreviewQualityOptionVm> PreviewQualityOptions { get; } =
    [
        new(PreviewQuality.Quarter, "Aperçu Rapide 4K"),
        new(PreviewQuality.Half, "Aperçu Équilibré"),
        new(PreviewQuality.Full, "Pleine Résolution")
    ];

    public IReadOnlyList<MotionPresetVm> MotionPresets { get; } =
    [
        new(MotionPreset.None, "Statique"),
        new(MotionPreset.FadeInOut, "Fondu Entrée / Sortie"),
        new(MotionPreset.PopUp, "Pop Up Entrée"),
        new(MotionPreset.PopDown, "Pop Down Zoom"),
        new(MotionPreset.KenBurnsZoomIn, "Zoom Avant (Ken Burns +)"),
        new(MotionPreset.KenBurnsZoomOut, "Zoom Arrière (Ken Burns -)"),
        new(MotionPreset.MiniZoom, "Mini Zoom Subtil"),
        new(MotionPreset.SlideInLeft, "Glisser Gauche"),
        new(MotionPreset.SlideInRight, "Glisser Droite"),
        new(MotionPreset.SlideInUp, "Glisser Haut"),
        new(MotionPreset.SlideInDown, "Glisser Bas"),
        new(MotionPreset.PanLeft, "Travelling Gauche"),
        new(MotionPreset.PanRight, "Travelling Droite"),
        new(MotionPreset.SpinIn, "Rotation Entrée"),
        new(MotionPreset.SpinOut, "Rotation Sortie"),
        new(MotionPreset.FlipHorizontal, "Flip Horizontal"),
        new(MotionPreset.FlipVertical, "Flip Vertical"),
        new(MotionPreset.SwingTop, "Bascule Haut"),
        new(MotionPreset.SwingBottom, "Bascule Bas"),
        new(MotionPreset.DropIn, "Chute Gravité"),
        new(MotionPreset.BounceIn, "Rebond Entrée"),
        new(MotionPreset.ElasticIn, "Élastique Entrée"),
        new(MotionPreset.FoldIn, "Dépliage Vertical"),
        new(MotionPreset.ExpandIn, "Expansion Horizontale"),
        new(MotionPreset.RollIn, "Roulade Entrée"),
        new(MotionPreset.PulseBeat, "Battement (Pulse)"),
        new(MotionPreset.Heartbeat, "Cœur (Heartbeat)"),
        new(MotionPreset.HandheldShake, "Caméra Épaule"),
        new(MotionPreset.Earthquake, "Séisme Fort"),
        new(MotionPreset.Wiggle, "Dandinement (Wiggle)"),
        new(MotionPreset.FloatSmooth, "Flottement Doux"),
        new(MotionPreset.Levitate, "Lévitation 3D"),
        new(MotionPreset.Pendulum, "Pendule"),
        new(MotionPreset.SwingLoop, "Balancier Boucle"),
        new(MotionPreset.SpinLoop, "Rotation Continue"),
        new(MotionPreset.WaveMotion, "Vague Fluide"),
        new(MotionPreset.JellySquash, "Gelée Élastique"),
        new(MotionPreset.BounceLoop, "Rebond Continu"),
        new(MotionPreset.BlinkPulse, "Clignotement"),
        new(MotionPreset.FlashPop, "Flash Rythmé"),
        new(MotionPreset.JitterMicro, "Micro Jitter"),
        new(MotionPreset.RockSway, "Balancement Rock")
    ];

    public IReadOnlyList<HslBandVm> HslBandCatalog { get; } =
    [
        new(HslColorBand.Reds, "Rouges", "#EF4444"),
        new(HslColorBand.Yellows, "Jaunes", "#EAB308"),
        new(HslColorBand.Greens, "Verts", "#22C55E"),
        new(HslColorBand.Cyans, "Cyans", "#06B6D4"),
        new(HslColorBand.Blues, "Bleus", "#3B82F6"),
        new(HslColorBand.Magentas, "Magentas", "#D946EF")
    ];

    public IReadOnlyList<ExportPresetVm> ExportPresets { get; } =
    [
        new("YouTube / Web 1080p", "MP4 H.264 • 1920×1080 • 30fps", ExportFormat.Mp4, 1920, 1080, 30, 18000, "libx264"),
        new("Master Cinéma 4K", "MOV ProRes 422 • 3840×2160 • 24fps", ExportFormat.Mov, 3840, 2160, 24, 120000, "prores_ks"),
        new("TikTok / Reels 9:16", "MP4 H.264 • 1080×1920 • 60fps", ExportFormat.Mp4, 1080, 1920, 60, 20000, "libx264"),
        new("WebM Haute Compression", "WebM VP9 • 1920×1080 • 30fps", ExportFormat.WebM, 1920, 1080, 30, 10000, "libvpx-vp9"),
        new("Séquence PNG Sans Perte", "Images PNG transparentes", ExportFormat.PngSequence, 1920, 1080, 30, 0, "png"),
        new("Photo PNG HD", "Image PNG sans perte", ExportFormat.Png, 1920, 1080, 30, 0, "png"),
        new("Photo JPEG Web", "JPEG haute qualité 95%", ExportFormat.Jpeg, 1920, 1080, 30, 0, "jpeg")
    ];

    public bool ShowEmptyTimelinePrompt => IsTimelineEmpty && !IsSourceMonitorPreviewActive;

    public bool IsEditWorkspace => ActiveWorkspace == WorkspaceTab.Edit;
    public bool IsPhotoWorkspace => ActiveWorkspace == WorkspaceTab.Photo;
    public bool IsColorWorkspace => ActiveWorkspace == WorkspaceTab.Color;
    public bool IsEffectsWorkspace => ActiveWorkspace == WorkspaceTab.Effects;
    public bool IsWebcamWorkspace => ActiveWorkspace == WorkspaceTab.Webcam;
    public bool IsHardwareSyncWorkspace => ActiveWorkspace == WorkspaceTab.HardwareSync;
    public bool IsExportWorkspace => ActiveWorkspace == WorkspaceTab.Export;
    public bool IsAudioWorkspace => ActiveWorkspace == WorkspaceTab.Audio;
    public bool IsComposerWorkspace => ActiveWorkspace == WorkspaceTab.Composer;
    public bool IsPhotoCropMode => ActiveWorkspace == WorkspaceTab.Photo && PhotoTool == PhotoToolMode.Crop;
    public bool IsPhotoInteractionEnabled => ActiveWorkspace == WorkspaceTab.Photo && PhotoTool != PhotoToolMode.Select;
    public bool IsPhotoMoveToolActive => PhotoTool == PhotoToolMode.Select;
    public bool IsPhotoTransformOverlayActive => ActiveWorkspace == WorkspaceTab.Photo && PhotoTool == PhotoToolMode.Select && !IsPhotoBlank;
    public bool IsEditTransformOverlayActive => ActiveWorkspace == WorkspaceTab.Edit && ShowTransformGizmo && HasSelectedClip;
    public bool IsStudioHeaderVisible => !IsWelcomeHubOpen;
    public string PlayPauseIcon => IsPlaying ? "pause" : "play";
    public bool IsSelectToolActive => TimelineTool == TimelineToolMode.Select;
    public bool IsRazorToolActive => TimelineTool == TimelineToolMode.Razor;
    public bool IsBrushToolActive => PhotoTool == PhotoToolMode.Brush;
    public bool IsEraserToolActive => PhotoTool == PhotoToolMode.Eraser;
    public bool IsMaskToolActive => PhotoTool == PhotoToolMode.MaskBrush;
    public bool IsCropToolActive => PhotoTool == PhotoToolMode.Crop;

    public StudioViewModel()
    {
        _workspaceConfig = AppWorkspaceConfig.LoadOrDefault();
        PresetDirectoryInitializer.EnsureInitialized(_workspaceConfig);
        BaseDraftsFolder = _workspaceConfig.BaseDraftsFolder;
        PresetsFolder = _workspaceConfig.PresetsFolder;
        IsFirstRunFolderPromptVisible = !_workspaceConfig.WorkspaceConfigured;
        AutoClearCache = _workspaceConfig.AutoClearCache;
        AutoSaveIntervalSeconds = _workspaceConfig.AutoSaveIntervalSeconds;

        TextOverlayRenderer.LoadCustomFontsFromDirectory(Path.Combine(PresetsFolder, "Fonts"));
        GlTransitionsSksl.ExportStarterCustomShaders(Path.Combine(PresetsFolder, "Transitions"));
        GlTransitionsSksl.LoadCustomTransitionsFromDirectory(Path.Combine(PresetsFolder, "Transitions"));

        // Start cleanly with an EMPTY project (0 clips, 0 demo media)
        Session = new StudioSession(new RenderingExportService(_compositor), StudioSession.CreateEmptyProject("Sans titre"));
        Session.ProjectChanged += (_, ev) =>
        {
            RefreshAllFromSession(ev.CommandId);
            RenderCurrentFrame();
        };

        InstalledFonts = TextOverlayRenderer.GetInstalledFontFamilies();
        foreach (var dev in WebcamCaptureService.ListDevices())
            WebcamDevices.Add(dev);
        SelectedWebcamDevice = WebcamDevices.FirstOrDefault();

        AllTransitionVms = GlTransitionsSksl.Catalog
            .Select(e => new TransitionPresetVm(e.Type, e.DisplayName, e.Category))
            .ToList();

        AllTextTemplateVms = TextStyleSettings.PresetCatalog
            .Select(p => new TextTemplateVm(p.Id, p.Name, p.Category))
            .ToList();

        AllEffectCatalogVms = Enum.GetValues<EffectType>()
            .Select(t => new EffectCatalogItemVm(t, EffectNode.GetDisplayName(t), EffectNode.GetCategory(t)))
            .ToList();

        var allLuts = BuiltInLuts.Catalog
            .Concat(BuiltInLuts.DiscoverExternalLuts(Path.Combine(PresetsFolder, "LUTs")))
            .Select(c => new LutPresetVm(c.Id, c.Name, c.Category, c.Description))
            .ToList();
        BuiltInLutPresets = allLuts;

        PhotoFilters = Enum.GetValues<PhotoFilterPreset>()
            .Select(p => new PhotoFilterVm(p, PhotoFilterPresets.GetDisplayName(p)))
            .ToList();

        _webcam.FrameCaptured += OnWebcamRawFrame;
        _webcam.StatusChanged += msg => Dispatcher.UIThread.Post(() => WebcamStatus = msg);

        WireHardwareBridges();

        _playbackTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _playbackTimer.Tick += (_, _) => OnPlaybackTick();

        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(15, AutoSaveIntervalSeconds)) };
        _autoSaveTimer.Tick += (_, _) => AutoSaveActiveProject();
        _autoSaveTimer.Start();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); IsToastVisible = false; };

        CommandCount = Session.Registry.GetAllDescriptors().Count;
        FfmpegStatusText = FfmpegBridge.IsFfmpegAvailable
            ? "FFmpeg prêt (MP4/MOV/WebM)"
            : FfmpegBridge.IsNativeMacVideoAvailable
                ? "Moteur Vidéo macOS (AVFoundation)"
                : "Export PNG/JPEG natif (FFmpeg absent)";

        ExportOutputPath = Session.Project.ExportSettings.OutputPath;
        InitializeV8Systems();
        RefreshDraftProjects();
        RefreshMidiDevices();
        RefreshFilteredGalleries();
        RefreshCommandFilter();
        RefreshAllFromSession();
        RenderCurrentFrame();
    }

    private void EnsureThumbnailsForContext()
    {
        if (IsWelcomeHubOpen) return;

        if (ActiveWorkspace == WorkspaceTab.Photo)
            LoadGroupOnce(ref _photoFiltersLoaded, () =>
            {
                foreach (var pf in PhotoFilters)
                {
                    if (_disposed) return;
                    PostBitmap(ThumbnailPreviewGenerator.RenderPhotoFilterThumbnailPng(pf.Preset, _compositor), bmp => pf.Thumbnail = bmp);
                    Thread.Sleep(5);
                }
            });

        if (ActiveWorkspace == WorkspaceTab.Color || (ActiveWorkspace == WorkspaceTab.Edit && EditDrawerTabIndex == 3))
            LoadGroupOnce(ref _lutsLoaded, () =>
            {
                foreach (var lut in BuiltInLutPresets)
                {
                    if (_disposed) return;
                    PostBitmap(ThumbnailPreviewGenerator.RenderLutThumbnailPng(lut.Id, _compositor), bmp => lut.Thumbnail = bmp);
                    Thread.Sleep(5);
                }
            });

        if (ActiveWorkspace == WorkspaceTab.Edit && EditDrawerTabIndex == 1)
            LoadGroupOnce(ref _textThumbsLoaded, () =>
            {
                foreach (var txt in AllTextTemplateVms)
                {
                    if (_disposed) return;
                    PostBitmap(ThumbnailPreviewGenerator.RenderTextPresetThumbnailPng(txt.PresetId), bmp => txt.Thumbnail = bmp);
                    Thread.Sleep(5);
                }
            });

        if (ActiveWorkspace == WorkspaceTab.Edit && EditDrawerTabIndex == 2)
            LoadGroupOnce(ref _transitionThumbsLoaded, () =>
            {
                foreach (var tr in AllTransitionVms)
                {
                    if (_disposed) return;
                    PostBitmap(ThumbnailPreviewGenerator.RenderTransitionThumbnailPng(tr.Type), bmp => tr.Thumbnail = bmp);
                    Thread.Sleep(4);
                }
            });

        if (ActiveWorkspace == WorkspaceTab.Effects || (ActiveWorkspace == WorkspaceTab.Edit && EditDrawerTabIndex == 4))
            LoadGroupOnce(ref _effectThumbsLoaded, () =>
            {
                foreach (var fx in AllEffectCatalogVms)
                {
                    if (_disposed) return;
                    PostBitmap(ThumbnailPreviewGenerator.RenderEffectThumbnailPng(fx.Type), bmp => fx.Thumbnail = bmp);
                    Thread.Sleep(5);
                }
            });

        EnsureV8Thumbnails();
    }

    private static void LoadGroupOnce(ref int flag, Action work)
    {
        if (Interlocked.CompareExchange(ref flag, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try { work(); } catch { }
        });
    }

    private static void PostBitmap(byte[] pngBytes, Action<Bitmap> assign)
    {
        Dispatcher.UIThread.Post(() =>
        {
            using var ms = new MemoryStream(pngBytes);
            assign(new Bitmap(ms));
        }, DispatcherPriority.Background);
    }

    partial void OnIsWelcomeHubOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(IsStudioHeaderVisible));
        if (!value) EnsureThumbnailsForContext();
    }

    partial void OnIsPlayingChanged(bool value) => OnPropertyChanged(nameof(PlayPauseIcon));

    partial void OnTimelineToolChanged(TimelineToolMode value)
    {
        OnPropertyChanged(nameof(IsSelectToolActive));
        OnPropertyChanged(nameof(IsRazorToolActive));
    }

    partial void OnEditDrawerTabIndexChanged(int value) => EnsureThumbnailsForContext();

    partial void OnActiveWorkspaceChanged(WorkspaceTab value)
    {
        OnPropertyChanged(nameof(IsEditWorkspace));
        OnPropertyChanged(nameof(IsPhotoWorkspace));
        OnPropertyChanged(nameof(IsColorWorkspace));
        OnPropertyChanged(nameof(IsEffectsWorkspace));
        OnPropertyChanged(nameof(IsWebcamWorkspace));
        OnPropertyChanged(nameof(IsHardwareSyncWorkspace));
        OnPropertyChanged(nameof(IsExportWorkspace));
        OnPropertyChanged(nameof(IsAudioWorkspace));
        OnPropertyChanged(nameof(IsComposerWorkspace));
        OnPropertyChanged(nameof(IsPhotoCropMode));
        OnPropertyChanged(nameof(IsPhotoInteractionEnabled));
        OnPropertyChanged(nameof(IsPhotoTransformOverlayActive));
        OnPropertyChanged(nameof(IsEditTransformOverlayActive));

        if (value == WorkspaceTab.Photo) ColorTargetIndex = 2;
        else if (ColorTargetIndex == 2) ColorTargetIndex = 0;

        if (value != WorkspaceTab.Webcam && IsWebcamActive) StopWebcam();

        // V9 Resource Governor: release idle heavy module buffers on workspace switch
        OnWorkspaceSwitchedResourceGuard(value);

        EnsureThumbnailsForContext();
        SyncEffectsList();
        SyncColorDeck();
        RenderCurrentFrame();
    }

    partial void OnSelectedAspectIndexChanged(int value)
    {
        if (_suppressSync || value < 0 || value >= AspectRatioOptions.Count) return;
        Exec("timeline.set_aspect_ratio", new { preset = AspectRatioOptions[value].Preset.ToString() });
    }

    partial void OnSelectedQualityIndexChanged(int value)
    {
        if (_suppressSync || value < 0 || value >= PreviewQualityOptions.Count) return;
        Exec("timeline.set_preview_quality", new { quality = PreviewQualityOptions[value].Quality.ToString() });
    }

    partial void OnSelectedTransitionCategoryChanged(string value) => RefreshFilteredGalleries();
    partial void OnTransitionSearchQueryChanged(string value) => RefreshFilteredGalleries();
    partial void OnSelectedTextCategoryChanged(string value) => RefreshFilteredGalleries();
    partial void OnSelectedEffectCategoryChanged(string value) => RefreshFilteredGalleries();
    partial void OnPhotoToolChanged(PhotoToolMode value)
    {
        OnPropertyChanged(nameof(IsPhotoCropMode));
        OnPropertyChanged(nameof(IsPhotoInteractionEnabled));
        OnPropertyChanged(nameof(IsPhotoMoveToolActive));
        OnPropertyChanged(nameof(IsPhotoTransformOverlayActive));
        OnPropertyChanged(nameof(IsBrushToolActive));
        OnPropertyChanged(nameof(IsEraserToolActive));
        OnPropertyChanged(nameof(IsMaskToolActive));
        OnPropertyChanged(nameof(IsCropToolActive));
    }
    partial void OnShowTransformGizmoChanged(bool value) => OnPropertyChanged(nameof(IsEditTransformOverlayActive));
    partial void OnHasSelectedClipChanged(bool value) => OnPropertyChanged(nameof(IsEditTransformOverlayActive));
    partial void OnIsPhotoBlankChanged(bool value) => OnPropertyChanged(nameof(IsPhotoTransformOverlayActive));
    partial void OnShowSplitComparisonChanged(bool value) => RenderCurrentFrame();
    partial void OnSplitPositionChanged(float value) => RenderCurrentFrame();
    partial void OnColorTargetIndexChanged(int value) => SyncColorDeck();
    partial void OnSelectedHslBandIndexChanged(int value) => SyncSelectedHslBand();
    partial void OnSelectedCurveChannelIndexChanged(int value) => ColorDeckSynced?.Invoke(this, GetTargetColorGrade());
    partial void OnCommandSearchQueryChanged(string value) => RefreshCommandFilter();
    partial void OnProjectSearchQueryChanged(string value) => RefreshDraftProjects();
    partial void OnShowTrashProjectsChanged(bool value) => RefreshDraftProjects();

    private void RefreshFilteredGalleries()
    {
        FilteredTransitions.Clear();
        string q = TransitionSearchQuery.Trim();
        foreach (var tr in AllTransitionVms)
        {
            bool catOk = SelectedTransitionCategory == "Toutes" || tr.Category.Equals(SelectedTransitionCategory, StringComparison.OrdinalIgnoreCase);
            bool qOk = string.IsNullOrEmpty(q) || tr.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase);
            if (catOk && qOk) FilteredTransitions.Add(tr);
        }

        FilteredTextTemplates.Clear();
        string tq = TextSearchQuery.Trim();
        foreach (var t in AllTextTemplateVms)
        {
            bool catOk = SelectedTextCategory == "Tous" || t.Category.Equals(SelectedTextCategory, StringComparison.OrdinalIgnoreCase);
            bool qOk = string.IsNullOrEmpty(tq) || t.DisplayName.Contains(tq, StringComparison.OrdinalIgnoreCase);
            if (catOk && qOk) FilteredTextTemplates.Add(t);
        }

        FilteredEffectCatalog.Clear();
        string eq = EffectSearchQuery.Trim();
        foreach (var fx in AllEffectCatalogVms)
        {
            bool catOk = SelectedEffectCategory == "Tous" || fx.Category.Equals(SelectedEffectCategory, StringComparison.OrdinalIgnoreCase);
            bool qOk = string.IsNullOrEmpty(eq) || fx.DisplayName.Contains(eq, StringComparison.OrdinalIgnoreCase);
            if (catOk && qOk) FilteredEffectCatalog.Add(fx);
        }
    }

    private void RefreshCommandFilter()
    {
        FilteredCommands.Clear();
        string q = CommandSearchQuery.Trim();
        foreach (var cmd in Session.Registry.GetAllDescriptors())
        {
            if (string.IsNullOrEmpty(q) ||
                cmd.Id.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                cmd.Description.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredCommands.Add(new CommandCatalogItemVm(cmd.Id, cmd.Category, cmd.Description, cmd.InputJsonSchema));
            }
        }
    }

    private void RefreshAllFromSession(string? commandId = null)
    {
        _suppressSync = true;
        try
        {
            var p = Session.Project;
            ProjectTitle = p.Name;
            CanUndo = Session.CanUndo;
            CanRedo = Session.CanRedo;
            TimecodeDisplay = RationalTime.FormatSecondsAsTimecode(p.Timeline.PlayheadSeconds, p.Timeline.Fps);
            TotalDurationDisplay = RationalTime.FormatSecondsAsTimecode(p.Timeline.TotalDurationSeconds, p.Timeline.Fps);
            ProjectResolutionLabel = $"{p.Timeline.Width} × {p.Timeline.Height}";
            ProjectWidth = p.Timeline.Width;
            ProjectHeight = p.Timeline.Height;
            ProjectFpsLabel = $"{p.Timeline.Fps:F2} fps";
            ProjectRatioTag = MediaFormats.GetRatioTag(p.Timeline.AspectRatio);
            ExportWidth = p.Timeline.Width;
            ExportHeight = p.Timeline.Height;
            IsTimelineEmpty = p.Timeline.Tracks.Sum(t => t.Clips.Count) == 0;
            OnPropertyChanged(nameof(ShowEmptyTimelinePrompt));

            for (int i = 0; i < AspectRatioOptions.Count; i++)
                if (AspectRatioOptions[i].Preset == p.Timeline.AspectRatio) { SelectedAspectIndex = i; break; }

            for (int i = 0; i < PreviewQualityOptions.Count; i++)
                if (PreviewQualityOptions[i].Quality == p.Timeline.PreviewQuality) { SelectedQualityIndex = i; break; }

            string mediaSig = string.Join("|", p.MediaBin.Select(m => $"{m.Id}:{m.FilePath}"));
            if (!string.Equals(mediaSig, _lastMediaSignature, StringComparison.Ordinal))
            {
                _lastMediaSignature = mediaSig;
                MediaItems.Clear();
                foreach (var m in p.MediaBin)
                {
                    var item = new MediaItemVm
                    {
                        Id = m.Id,
                        Name = m.Name,
                        Subtitle = $"{m.Width}×{m.Height} • {m.DurationSeconds:F1}s",
                        DurationLabel = m.Kind switch
                        {
                            MediaKind.Image => "PHOTO",
                            MediaKind.Audio => $"♪ {TimeSpan.FromSeconds(Math.Max(0, m.DurationSeconds)):mm\\:ss}",
                            _ => $"▶ {TimeSpan.FromSeconds(Math.Max(0, m.DurationSeconds)):mm\\:ss}"
                        },
                        Kind = m.Kind
                    };
                    MediaItems.Add(item);
                    var mCopy = m;
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            var bytes = ThumbnailPreviewGenerator.RenderMediaThumbnailPng(mCopy);
                            PostBitmap(bytes, bmp => item.Thumbnail = bmp);
                        }
                        catch { }
                    });
                }
            }
            IsMediaBinEmpty = MediaItems.Count == 0;

            var clip = p.Timeline.FindClip(p.Timeline.SelectedClipId, out _);
            HasSelectedClip = clip != null;
            if (clip != null)
            {
                SelectedClipName = clip.Name;
                IsTextClipSelected = clip.TextStyle != null;
                ClipPosX = clip.Transform.PositionX;
                ClipPosY = clip.Transform.PositionY;
                ClipScaleX = clip.Transform.ScaleX;
                ClipScaleY = clip.Transform.ScaleY;
                ClipRotation = clip.Transform.RotationDeg;
                ClipOpacity = clip.Transform.Opacity;
                ClipSpeed = clip.Speed;
                ClipReversed = clip.Reversed;
                ClipSpeedRamp = clip.SpeedRamp;
                ClipVolume = clip.Volume;
                ClipAudioPan = clip.AudioPan;
                MasterAudioVolume = p.Timeline.MasterVolume;
                ClipAudioFadeIn = clip.AudioFadeInSec;
                ClipAudioFadeOut = clip.AudioFadeOutSec;
                ClipMuted = clip.Muted;
                ClipBlendMode = clip.Transform.BlendMode;
                ClipTransitionIn = clip.TransitionIn.Type;
                ClipTransitionOut = clip.TransitionOut.Type;

                if (clip.TextStyle != null && ActiveWorkspace == WorkspaceTab.Edit)
                    LoadTextStyleFields(clip.TextStyle);
            }
            else
            {
                SelectedClipName = "Aucun clip";
                IsTextClipSelected = false;
            }

            PhotoLayers.Clear();
            var doc = p.GetActivePhotoDocument();
            if (doc != null)
            {
                IsPhotoBlank = !doc.Layers.Any(l =>
                    !string.IsNullOrWhiteSpace(l.SourceFilePath)
                    || !string.IsNullOrWhiteSpace(l.ProceduralPreset)
                    || l.Kind == PhotoLayerKind.Text
                    || l.Strokes.Count > 0);
                for (int i = doc.Layers.Count - 1; i >= 0; i--)
                {
                    var l = doc.Layers[i];
                    PhotoLayers.Add(new PhotoLayerItemVm
                    {
                        Id = l.Id,
                        Name = l.Name,
                        KindLabel = l.Kind.ToString().ToUpperInvariant(),
                        Visible = l.Visible,
                        HasMask = l.HasMask && l.MaskEnabled,
                        Opacity = l.Opacity,
                        BlendMode = l.BlendMode,
                        IsActive = l.Id == doc.ActiveLayerId
                    });
                }

                var activeLayer = doc.GetActiveLayer();
                if (activeLayer != null)
                {
                    ActiveLayerName = activeLayer.Name;
                    ActiveLayerOpacity = activeLayer.Opacity;
                    ActiveLayerBlendMode = activeLayer.BlendMode;
                    ActiveLayerOffsetX = activeLayer.OffsetX;
                    ActiveLayerOffsetY = activeLayer.OffsetY;
                    ActiveLayerScaleX = activeLayer.ScaleX;
                    ActiveLayerScaleY = activeLayer.ScaleY;
                    ActiveLayerRotation = activeLayer.RotationDeg;
                    IsTextLayerSelected = activeLayer.Kind == PhotoLayerKind.Text;
                    if (IsTextLayerSelected && ActiveWorkspace == WorkspaceTab.Photo)
                    {
                        var ts = activeLayer.TextStyle ?? new TextStyleSettings
                        {
                            Text = activeLayer.TextContent,
                            FontFamily = activeLayer.FontFamily,
                            FontSize = activeLayer.FontSize,
                            FillColorHex = activeLayer.TextColorHex,
                            Animation = TextAnimationKind.None
                        };
                        LoadTextStyleFields(ts);
                    }
                }
            }

            SyncColorDeck();
            SyncV9ColorAndFilterStack(GetTargetColorGrade(), Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _));
            if (!string.Equals(commandId, "effect.set_param", StringComparison.OrdinalIgnoreCase))
                SyncEffectsList();
            TimelineUpdated?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _suppressSync = false;
        }
    }

    private void LoadTextStyleFields(TextStyleSettings ts)
    {
        TextEditContent = ts.Text;
        TextFontFamily = ts.FontFamily;
        TextFontSize = ts.FontSize;
        TextBold = ts.Bold;
        TextItalic = ts.Italic;
        TextFillColor = ts.FillColorHex;
        TextStrokeColor = ts.StrokeColorHex;
        TextStrokeWidth = ts.StrokeWidth;
        TextBoxEnabled = ts.BoxEnabled;
        TextAnimation = ts.Animation;
    }

    private ColorGradeSettings GetTargetColorGrade()
    {
        if (ColorTargetIndex == 2)
            return Session.Project.GetActivePhotoDocument()?.MasterGrade ?? Session.Project.Timeline.MasterGrade;
        if (ColorTargetIndex == 0)
        {
            var clip = Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _);
            if (clip != null) return clip.ColorGrade;
        }
        return Session.Project.Timeline.MasterGrade;
    }

    private string GetTargetTypeString() => ColorTargetIndex switch
    {
        2 => "photo",
        1 => "master",
        _ => "clip"
    };

    private void SyncColorDeck()
    {
        bool prev = _suppressSync;
        _suppressSync = true;
        try
        {
            var g = GetTargetColorGrade();
            GradeBypassed = !g.Enabled;
            GradeExposure = g.Exposure;
            GradeContrast = g.Contrast;
            GradePivot = g.Pivot;
            GradeTemperature = g.Temperature;
            GradeTint = g.Tint;
            GradeHighlights = g.Highlights;
            GradeShadows = g.Shadows;
            GradeWhites = g.Whites;
            GradeBlacks = g.Blacks;
            GradeSaturation = g.Saturation;
            GradeVibrance = g.Vibrance;
            GradeVignette = g.VignetteAmount;
            GradeGrain = g.FilmGrainAmount;
            GradeHalation = g.HalationAmount;
            LutIntensity = g.LutIntensity;
            ActiveLutName = string.IsNullOrWhiteSpace(g.LutId)
                ? "Aucun filtre"
                : BuiltInLuts.Catalog.FirstOrDefault(c => c.Id == g.LutId)?.Name ?? Path.GetFileName(g.LutId);

            SyncSelectedHslBand();
            ColorDeckSynced?.Invoke(this, g);
        }
        finally
        {
            _suppressSync = prev;
        }
    }

    private void SyncSelectedHslBand()
    {
        bool prev = _suppressSync;
        _suppressSync = true;
        try
        {
            var g = GetTargetColorGrade();
            int idx = Math.Clamp(SelectedHslBandIndex, 0, 5);
            var b = g.HslBands[idx];
            HslHueShift = b.HueShiftDeg;
            HslSat = b.Saturation;
            HslLum = b.Luminance;
        }
        finally
        {
            _suppressSync = prev;
        }
    }

    private void SyncEffectsList()
    {
        ActiveEffects.Clear();
        List<EffectNode>? list = ActiveWorkspace == WorkspaceTab.Photo || ColorTargetIndex == 2
            ? Session.Project.GetActivePhotoDocument()?.Effects
            : Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _)?.Effects;

        if (list == null) return;
        double evalTime = Session.Project.Timeline.PlayheadSeconds;
        foreach (var node in list)
            ActiveEffects.Add(new EffectItemVm(this, node, evalTime));
    }

    public void RenderCurrentFrame()
    {
        if (_disposed) return;
        Interlocked.Exchange(ref _renderDirty, 1);
        if (Interlocked.CompareExchange(ref _renderRunning, 1, 0) != 0) return;

        _ = Task.Run(() =>
        {
            try
            {
                while (!_disposed && Interlocked.Exchange(ref _renderDirty, 0) != 0)
                {
                    bool showPhoto = ActiveWorkspace == WorkspaceTab.Photo || (ActiveWorkspace == WorkspaceTab.Color && ColorTargetIndex == 2);
                    bool splitComp = ShowSplitComparison;
                    float splitPos = SplitPosition;
                    bool needScopes = ActiveWorkspace == WorkspaceTab.Color;

                    ProjectDocument projectSnap;
                    lock (_renderStateLock)
                    {
                        projectSnap = Session.Project.Clone();
                    }

                    SKImage? rendered = null;
                    if (!showPhoto && IsSourceMonitorPreviewActive && _sourcePreviewImage != null)
                    {
                        rendered = SKImage.FromEncodedData(_sourcePreviewImage.Encode(SKEncodedImageFormat.Png, 85));
                    }
                    else if (showPhoto)
                    {
                        var doc = projectSnap.GetActivePhotoDocument();
                        if (doc == null) continue;
                        rendered = _compositor.RenderPhotoDocument(doc);
                        if (splitComp)
                        {
                            using var orig = _compositor.RenderPhotoDocument(doc, bypassGrade: true);
                            var split = SkiaFrameCompositor.RenderSplitComparison(rendered, orig, splitPos);
                            rendered.Dispose();
                            rendered = split;
                        }
                    }
                    else
                    {
                        double t = projectSnap.Timeline.PlayheadSeconds;
                        // Dynamic Playback Resolution: during active 60fps playback on Half quality, cap decode edge at 960px
                        // for 2x throughput (~1.9 MB/frame vs 3.7 MB/frame), then snap to full crisp resolution on Pause!
                        int? playW = null, playH = null;
                        if (IsPlaying && projectSnap.Timeline.PreviewQuality == PreviewQuality.Half)
                        {
                            var (dw, dh) = SkiaFrameCompositor.GetPreviewDimensions(projectSnap.Timeline);
                            if (Math.Max(dw, dh) > 960)
                            {
                                double sc = 960.0 / Math.Max(dw, dh);
                                playW = Math.Max(16, ((int)Math.Round(dw * sc)) & ~1);
                                playH = Math.Max(16, ((int)Math.Round(dh * sc)) & ~1);
                            }
                        }
                        rendered = _compositor.RenderTimelineFrame(projectSnap, t, playW, playH);
                        if (splitComp)
                        {
                            using var orig = _compositor.RenderTimelineFrame(projectSnap, t, playW, playH, bypassGrade: true);
                            var split = SkiaFrameCompositor.RenderSplitComparison(rendered, orig, splitPos);
                            rendered.Dispose();
                            rendered = split;
                        }
                    }

                    VideoScopeData? scopes = needScopes && rendered != null
                        ? VideoScopeAnalyzer.Analyze(rendered)
                        : null;

                    UpdateCachedPreviewAndDraftThumbnail(rendered, projectSnap);

                    // Keep a dedicated owned copy for pause-time AI/AutoColor/Save tools only when paused (0 copies at 60fps!)
                    SKImage? pausedCopy = null;
                    if (!IsPlaying && rendered != null)
                    {
                        var ci = new SKImageInfo(rendered.Width, rendered.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
                        using var cs = SKSurface.Create(ci);
                        cs.Canvas.DrawImage(rendered, 0, 0);
                        pausedCopy = cs.Snapshot();
                    }

                    var readyImg = rendered;
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_disposed)
                        {
                            readyImg?.Dispose();
                            pausedCopy?.Dispose();
                            return;
                        }
                        if (pausedCopy != null)
                        {
                            _latestFrame?.Dispose();
                            _latestFrame = pausedCopy;
                        }
                        FrameRendered?.Invoke(this, readyImg);
                        if (IsPlaying)
                        {
                            _fpsMeterFrames++;
                            double elapsedMs = _fpsMeterClock.ElapsedMilliseconds;
                            if (elapsedMs >= 500)
                            {
                                double liveFps = _fpsMeterFrames * 1000.0 / elapsedMs;
                                ProjectFpsLabel = $"{liveFps:F0} / {Session.Project.Timeline.Fps:F0} fps";
                                _fpsMeterFrames = 0;
                                _fpsMeterClock.Restart();
                            }
                        }
                        if (scopes != null)
                            ScopesUpdated?.Invoke(this, scopes);
                    }, DispatcherPriority.Render);
                }
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() => StatusMessage = $"Erreur rendu : {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _renderRunning, 0);
                if (!_disposed && Volatile.Read(ref _renderDirty) != 0)
                    RenderCurrentFrame();
            }
        });
    }

    private void OnPlaybackTick()
    {
        var tl = Session.Project.Timeline;
        double next = _playbackStartSec + _playbackClock.Elapsed.TotalSeconds;
        if (next >= tl.TotalDurationSeconds)
        {
            if (LoopPlayback)
            {
                next = 0;
                _playbackStartSec = 0;
                _playbackClock.Restart();
                FfmpegBridge.StopActiveVideoStream();
            }
            else
            {
                IsPlaying = false;
                _playbackTimer.Stop();
                _playbackClock.Stop();
                FfmpegBridge.StopActiveVideoStream();
                return;
            }
        }
        tl.PlayheadSeconds = next;
        TimecodeDisplay = RationalTime.FormatSecondsAsTimecode(next, tl.Fps);
        UpdateAudioMeters(next);
        PlayheadTicked?.Invoke(this, next);
        RenderCurrentFrame();
        if (_osc.IsRunning)
            _osc.SendFeedback("/opencraft/timecode", TimecodeDisplay);
    }

    private void UpdateAudioMeters(double timeSec)
    {
        var tl = Session.Project.Timeline;
        if (!IsPlaying)
        {
            AudioMeterLeft = 0f;
            AudioMeterRight = 0f;
            return;
        }

        float sumL = 0f, sumR = 0f;
        var mediaMap = Session.Project.MediaBin.ToDictionary(m => m.Id, StringComparer.OrdinalIgnoreCase);
        bool anySolo = tl.Tracks.Any(t => t.Solo);

        foreach (var track in tl.Tracks)
        {
            if (track.Muted || (anySolo && !track.Solo)) continue;
            foreach (var clip in track.Clips)
            {
                if (clip.Muted || timeSec < clip.StartSeconds || timeSec >= clip.EndSeconds) continue;
                if (!mediaMap.TryGetValue(clip.AssetId, out var asset) || !asset.HasAudio) continue;

                double local = timeSec - clip.StartSeconds;
                float fade = 1f;
                if (clip.AudioFadeInSec > 0.01 && local < clip.AudioFadeInSec) fade *= (float)(local / clip.AudioFadeInSec);
                if (clip.AudioFadeOutSec > 0.01 && clip.DurationSeconds - local < clip.AudioFadeOutSec)
                    fade *= (float)Math.Clamp((clip.DurationSeconds - local) / clip.AudioFadeOutSec, 0, 1);

                float peak = 0.42f;
                if (asset.AudioPeaks.Length > 0)
                {
                    int idx = Math.Clamp((int)((local / Math.Max(0.1, clip.DurationSeconds)) * asset.AudioPeaks.Length), 0, asset.AudioPeaks.Length - 1);
                    peak = asset.AudioPeaks[idx];
                }
                else
                {
                    peak = 0.35f + 0.28f * MathF.Abs(MathF.Sin((float)timeSec * 6.5f));
                }

                float amp = peak * clip.Volume * track.Volume * tl.MasterVolume * fade;
                float pan = Math.Clamp(clip.AudioPan + track.Pan, -1f, 1f);
                sumL += amp * (pan <= 0 ? 1f : 1f - pan * 0.7f);
                sumR += amp * (pan >= 0 ? 1f : 1f + pan * 0.7f);
            }
        }

        AudioMeterLeft = Math.Clamp(sumL, 0f, 1f);
        AudioMeterRight = Math.Clamp(sumR, 0f, 1f);
    }

    private void OnWebcamRawFrame(SKImage raw)
    {
        if (_disposed || Interlocked.CompareExchange(ref _webcamBusy, 1, 0) != 0) return;

        var info = new SKImageInfo(raw.Width, raw.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.DrawImage(raw, 0, 0);
        var copy = surface.Snapshot();

        _ = Task.Run(() =>
        {
            try
            {
                _latestWebcamRaw?.Dispose();
                _latestWebcamRaw = copy;
                RenderWebcamCompositeOffThread();
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _webcamBusy, 0);
            }
        });
    }

    private void RenderWebcamCompositeOffThread()
    {
        var src = _latestWebcamRaw;
        if (src == null || _disposed) return;

        var effects = new List<EffectNode>();
        if (WebcamChromaKeyEnabled)
        {
            var ck = EffectNode.CreateDefault(EffectType.ChromaKey);
            ck.Parameters["similarity"] = WebcamChromaSimilarity;
            effects.Add(ck);
        }
        if (WebcamPortraitGlowEnabled)
            effects.Add(EffectNode.CreateDefault(EffectType.PortraitGlow));

        var grade = new ColorGradeSettings { LutId = string.IsNullOrWhiteSpace(WebcamLutId) ? null : WebcamLutId, LutIntensity = 0.75f };
        using var fg = _compositor.ApplyColorGradeAndEffects(src, grade, effects, 0);

        SKImage finalImg;
        var info = new SKImageInfo(fg.Width, fg.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var surf = SKSurface.Create(info))
        {
            if (WebcamChromaKeyEnabled)
            {
                if (!string.IsNullOrWhiteSpace(WebcamBackgroundPreset) && File.Exists(WebcamBackgroundPreset))
                {
                    if (!string.Equals(_cachedWebcamBgPath, WebcamBackgroundPreset, StringComparison.OrdinalIgnoreCase))
                    {
                        _cachedWebcamBg?.Dispose();
                        using var fs = File.OpenRead(WebcamBackgroundPreset);
                        _cachedWebcamBg = SKImage.FromEncodedData(fs);
                        _cachedWebcamBgPath = WebcamBackgroundPreset;
                    }
                    if (_cachedWebcamBg != null)
                        surf.Canvas.DrawImage(_cachedWebcamBg, new SKRect(0, 0, fg.Width, fg.Height), new SKSamplingOptions(SKFilterMode.Linear));
                    else
                        surf.Canvas.Clear(new SKColor(18, 22, 30));
                }
                else
                {
                    surf.Canvas.Clear(new SKColor(18, 22, 30));
                }
                surf.Canvas.DrawImage(fg, new SKRect(0, 0, fg.Width, fg.Height), new SKSamplingOptions(SKFilterMode.Linear));
            }
            else
            {
                surf.Canvas.DrawImage(fg, 0, 0);
            }
            finalImg = surf.Snapshot();
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) { finalImg.Dispose(); return; }
            _latestWebcamGraded?.Dispose();
            _latestWebcamGraded = finalImg;
            WebcamFrameRendered?.Invoke(this, finalImg);
        }, DispatcherPriority.Render);
    }

    private void RenderWebcamComposite() => _ = Task.Run(RenderWebcamCompositeOffThread);

    private void Exec(string commandId, object? payload = null)
    {
        try
        {
            JsonElement? el = payload != null
                ? JsonSerializer.SerializeToElement(payload, ProjectSerializer.JsonOptions)
                : null;
            CommandResult res;
            lock (_renderStateLock)
            {
                res = Session.Execute(commandId, el);
            }
            StatusMessage = res.Message;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Erreur : {ex.Message}";
        }
    }

    // Live property hooks
    partial void OnClipPosXChanged(float value) { if (!_suppressSync) Exec("timeline.set_clip_transform", new { positionX = value }); }
    partial void OnClipPosYChanged(float value) { if (!_suppressSync) Exec("timeline.set_clip_transform", new { positionY = value }); }
    partial void OnClipScaleXChanged(float value) { if (!_suppressSync) Exec("timeline.set_clip_transform", new { scaleX = value }); }
    partial void OnClipScaleYChanged(float value) { if (!_suppressSync) Exec("timeline.set_clip_transform", new { scaleY = value }); }
    partial void OnClipRotationChanged(float value) { if (!_suppressSync) Exec("timeline.set_clip_transform", new { rotationDeg = value }); }
    partial void OnClipOpacityChanged(float value) { if (!_suppressSync) Exec("timeline.set_clip_transform", new { opacity = value }); }
    partial void OnClipSpeedChanged(double value) { if (!_suppressSync) Exec("timeline.set_clip_transform", new { speed = value }); }
    partial void OnClipSpeedRampChanged(SpeedRampPreset value) { if (!_suppressSync) Exec("timeline.set_speed_ramp", new { preset = value.ToString() }); }
    partial void OnClipReversedChanged(bool value) { if (!_suppressSync) Exec("timeline.toggle_reverse", new { reversed = value }); }
    partial void OnClipVolumeChanged(float value) { if (!_suppressSync) Exec("timeline.set_audio_props", new { volume = value }); }
    partial void OnClipAudioPanChanged(float value) { if (!_suppressSync) Exec("timeline.set_audio_props", new { pan = value }); }
    partial void OnMasterAudioVolumeChanged(float value) { if (!_suppressSync) Exec("timeline.set_track_mixer", new { masterVolume = value }); }
    partial void OnClipAudioFadeInChanged(double value) { if (!_suppressSync) Exec("timeline.set_audio_props", new { fadeInSec = value }); }
    partial void OnClipAudioFadeOutChanged(double value) { if (!_suppressSync) Exec("timeline.set_audio_props", new { fadeOutSec = value }); }
    partial void OnClipMutedChanged(bool value) { if (!_suppressSync) Exec("timeline.set_audio_props", new { muted = value }); }
    partial void OnClipBlendModeChanged(BlendModeKind value) { if (!_suppressSync) Exec("timeline.set_clip_transform", new { blendMode = value.ToString() }); }
    partial void OnClipTransitionInChanged(TransitionType value) { if (!_suppressSync) Exec("timeline.set_transition", new { edge = "in", type = value.ToString(), durationSeconds = 0.6 }); }
    partial void OnClipTransitionOutChanged(TransitionType value) { if (!_suppressSync) Exec("timeline.set_transition", new { edge = "out", type = value.ToString(), durationSeconds = 0.6 }); }

    private void CommitRichText()
    {
        if (_suppressSync) return;
        if (ActiveWorkspace == WorkspaceTab.Photo)
        {
            Exec("photo.set_rich_text", new
            {
                text = TextEditContent,
                fontFamily = TextFontFamily,
                fontSize = TextFontSize,
                bold = TextBold,
                italic = TextItalic,
                fillColorHex = TextFillColor,
                strokeColorHex = TextStrokeColor,
                strokeWidth = TextStrokeWidth,
                boxEnabled = TextBoxEnabled
            });
        }
        else if (IsTextClipSelected)
        {
            Exec("timeline.set_text_style", new
            {
                text = TextEditContent,
                fontFamily = TextFontFamily,
                fontSize = TextFontSize,
                bold = TextBold,
                italic = TextItalic,
                fillColorHex = TextFillColor,
                strokeColorHex = TextStrokeColor,
                strokeWidth = TextStrokeWidth,
                boxEnabled = TextBoxEnabled,
                animation = TextAnimation.ToString()
            });
        }
    }

    partial void OnTextEditContentChanged(string value) => CommitRichText();
    partial void OnTextFontFamilyChanged(string value) => CommitRichText();
    partial void OnTextFontSizeChanged(float value) => CommitRichText();
    partial void OnTextBoldChanged(bool value) => CommitRichText();
    partial void OnTextItalicChanged(bool value) => CommitRichText();
    partial void OnTextFillColorChanged(string value) => CommitRichText();
    partial void OnTextStrokeColorChanged(string value) => CommitRichText();
    partial void OnTextStrokeWidthChanged(float value) => CommitRichText();
    partial void OnTextBoxEnabledChanged(bool value) => CommitRichText();
    partial void OnTextAnimationChanged(TextAnimationKind value) => CommitRichText();

    partial void OnActiveLayerOpacityChanged(float value) { if (!_suppressSync) Exec("photo.set_layer_props", new { opacity = value }); }
    partial void OnActiveLayerBlendModeChanged(BlendModeKind value) { if (!_suppressSync) Exec("photo.set_layer_props", new { blendMode = value.ToString() }); }
    partial void OnActiveLayerOffsetXChanged(float value) { if (!_suppressSync) Exec("photo.set_layer_props", new { offsetX = value }); }
    partial void OnActiveLayerOffsetYChanged(float value) { if (!_suppressSync) Exec("photo.set_layer_props", new { offsetY = value }); }
    partial void OnActiveLayerScaleXChanged(float value) { if (!_suppressSync) Exec("photo.set_layer_props", new { scaleX = value }); }
    partial void OnActiveLayerScaleYChanged(float value) { if (!_suppressSync) Exec("photo.set_layer_props", new { scaleY = value }); }
    partial void OnActiveLayerRotationChanged(float value) { if (!_suppressSync) Exec("photo.set_layer_props", new { rotationDeg = value }); }

    public void ShowToast(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed) return;
            ToastMessage = message;
            IsToastVisible = true;
            _toastTimer.Stop();
            _toastTimer.Start();
        });
    }

    partial void OnGradeExposureChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), exposure = value }); }
    partial void OnGradeContrastChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), contrast = value }); }
    partial void OnGradePivotChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), pivot = value }); }
    partial void OnGradeTemperatureChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), temperature = value }); }
    partial void OnGradeTintChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), tint = value }); }
    partial void OnGradeHighlightsChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), highlights = value }); }
    partial void OnGradeShadowsChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), shadows = value }); }
    partial void OnGradeWhitesChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), whites = value }); }
    partial void OnGradeBlacksChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), blacks = value }); }
    partial void OnGradeSaturationChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), saturation = value }); }
    partial void OnGradeVibranceChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), vibrance = value }); }
    partial void OnGradeVignetteChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), vignetteAmount = value }); }
    partial void OnGradeGrainChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), filmGrainAmount = value }); }
    partial void OnGradeHalationChanged(float value) { if (!_suppressSync) Exec("color.set_primary", new { target = GetTargetTypeString(), halationAmount = value }); }
    partial void OnLutIntensityChanged(float value) { if (!_suppressSync) Exec("color.set_lut", new { target = GetTargetTypeString(), lutId = GetTargetColorGrade().LutId, intensity = value }); }

    partial void OnHslHueShiftChanged(float value) { if (!_suppressSync) Exec("color.set_hsl", new { target = GetTargetTypeString(), band = ((HslColorBand)SelectedHslBandIndex).ToString(), hueShiftDeg = value }); }
    partial void OnHslSatChanged(float value) { if (!_suppressSync) Exec("color.set_hsl", new { target = GetTargetTypeString(), band = ((HslColorBand)SelectedHslBandIndex).ToString(), saturation = value }); }
    partial void OnHslLumChanged(float value) { if (!_suppressSync) Exec("color.set_hsl", new { target = GetTargetTypeString(), band = ((HslColorBand)SelectedHslBandIndex).ToString(), luminance = value }); }

    // Hub, Modals & Navigation commands
    [RelayCommand] private void OpenWelcomeHub() { RefreshDraftProjects(); IsWelcomeHubOpen = true; }
    [RelayCommand] private void EnterStudioFromHub(WorkspaceTab tab) { IsWelcomeHubOpen = false; ActiveWorkspace = tab; }
    [RelayCommand] private void ToggleSettings() => IsSettingsOpen = !IsSettingsOpen;
    [RelayCommand] private void ToggleShortcuts() => IsShortcutsOpen = !IsShortcutsOpen;
    [RelayCommand] private void SelectSettingsTab(object? param) { if (int.TryParse(param?.ToString(), out int i)) SettingsTabIndex = i; }
    [RelayCommand] private void SelectRightInspectorTab(object? param) { if (int.TryParse(param?.ToString(), out int i)) RightInspectorTabIndex = i; }
    [RelayCommand] private void ClearMediaCache() { FfmpegBridge.ClearCache(); StatusMessage = "Cache mémoire vidé."; }

    [RelayCommand]
    private void OpenNewProjectDialog(WorkspaceTab? targetMode = null)
    {
        NewProjectName = $"Projet {DateTime.Now:MMdd_HHmm}";
        NewProjectAspectIndex = Math.Clamp(SelectedAspectIndex, 0, Math.Max(0, AspectRatioOptions.Count - 1));
        NewProjectMode = targetMode switch
        {
            WorkspaceTab.Photo => "Photo",
            WorkspaceTab.Color => "Color",
            _ => "Video"
        };
        IsNewProjectModalOpen = true;
    }

    [RelayCommand] private void CloseNewProjectModal() => IsNewProjectModalOpen = false;

    [RelayCommand]
    private void StartProjectWithFormat(AspectRatioPreset preset)
    {
        for (int i = 0; i < AspectRatioOptions.Count; i++)
            if (AspectRatioOptions[i].Preset == preset) { NewProjectAspectIndex = i; break; }
        NewProjectName = $"Projet {MediaFormats.GetRatioTag(preset)}";
        NewProjectMode = "Video";
        IsNewProjectModalOpen = true;
    }

    [RelayCommand]
    private void ConfirmCreateNewProject()
    {
        var aspect = NewProjectAspectIndex >= 0 && NewProjectAspectIndex < AspectRatioOptions.Count
            ? AspectRatioOptions[NewProjectAspectIndex].Preset
            : AspectRatioPreset.Landscape16x9;

        _workspaceConfig.WorkspaceConfigured = true;
        _workspaceConfig.Save();
        IsFirstRunFolderPromptVisible = false;

        var (doc, folder) = ProjectLibraryService.CreateProjectDraft(
            BaseDraftsFolder,
            NewProjectName,
            aspect,
            NewProjectFps,
            NewProjectMode);

        Session.ReplaceProject(doc, clearHistory: true);
        ExportOutputPath = doc.ExportSettings.OutputPath;
        IsNewProjectModalOpen = false;
        IsWelcomeHubOpen = false;
        ActiveWorkspace = NewProjectMode switch
        {
            "Photo" => WorkspaceTab.Photo,
            "Color" => WorkspaceTab.Color,
            _ => WorkspaceTab.Edit
        };
        RefreshDraftProjects();
        StatusMessage = $"Nouveau projet vierge créé dans '{folder}'.";
    }

    [RelayCommand] private void ToggleTrashView() => ShowTrashProjects = !ShowTrashProjects;

    [RelayCommand]
    private void RefreshDraftProjects()
    {
        string folder = BaseDraftsFolder;
        bool showTrash = ShowTrashProjects;
        string q = ProjectSearchQuery.Trim();
        if (string.IsNullOrWhiteSpace(folder)) return;

        _ = Task.Run(() =>
        {
            var all = ProjectLibraryService.ScanDrafts(folder);
            int activeCount = all.Count(d => !d.InTrash);
            int trashCount = all.Count(d => d.InTrash);
            var filtered = all
                .Where(d => d.InTrash == showTrash && (string.IsNullOrEmpty(q) || d.Name.Contains(q, StringComparison.OrdinalIgnoreCase)))
                .Select(d => new DraftProjectVm(d))
                .ToList();

            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed) return;
                DraftCountLabel = showTrash ? $"Corbeille ({trashCount})" : $"Projets ({activeCount})";
                FilteredDraftProjects.Clear();
                foreach (var item in filtered)
                    FilteredDraftProjects.Add(item);
                HasNoDraftProjects = FilteredDraftProjects.Count == 0;
            });
        });
    }

    [RelayCommand]
    private void OpenDraftProject(DraftProjectVm? item)
    {
        if (item == null || !File.Exists(item.ProjectFilePath)) return;
        OpenProjectFile(item.ProjectFilePath);
        ActiveWorkspace = item.Mode switch
        {
            "Photo" => WorkspaceTab.Photo,
            "Color" => WorkspaceTab.Color,
            _ => WorkspaceTab.Edit
        };
    }

    [RelayCommand]
    private void DuplicateDraftProject(DraftProjectVm? item)
    {
        if (item == null) return;
        ProjectLibraryService.DuplicateDraft(item.FolderPath, BaseDraftsFolder);
        RefreshDraftProjects();
        StatusMessage = $"Projet '{item.Name}' dupliqué.";
    }

    [RelayCommand]
    private void TrashDraftProject(DraftProjectVm? item)
    {
        if (item == null) return;
        ProjectLibraryService.MoveToTrash(item.FolderPath, BaseDraftsFolder);
        RefreshDraftProjects();
        StatusMessage = $"'{item.Name}' déplacé vers la corbeille.";
    }

    [RelayCommand]
    private void RestoreDraftProject(DraftProjectVm? item)
    {
        if (item == null) return;
        ProjectLibraryService.RestoreFromTrash(item.FolderPath, BaseDraftsFolder);
        RefreshDraftProjects();
        StatusMessage = $"'{item.Name}' restauré.";
    }

    [RelayCommand]
    private void DeleteDraftPermanently(DraftProjectVm? item)
    {
        if (item == null) return;
        ProjectLibraryService.DeleteDraftPermanently(item.FolderPath);
        RefreshDraftProjects();
        StatusMessage = $"'{item.Name}' supprimé définitivement.";
    }

    public void SetBaseDraftsFolderPath(string newFolder)
    {
        if (string.IsNullOrWhiteSpace(newFolder)) return;
        BaseDraftsFolder = newFolder;
        _workspaceConfig.BaseDraftsFolder = newFolder;
        _workspaceConfig.WorkspaceConfigured = true;
        _workspaceConfig.Save();
        PresetDirectoryInitializer.EnsureInitialized(_workspaceConfig);
        IsFirstRunFolderPromptVisible = false;
        RefreshDraftProjects();
        StatusMessage = $"Dossier des projets défini : {newFolder}";
    }

    [RelayCommand] private void ConfirmDefaultDraftsFolder() => SetBaseDraftsFolderPath(BaseDraftsFolder);

    private void AutoSaveActiveProject()
    {
        if (string.IsNullOrWhiteSpace(Session.Project.FilePath)) return;
        try
        {
            ProjectLibraryService.SaveDraft(Session.Project, ActiveWorkspace.ToString(), writeAutosaveBackup: true);
        }
        catch { }
    }

    [RelayCommand] private void OpenDraftsFolderInExplorer() => OpenFolderInOs(BaseDraftsFolder);
    [RelayCommand] private void OpenPresetsFolderInExplorer() => OpenFolderInOs(PresetsFolder);
    [RelayCommand] private void OpenFontsFolderInExplorer() => OpenFolderInOs(Path.Combine(PresetsFolder, "Fonts"));
    [RelayCommand] private void OpenLutsFolderInExplorer() => OpenFolderInOs(Path.Combine(PresetsFolder, "LUTs"));
    [RelayCommand] private void OpenTransitionsFolderInExplorer() => OpenFolderInOs(Path.Combine(PresetsFolder, "Transitions"));
    [RelayCommand] private void OpenHardwareProfilesFolder() => OpenFolderInOs(Path.Combine(PresetsFolder, "HardwareProfiles"));

    private static void OpenFolderInOs(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Directory.CreateDirectory(path);
        try
        {
            if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS()) Process.Start(new ProcessStartInfo("open", $"\"{path}\"") { UseShellExecute = true });
        }
        catch { }
    }

    [RelayCommand] private void OpenCleanFeed() => CleanFeedRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void SwitchWorkspace(WorkspaceTab tab)
    {
        IsWelcomeHubOpen = false;
        ActiveWorkspace = tab;
    }

    [RelayCommand] private void Undo() { var r = Session.Undo(); StatusMessage = r.Message; }
    [RelayCommand] private void Redo() { var r = Session.Redo(); StatusMessage = r.Message; }
    [RelayCommand] private void NewDemoProject() { Exec("project.new", new { name = "Projet Démo", withDemo = true }); IsWelcomeHubOpen = false; }
    [RelayCommand] private void ToggleCommandPalette() => IsCommandPaletteOpen = !IsCommandPaletteOpen;

    [RelayCommand]
    private void ExecutePaletteCommand(string commandId)
    {
        try
        {
            var res = Session.ExecuteJson(commandId, CommandJsonArgs);
            StatusMessage = res.Message;
            if (res.Success) IsCommandPaletteOpen = false;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Paramètres invalides : {ex.Message}";
        }
    }

    [RelayCommand]
    public void TogglePlayPause()
    {
        IsPlaying = !IsPlaying;
        if (IsPlaying)
        {
            _playbackStartSec = Session.Project.Timeline.PlayheadSeconds;
            _playbackClock.Restart();
            _playbackTimer.Start();
        }
        else
        {
            _playbackTimer.Stop();
            _playbackClock.Stop();
            FfmpegBridge.StopActiveVideoStream();
            ProjectFpsLabel = $"{Session.Project.Timeline.Fps:F2} fps";
            AudioMeterLeft = 0f;
            AudioMeterRight = 0f;
            RenderCurrentFrame();
        }
    }

    [RelayCommand]
    public void StepFrame(object? param)
    {
        if (int.TryParse(param?.ToString(), out int delta))
            StepFrameBy(delta);
    }

    public void StepFrameBy(int delta)
    {
        IsPlaying = false;
        _playbackTimer.Stop();
        double dt = delta / Math.Max(1.0, Session.Project.Timeline.Fps);
        ScrubTimeline(Math.Max(0, Session.Project.Timeline.PlayheadSeconds + dt));
    }

    [RelayCommand] private void SetTimelineTool(TimelineToolMode mode) => TimelineTool = mode;
    [RelayCommand] private void ToggleSnap() => SnapEnabled = !SnapEnabled;
    [RelayCommand] private void ZoomTimelineIn() => TimelineZoom = Math.Clamp(TimelineZoom * 1.25, 20.0, 400.0);
    [RelayCommand] private void ZoomTimelineOut() => TimelineZoom = Math.Clamp(TimelineZoom * 0.8, 20.0, 400.0);
    [RelayCommand] private void SplitSelectedClipAtPlayhead() => Exec("timeline.split_clip", new { });

    [RelayCommand]
    private void TrimSelectedLeft()
    {
        var clip = Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _);
        double t = Session.Project.Timeline.PlayheadSeconds;
        if (clip == null || t <= clip.StartSeconds || t >= clip.EndSeconds - 0.1) return;
        Exec("timeline.trim_clip", new { clipId = clip.Id, startSeconds = t, durationSeconds = clip.EndSeconds - t, sourceInSeconds = clip.SourceInSeconds + (t - clip.StartSeconds) });
    }

    [RelayCommand]
    private void TrimSelectedRight()
    {
        var clip = Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _);
        double t = Session.Project.Timeline.PlayheadSeconds;
        if (clip == null || t <= clip.StartSeconds + 0.1 || t >= clip.EndSeconds) return;
        Exec("timeline.trim_clip", new { clipId = clip.Id, durationSeconds = t - clip.StartSeconds });
    }

    [RelayCommand]
    private void DeleteSelectedClip()
    {
        if (!string.IsNullOrEmpty(Session.Project.Timeline.SelectedClipId))
        {
            Exec("timeline.delete_clip", new { clipId = Session.Project.Timeline.SelectedClipId });
            ShowToast("Clip supprimé");
        }
    }

    [RelayCommand]
    private void DuplicateSelectedClip()
    {
        if (!string.IsNullOrEmpty(Session.Project.Timeline.SelectedClipId))
        {
            Exec("timeline.duplicate_clip", new { clipId = Session.Project.Timeline.SelectedClipId });
            ShowToast("Clip dupliqué");
        }
    }

    [RelayCommand]
    private void RippleDeleteSelectedClip()
    {
        if (!string.IsNullOrEmpty(Session.Project.Timeline.SelectedClipId))
        {
            Exec("timeline.ripple_delete_clip", new { clipId = Session.Project.Timeline.SelectedClipId });
            ShowToast("Suppression propagée (Ripple)");
        }
    }

    [RelayCommand]
    private void InsertFreezeFrame()
    {
        if (!string.IsNullOrEmpty(Session.Project.Timeline.SelectedClipId))
        {
            Exec("timeline.freeze_frame", new { clipId = Session.Project.Timeline.SelectedClipId, freezeDurationSeconds = 2.0 });
            ShowToast("Arrêt sur image (2,0 s) inséré");
        }
    }

    [RelayCommand]
    private void ToggleReverseClip()
    {
        if (!string.IsNullOrEmpty(Session.Project.Timeline.SelectedClipId))
        {
            Exec("timeline.toggle_reverse", new { clipId = Session.Project.Timeline.SelectedClipId });
            ShowToast(ClipReversed ? "Lecture inversée activée" : "Lecture normale rétablie");
        }
    }

    [RelayCommand]
    private void AddTimelineMarker()
    {
        string[] palette = ["#00D1E0", "#F59E0B", "#F43F5E", "#10B981", "#8B5CF6"];
        string color = palette[Session.Project.Timeline.Markers.Count % palette.Length];
        Exec("timeline.add_marker", new { timeSeconds = Session.Project.Timeline.PlayheadSeconds, colorHex = color });
        ShowToast($"Marqueur posé ({TimecodeDisplay})");
    }

    [RelayCommand]
    private void JumpToNextMarker()
    {
        double cur = Session.Project.Timeline.PlayheadSeconds + 0.02;
        var next = Session.Project.Timeline.Markers.FirstOrDefault(m => m.TimeSeconds > cur);
        if (next != null) ScrubTimeline(next.TimeSeconds);
    }

    [RelayCommand]
    private void JumpToPrevMarker()
    {
        double cur = Session.Project.Timeline.PlayheadSeconds - 0.02;
        var prev = Session.Project.Timeline.Markers.LastOrDefault(m => m.TimeSeconds < cur);
        if (prev != null) ScrubTimeline(prev.TimeSeconds);
    }

    [RelayCommand]
    private void AddTransformKeyframe(string propertyName)
    {
        var clip = Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _);
        if (clip == null) return;
        double localT = Math.Max(0, Session.Project.Timeline.PlayheadSeconds - clip.StartSeconds);
        float val = propertyName switch
        {
            "positionX" => ClipPosX,
            "positionY" => ClipPosY,
            "scaleX" => ClipScaleX,
            "scaleY" => ClipScaleY,
            "rotationDeg" => ClipRotation,
            "opacity" => ClipOpacity,
            _ => 1f
        };
        Exec("timeline.set_keyframe", new { clipId = clip.Id, property = propertyName, timeSeconds = localT, value = val, easing = "EaseInOut" });
        ShowToast($"Image-clé « {propertyName} » posée ({localT:F2}s)");
    }

    [RelayCommand]
    private void CopySelectedGrade()
    {
        _copiedColorGrade = GetTargetColorGrade().Clone();
        HasCopiedColorGrade = true;
        ShowToast("Étalonnage copié");
    }

    [RelayCommand]
    private void PasteGradeToSelected()
    {
        if (_copiedColorGrade == null) return;
        var g = _copiedColorGrade;
        string target = GetTargetTypeString();
        Exec("color.set_primary", new
        {
            target,
            exposure = g.Exposure,
            contrast = g.Contrast,
            pivot = g.Pivot,
            temperature = g.Temperature,
            tint = g.Tint,
            highlights = g.Highlights,
            shadows = g.Shadows,
            whites = g.Whites,
            blacks = g.Blacks,
            saturation = g.Saturation,
            vibrance = g.Vibrance,
            vignetteAmount = g.VignetteAmount,
            filmGrainAmount = g.FilmGrainAmount,
            halationAmount = g.HalationAmount
        });
        if (!string.IsNullOrWhiteSpace(g.LutId))
            Exec("color.set_lut", new { target, lutId = g.LutId, intensity = g.LutIntensity });
        ShowToast("Étalonnage collé sur la cible");
    }

    [RelayCommand]
    private void AutoBalanceColor()
    {
        var frame = _latestFrame;
        if (frame == null) { ShowToast("Aucune image active à analyser"); return; }
        try
        {
            using var bmp = SKBitmap.FromImage(frame);
            double sumR = 0, sumG = 0, sumB = 0;
            int count = 0;
            int stepX = Math.Max(1, bmp.Width / 48);
            int stepY = Math.Max(1, bmp.Height / 48);
            for (int y = 0; y < bmp.Height; y += stepY)
                for (int x = 0; x < bmp.Width; x += stepX)
                {
                    var px = bmp.GetPixel(x, y);
                    sumR += px.Red / 255.0;
                    sumG += px.Green / 255.0;
                    sumB += px.Blue / 255.0;
                    count++;
                }
            if (count == 0) return;
            double avgR = sumR / count, avgG = sumG / count, avgB = sumB / count;
            double luma = 0.2126 * avgR + 0.7152 * avgG + 0.0722 * avgB;
            float expDelta = Math.Clamp((float)((0.46 - luma) * 1.6), -1.2f, 1.2f);
            float tempDelta = Math.Clamp((float)((avgB - avgR) * 65.0), -35f, 35f);
            float tintDelta = Math.Clamp((float)((avgG - (avgR + avgB) * 0.5) * -55.0), -25f, 25f);
            Exec("color.set_primary", new { target = GetTargetTypeString(), exposure = expDelta, contrast = 0.08f, temperature = tempDelta, tint = tintDelta, vibrance = 0.12f });
            ShowToast("Balance Auto 1-Clic appliquée");
        }
        catch { }
    }

    public void ApplyCustomFfmpegPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        FfmpegBridge.CustomFfmpegPath = path;
        FfmpegStatusText = FfmpegBridge.IsFfmpegAvailable
            ? "FFmpeg prêt (MP4/MOV/WebM)"
            : FfmpegBridge.IsNativeMacVideoAvailable
                ? "Moteur Vidéo macOS (AVFoundation)"
                : "Export PNG/JPEG natif (FFmpeg absent)";
        ShowToast("FFmpeg configuré — export MP4/MOV/WebM activé");
    }

    [RelayCommand]
    private void ResetSelectedClipTransform()
    {
        if (!string.IsNullOrEmpty(Session.Project.Timeline.SelectedClipId))
        {
            Exec("timeline.set_clip_transform", new { positionX = 0f, positionY = 0f, scaleX = 1f, scaleY = 1f, rotationDeg = 0f, opacity = 1f });
            ShowToast("Transformation réinitialisée");
        }
    }

    [RelayCommand]
    private void ResetActiveLayerTransform()
    {
        Exec("photo.set_layer_props", new { offsetX = 0f, offsetY = 0f, scaleX = 1f, scaleY = 1f, rotationDeg = 0f, opacity = 1f });
        ShowToast("Transformation calque réinitialisée");
    }

    [RelayCommand] private void SelectTransitionCategory(string cat) => SelectedTransitionCategory = cat;
    [RelayCommand] private void SelectTextCategory(string cat) => SelectedTextCategory = cat;
    [RelayCommand] private void SelectEffectCategory(string cat) => SelectedEffectCategory = cat;

    [RelayCommand]
    private void AddMediaToTimeline(string assetId)
    {
        if (StudioDragDrop.WasJustDragging) return;
        Exec("timeline.add_clip", new { assetId });
        ShowToast("Média ajouté à la timeline");
    }

    [RelayCommand]
    private void AddTextTemplate(string presetId)
    {
        if (StudioDragDrop.WasJustDragging) return;
        Exec("timeline.add_text_clip", new { preset = presetId });
        RightInspectorTabIndex = 1;
        ShowToast("Titre ajouté sur T1");
    }

    [RelayCommand]
    private void ApplyTransitionToSelected(TransitionType type)
    {
        if (StudioDragDrop.WasJustDragging) return;
        // Auto-select clip under playhead OR nearest/first video clip so clicking a transition ALWAYS applies cleanly!
        var tl = Session.Project.Timeline;
        var clip = tl.FindClip(tl.SelectedClipId, out _);
        if (clip == null)
        {
            double t = tl.PlayheadSeconds;
            clip = tl.Tracks.Where(x => x.Kind == TrackKind.Video).SelectMany(x => x.Clips)
                .FirstOrDefault(c => t >= c.StartSeconds && t <= c.EndSeconds)
                ?? tl.Tracks.Where(x => x.Kind == TrackKind.Video).SelectMany(x => x.Clips).OrderBy(c => c.StartSeconds).Skip(1).FirstOrDefault()
                ?? tl.Tracks.Where(x => x.Kind == TrackKind.Video).SelectMany(x => x.Clips).FirstOrDefault();
            if (clip != null) SelectTimelineClip(clip.Id);
        }
        if (clip == null)
        {
            ShowToast("Ajoutez d'abord au moins 1 clip sur la timeline avant d'appliquer une transition.");
            return;
        }
        IsSourceMonitorPreviewActive = false;
        Exec("timeline.set_transition", new { clipId = clip.Id, edge = "in", type = type.ToString(), durationSeconds = 0.65 });
        // Jump playhead right inside the transition seam so user sees the visual transition immediately!
        Exec("timeline.seek", new { timeSeconds = clip.StartSeconds + 0.25 });
        ShowToast($"Transition « {type} » appliquée sur la jonction de « {clip.Name} »");
    }

    [RelayCommand]
    private void ApplyMotionPreset(MotionPreset preset)
    {
        if (StudioDragDrop.WasJustDragging) return;
        Exec("timeline.set_motion_preset", new { preset = preset.ToString(), intensity = 0.75f });
        ShowToast($"Animation « {preset} » appliquée");
    }
    [RelayCommand] private void AddProceduralMedia(string preset) => Exec("media.add_procedural", new { preset });
    [RelayCommand]
    private void AddTimelineTrack(string kind)
    {
        Exec("timeline.add_track", new { kind });
        var last = Session.Project.Timeline.Tracks.LastOrDefault();
        ShowToast(last != null ? $"Piste « {last.Name} » ajoutée ({Session.Project.Timeline.Tracks.Count} pistes)" : "Piste ajoutée");
    }

    // Photo commands
    [RelayCommand] private void SetPhotoTool(PhotoToolMode mode) => PhotoTool = mode;
    [RelayCommand] private void SetBrushColor(string hex) => BrushColorHex = hex;
    [RelayCommand] private void AddPhotoLayer(string kind) => Exec("photo.add_layer", new { kind });
    [RelayCommand] private void DeleteActiveLayer() => Exec("photo.delete_layer", new { });
    [RelayCommand] private void ToggleActiveLayerMask() => Exec("photo.toggle_mask", new { });
    [RelayCommand] private void ClearPhotoCrop() => Exec("photo.clear_crop", new { });
    [RelayCommand]
    private void ApplyPhotoFilter(PhotoFilterPreset preset)
    {
        if (StudioDragDrop.WasJustDragging) return;
        Exec("photo.apply_filter_preset", new { preset = preset.ToString() });
        ShowToast($"Filtre photo « {preset} » appliqué");
    }

    [RelayCommand]
    private void MoveActiveLayer(object? param)
    {
        if (int.TryParse(param?.ToString(), out int delta))
            Exec("photo.reorder_layer", new { delta });
    }

    [RelayCommand]
    private void SelectPhotoLayer(string layerId)
    {
        var doc = Session.Project.GetActivePhotoDocument();
        if (doc == null) return;
        doc.ActiveLayerId = layerId;
        RefreshAllFromSession();
    }

    [RelayCommand]
    private void ToggleLayerVisibility(string layerId)
    {
        var doc = Session.Project.GetActivePhotoDocument();
        var layer = doc?.Layers.FirstOrDefault(l => l.Id == layerId);
        if (layer == null) return;
        Exec("photo.set_layer_props", new { layerId, visible = !layer.Visible });
    }

    public void CommitViewportStroke(IReadOnlyList<(float X, float Y)> pts)
    {
        if (pts.Count == 0) return;
        var points = pts.Select(p => new { x = p.X, y = p.Y, pressure = 1.0 }).ToList();
        Exec("photo.paint_stroke", new
        {
            colorHex = BrushColorHex,
            size = BrushSize,
            hardness = BrushHardness,
            opacity = BrushOpacity,
            isEraser = PhotoTool == PhotoToolMode.Eraser,
            onMask = PhotoTool == PhotoToolMode.MaskBrush,
            points
        });
    }

    public void CommitViewportCrop(float x, float y, float w, float h)
    {
        Exec("photo.set_crop", new { x, y, width = w, height = h });
        PhotoTool = PhotoToolMode.Select;
    }

    // Color commands
    [RelayCommand] private void ToggleGradeBypass() => Exec("color.toggle_bypass", new { target = GetTargetTypeString() });
    [RelayCommand] private void ResetColorGrade() => Exec("color.reset", new { target = GetTargetTypeString() });
    [RelayCommand]
    private void ApplyLutPreset(string lutId)
    {
        if (StudioDragDrop.WasJustDragging) return;
        Exec("color.set_lut", new { target = GetTargetTypeString(), lutId, intensity = LutIntensity });
        ShowToast("Filtre LUT 3D appliqué");
    }
    [RelayCommand] private void ClearLut() => Exec("color.set_lut", new { target = GetTargetTypeString(), lutId = (string?)null });

    [RelayCommand]
    private void SelectHslBand(object? param)
    {
        if (int.TryParse(param?.ToString(), out int idx))
            SelectedHslBandIndex = Math.Clamp(idx, 0, 5);
    }

    [RelayCommand]
    private void SelectCurveChannel(object? param)
    {
        if (int.TryParse(param?.ToString(), out int idx))
            SelectedCurveChannelIndex = Math.Clamp(idx, 0, 3);
    }

    [RelayCommand]
    private void ApplyCurvePreset(string preset)
    {
        object[] pts = preset switch
        {
            "scurve" => [new { x = 0.0, y = 0.0 }, new { x = 0.25, y = 0.19 }, new { x = 0.5, y = 0.5 }, new { x = 0.75, y = 0.82 }, new { x = 1.0, y = 1.0 }],
            "faded" => [new { x = 0.0, y = 0.08 }, new { x = 0.25, y = 0.24 }, new { x = 0.75, y = 0.76 }, new { x = 1.0, y = 0.94 }],
            _ => [new { x = 0.0, y = 0.0 }, new { x = 1.0, y = 1.0 }]
        };
        Exec("color.set_curve", new { target = GetTargetTypeString(), channel = GetSelectedCurveChannelName(), points = pts });
    }

    public string GetSelectedCurveChannelName() => SelectedCurveChannelIndex switch
    {
        1 => "red",
        2 => "green",
        3 => "blue",
        _ => "luma"
    };

    public void CommitWheel(string wheelName, float r, float g, float b, float master) =>
        Exec("color.set_wheel", new { target = GetTargetTypeString(), wheel = wheelName, r, g, b, master });

    public void CommitCurve(string channel, List<CurvePoint> points) =>
        Exec("color.set_curve", new { target = GetTargetTypeString(), channel, points = points.Select(p => new { x = p.X, y = p.Y }).ToList() });

    // Effects commands (V9: toggles existing effect on/off instead of blindly stacking duplicates; use AddEffectDuplicate to stack)
    [RelayCommand]
    private void AddEffect(EffectType type)
    {
        if (StudioDragDrop.WasJustDragging) return;
        string target = ActiveWorkspace == WorkspaceTab.Photo || ColorTargetIndex == 2 ? "photo" : "clip";
        var list = target == "photo"
            ? Session.Project.GetActivePhotoDocument()?.Effects
            : Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _)?.Effects
              ?? Session.Project.Timeline.Tracks.Where(t => t.Kind is TrackKind.Video or TrackKind.Adjustment).SelectMany(t => t.Clips).FirstOrDefault()?.Effects;

        var existing = list?.FirstOrDefault(e => e.Type == type);
        if (existing != null)
        {
            Exec("effect.toggle", new { target, effectId = existing.Id });
            ShowToast($"Effet « {existing.Name} » {(existing.Enabled ? "activé" : "désactivé")}");
            return;
        }
        Exec("effect.add", new { target, effectType = type.ToString() });
        ShowToast($"Effet GPU « {EffectNode.GetDisplayName(type)} » activé");
    }

    [RelayCommand]
    private void AddEffectDuplicate(EffectType type)
    {
        string target = ActiveWorkspace == WorkspaceTab.Photo || ColorTargetIndex == 2 ? "photo" : "clip";
        Exec("effect.add", new { target, effectType = type.ToString() });
        ShowToast($"Copie effet « {EffectNode.GetDisplayName(type)} » empilée");
    }

    public void UpdateEffectParam(string effectId, string param, float val)
    {
        string target = ActiveWorkspace == WorkspaceTab.Photo || ColorTargetIndex == 2 ? "photo" : "clip";
        Exec("effect.set_param", new { target, effectId, param, value = val });
    }

    public void ToggleEffect(string effectId)
    {
        string target = ActiveWorkspace == WorkspaceTab.Photo || ColorTargetIndex == 2 ? "photo" : "clip";
        Exec("effect.toggle", new { target, effectId });
    }

    public void MoveEffect(string effectId, int delta)
    {
        string target = ActiveWorkspace == WorkspaceTab.Photo || ColorTargetIndex == 2 ? "photo" : "clip";
        Exec("effect.reorder", new { target, effectId, delta });
    }

    public void RemoveEffect(string effectId)
    {
        string target = ActiveWorkspace == WorkspaceTab.Photo || ColorTargetIndex == 2 ? "photo" : "clip";
        Exec("effect.remove", new { target, effectId });
    }

    public void AddEffectKeyframe(string effectId, string param, float val)
    {
        string target = ActiveWorkspace == WorkspaceTab.Photo || ColorTargetIndex == 2 ? "photo" : "clip";
        Exec("effect.set_keyframe", new { target, effectId, param, timeSeconds = Session.Project.Timeline.PlayheadSeconds, value = val });
    }

    // Webcam commands
    [RelayCommand]
    private void StartStopWebcam()
    {
        if (IsWebcamActive) StopWebcam();
        else
        {
            var dev = SelectedWebcamDevice ?? WebcamDevices.FirstOrDefault();
            if (dev == null) return;
            IsWebcamActive = true;
            _webcam.Start(dev.Id, 1280, 720);
        }
    }

    private void StopWebcam()
    {
        IsWebcamActive = false;
        _webcam.Stop();
    }

    [RelayCommand]
    private void SetWebcamBackground(string fileName)
    {
        WebcamBackgroundPreset = fileName;
        RenderWebcamComposite();
    }

    [RelayCommand]
    private void ClearWebcamBackground()
    {
        WebcamBackgroundPreset = "";
        RenderWebcamComposite();
    }

    [RelayCommand]
    private void CaptureWebcamToPhoto()
    {
        var img = _latestWebcamGraded;
        if (img == null) return;
        string snapPath = Path.Combine(Path.GetTempPath(), $"OpenCraft_Cam_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        using (var fs = File.Create(snapPath)) data.SaveTo(fs);

        Exec("photo.open_image", new { filePath = snapPath, newDocument = true });
        ActiveWorkspace = WorkspaceTab.Photo;
    }

    [RelayCommand]
    private void CaptureWebcamToMedia()
    {
        var img = _latestWebcamGraded;
        if (img == null) return;
        string snapPath = Path.Combine(Path.GetTempPath(), $"OpenCraft_Cam_{DateTime.Now:yyyyMMdd_HHmmss}.png");
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        using (var fs = File.Create(snapPath)) data.SaveTo(fs);

        Exec("media.import", new { filePath = snapPath, name = $"Capture Cam {DateTime.Now:HH:mm:ss}", kind = "Image", width = img.Width, height = img.Height, durationSeconds = 5.0 });
        ActiveWorkspace = WorkspaceTab.Edit;
    }

    // Timeline canvas callbacks
    public void ScrubTimeline(double timeSeconds)
    {
        double clamped = Math.Max(0, timeSeconds);
        Session.Project.Timeline.PlayheadSeconds = clamped;
        if (IsPlaying)
        {
            _playbackStartSec = clamped;
            _playbackClock.Restart();
        }
        TimecodeDisplay = RationalTime.FormatSecondsAsTimecode(clamped, Session.Project.Timeline.Fps);
        TimelineUpdated?.Invoke(this, EventArgs.Empty);
        RenderCurrentFrame();
    }

    public void SelectTimelineClip(string? clipId) => Exec("timeline.select_clip", new { clipId });

    public void MoveTimelineClip(string clipId, double startSeconds, string? targetTrackId = null) =>
        Exec("timeline.move_clip", new { clipId, startSeconds, targetTrackId });

    public void TrimTimelineClip(string clipId, double startSeconds, double durationSeconds) => Exec("timeline.trim_clip", new { clipId, startSeconds, durationSeconds });
    public void SplitTimelineClip(string clipId, double splitTimeSeconds) => Exec("timeline.split_clip", new { clipId, splitTimeSeconds });

    public void HandleClipContextAction(string clipId, string action)
    {
        SelectTimelineClip(clipId);
        switch (action)
        {
            case "split":
                SplitSelectedClipAtPlayhead();
                ShowToast("Clip divisé à la tête de lecture");
                break;
            case "duplicate":
                DuplicateSelectedClip();
                break;
            case "freeze":
                InsertFreezeFrame();
                break;
            case "reverse":
                ToggleReverseClip();
                break;
            case "marker":
                AddTimelineMarker();
                break;
            case "ripple_delete":
                RippleDeleteSelectedClip();
                break;
            case "reset_transform":
                ResetSelectedClipTransform();
                break;
            case "clear_transitions":
                Exec("timeline.set_transition", new { clipId, edge = "in", type = "None", durationSeconds = 0.5 });
                Exec("timeline.set_transition", new { clipId, edge = "out", type = "None", durationSeconds = 0.5 });
                ShowToast("Transitions effacées");
                break;
            case "delete":
                DeleteSelectedClip();
                break;
        }
    }

    public void CommitViewportClipTransform(float posX, float posY, float scaleX, float scaleY)
    {
        if (!HasSelectedClip) return;
        Exec("timeline.set_clip_transform", new { positionX = posX, positionY = posY, scaleX, scaleY });
    }

    public void CommitViewportPhotoLayerTransform(float posX, float posY, float scaleX, float scaleY)
    {
        Exec("photo.set_layer_props", new { offsetX = posX, offsetY = posY, scaleX, scaleY });
    }

    public void ReorderPhotoLayerByDrop(string draggedLayerId, string targetLayerId)
    {
        if (string.IsNullOrWhiteSpace(draggedLayerId) || string.IsNullOrWhiteSpace(targetLayerId) || draggedLayerId == targetLayerId)
            return;
        var doc = Session.Project.GetActivePhotoDocument();
        if (doc == null) return;
        int targetIdx = doc.Layers.FindIndex(l => l.Id == targetLayerId);
        if (targetIdx < 0) return;
        Exec("photo.reorder_layer", new { layerId = draggedLayerId, targetIndex = targetIdx });
        ShowToast("Ordre des calques mis à jour");
    }

    public void HandleTimelineAssetDrop(TimelineAssetDropEventArgs ev)
    {
        var payload = ev.Payload;
        string tc = RationalTime.FormatSecondsAsTimecode(ev.DropSeconds, Session.Project.Timeline.Fps)[3..];
        switch (payload.Kind)
        {
            case StudioDragKind.Media:
                Exec("timeline.add_clip", new { assetId = payload.Id, trackId = ev.TargetTrackId, startSeconds = ev.DropSeconds });
                ShowToast($"Clip « {payload.Label} » déposé à {tc}");
                break;
            case StudioDragKind.TextPreset:
                Exec("timeline.add_text_clip", new { preset = payload.Id, trackId = ev.TargetTrackId, startSeconds = ev.DropSeconds });
                RightInspectorTabIndex = 1;
                ShowToast($"Titre « {payload.Label} » placé à {tc}");
                break;
            case StudioDragKind.Sticker:
            {
                var st = AllStickerVms.FirstOrDefault(s => s.StickerKey.Equals(payload.Id, StringComparison.OrdinalIgnoreCase));
                if (st is { IsImageSticker: true })
                {
                    Exec("timeline.add_sticker", new
                    {
                        kind = OpenCraft.Core.Stickers.StickerKind.CustomImage.ToString(),
                        imageStickerId = st.ImageStickerId,
                        imageFilePath = st.ImageFilePath,
                        label = st.DisplayName,
                        trackId = ev.TargetTrackId,
                        startSeconds = ev.DropSeconds
                    });
                }
                else
                {
                    Exec("timeline.add_sticker", new { kind = payload.Id, trackId = ev.TargetTrackId, startSeconds = ev.DropSeconds });
                }
                RecordRecentSticker(payload.Id);
                ShowToast($"Sticker « {payload.Label} » placé à {tc}");
                break;
            }
            case StudioDragKind.Transition:
            {
                string? clipId = ev.TargetClipId ?? Session.Project.Timeline.SelectedClipId
                    ?? Session.Project.Timeline.Tracks.Where(t => t.Kind == TrackKind.Video).SelectMany(t => t.Clips).OrderBy(c => Math.Abs(c.StartSeconds - ev.DropSeconds)).FirstOrDefault()?.Id;
                if (string.IsNullOrWhiteSpace(clipId)) { ShowToast("Ajoutez d'abord un clip vidéo sur la timeline"); return; }
                IsSourceMonitorPreviewActive = false;
                SelectTimelineClip(clipId);
                Exec("timeline.set_transition", new { clipId, edge = ev.TransitionEdge, type = payload.Id, durationSeconds = 0.65 });
                string edgeLabel = ev.TransitionEdge == "out" ? "sortie" : "jonction";
                ShowToast($"Transition « {payload.Label} » ({edgeLabel}) posée sur la piste");
                break;
            }
            case StudioDragKind.Lut:
            {
                string? clipId = ev.TargetClipId ?? Session.Project.Timeline.SelectedClipId;
                if (!string.IsNullOrWhiteSpace(clipId)) SelectTimelineClip(clipId);
                if (ProFilterCatalog.FindById(payload.Id) != null)
                {
                    Exec("filter.add", new { clipId, filterId = payload.Id, intensity = NewFilterIntensity, allowDuplicate = false });
                }
                else
                {
                    Exec("color.set_lut", new { target = string.IsNullOrWhiteSpace(clipId) ? "master" : "clip", clipId, lutId = payload.Id, intensity = LutIntensity });
                }
                ShowToast($"Filtre « {payload.Label} » appliqué");
                break;
            }
            case StudioDragKind.Effect:
            {
                string? clipId = ev.TargetClipId ?? Session.Project.Timeline.SelectedClipId
                    ?? Session.Project.Timeline.Tracks.Where(t => t.Kind is TrackKind.Video or TrackKind.Adjustment).SelectMany(t => t.Clips).FirstOrDefault()?.Id;
                if (string.IsNullOrWhiteSpace(clipId)) { ShowToast("Ajoutez d'abord un clip sur la timeline"); return; }
                SelectTimelineClip(clipId);
                if (Enum.TryParse<EffectType>(payload.Id, true, out var fxType))
                    AddEffect(fxType);
                else
                    Exec("effect.add", new { target = "clip", clipId, effectType = payload.Id });
                break;
            }
            case StudioDragKind.Motion:
            {
                string? clipId = ev.TargetClipId ?? Session.Project.Timeline.SelectedClipId;
                if (string.IsNullOrWhiteSpace(clipId)) { ShowToast("Déposez l'animation sur un clip"); return; }
                SelectTimelineClip(clipId);
                Exec("timeline.set_motion_preset", new { clipId, preset = payload.Id, intensity = 0.75f });
                ShowToast($"Animation « {payload.Label} » appliquée");
                break;
            }
        }
    }

    public void HandleViewportAssetDrop(StudioDragPayload payload)
    {
        if (ActiveWorkspace == WorkspaceTab.Photo)
        {
            if (payload.Kind == StudioDragKind.PhotoFilter && Enum.TryParse<PhotoFilterPreset>(payload.Id, true, out var pf))
            {
                Exec("photo.apply_filter_preset", new { preset = pf.ToString() });
                ShowToast($"Filtre photo « {payload.Label} » appliqué");
            }
            else if (payload.Kind == StudioDragKind.Lut)
            {
                Exec("color.set_lut", new { target = "photo", lutId = payload.Id, intensity = LutIntensity });
                ShowToast($"LUT « {payload.Label} » appliquée à la photo");
            }
            else if (payload.Kind == StudioDragKind.Effect)
            {
                Exec("effect.add", new { target = "photo", effectType = payload.Id });
                ShowToast($"Effet GPU « {payload.Label} » appliqué à la photo");
            }
            return;
        }

        double playhead = Session.Project.Timeline.PlayheadSeconds;
        HandleTimelineAssetDrop(new TimelineAssetDropEventArgs(payload, null, Session.Project.Timeline.SelectedClipId, playhead, "in"));
    }

    public async Task HandleTimelineExternalFilesDropAsync(IReadOnlyList<string> paths, string? targetTrackId, double dropSeconds)
    {
        IsExternalFileDragActive = false;
        try
        {
            var files = ExpandDroppedPaths(paths);
            double cursorSec = Math.Max(0, dropSeconds);
            int placed = 0;

            foreach (string file in files)
            {
                if (await TryHandleSpecialFileDropAsync(file)) continue;
                var added = await ImportMediaFileCoreAsync(file, autoPlaceIfEmpty: false);
                if (added != null)
                {
                    string? resolvedTrackId = ResolveCompatibleTrackId(targetTrackId, added.Kind);
                    Exec("timeline.add_clip", new { assetId = added.Id, trackId = resolvedTrackId, startSeconds = cursorSec });
                    cursorSec += Math.Max(0.5, added.DurationSeconds);
                    placed++;
                }
            }

            if (placed > 0)
            {
                IsWelcomeHubOpen = false;
                ShowToast(placed == 1 ? "Média importé et déposé sur la timeline" : $"{placed} médias déposés sur la timeline");
            }
        }
        finally
        {
            IsExternalFileDragActive = false;
        }
    }

    public async Task HandleExternalDropAsync(IReadOnlyList<string> paths)
    {
        IsExternalFileDragActive = false;
        try
        {
            var files = ExpandDroppedPaths(paths);
            int imported = 0;
            bool anyVideoImported = false;

            foreach (string file in files)
            {
                if (await TryHandleSpecialFileDropAsync(file)) continue;

                var kind = MediaFormats.InferMediaKind(file);
                if (ActiveWorkspace == WorkspaceTab.Photo && !IsWelcomeHubOpen && kind == MediaKind.Image)
                {
                    OpenPhotoImageFile(file);
                    imported++;
                    continue;
                }

                var added = await ImportMediaFileCoreAsync(file, autoPlaceIfEmpty: true);
                if (added != null)
                {
                    imported++;
                    if (added.Kind == MediaKind.Video) anyVideoImported = true;
                }
            }

            if (imported > 0)
            {
                IsWelcomeHubOpen = false;
                if (anyVideoImported && ActiveWorkspace == WorkspaceTab.Photo)
                    ActiveWorkspace = WorkspaceTab.Edit;
                ShowToast(imported == 1 ? $"« {Path.GetFileName(files[0])} » importé" : $"{imported} fichiers importés");
            }
        }
        finally
        {
            IsExternalFileDragActive = false;
        }
    }

    private static List<string> ExpandDroppedPaths(IReadOnlyList<string> paths)
    {
        var result = new List<string>();
        foreach (string p in paths)
        {
            if (File.Exists(p))
            {
                result.Add(p);
            }
            else if (Directory.Exists(p))
            {
                foreach (string f in Directory.EnumerateFiles(p, "*.*", SearchOption.AllDirectories))
                {
                    var kind = MediaFormats.InferMediaKind(f);
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (kind is MediaKind.Video or MediaKind.Image or MediaKind.Audio || ext is ".ocproj" or ".cube" or ".srt" or ".sksl")
                        result.Add(f);
                }
            }
        }
        return result;
    }

    private Task<bool> TryHandleSpecialFileDropAsync(string file)
    {
        string ext = Path.GetExtension(file).ToLowerInvariant();
        if (ext == ".ocproj")
        {
            OpenProjectFile(file);
            ShowToast($"Projet « {Path.GetFileNameWithoutExtension(file)} » ouvert");
            return Task.FromResult(true);
        }
        if (ext == ".cube")
        {
            LoadCubeLutFile(file);
            ShowToast($"LUT .cube « {Path.GetFileName(file)} » appliquée");
            return Task.FromResult(true);
        }
        if (ext == ".srt")
        {
            ImportInterchange("srt", file);
            IsWelcomeHubOpen = false;
            ShowToast($"Sous-titres « {Path.GetFileName(file)} » importés");
            return Task.FromResult(true);
        }
        if (ext == ".sksl")
        {
            string dstDir = Path.Combine(PresetsFolder, "Transitions");
            Directory.CreateDirectory(dstDir);
            File.Copy(file, Path.Combine(dstDir, Path.GetFileName(file)), overwrite: true);
            GlTransitionsSksl.LoadCustomTransitionsFromDirectory(dstDir);
            ShowToast($"Shader transition « {Path.GetFileName(file)} » chargé");
            return Task.FromResult(true);
        }
        return Task.FromResult(false);
    }

    private string? ResolveCompatibleTrackId(string? requestedTrackId, MediaKind kind)
    {
        var tracks = Session.Project.Timeline.Tracks;
        var wanted = kind == MediaKind.Audio ? TrackKind.Audio : TrackKind.Video;
        if (!string.IsNullOrWhiteSpace(requestedTrackId))
        {
            var req = tracks.FirstOrDefault(t => t.Id == requestedTrackId);
            if (req != null && req.Kind == wanted) return req.Id;
        }
        return tracks.FirstOrDefault(t => t.Kind == wanted)?.Id;
    }

    // Export commands
    [RelayCommand]
    private void ApplyExportPreset(ExportPresetVm preset)
    {
        ExportFormat = preset.Format;
        ExportWidth = preset.Width;
        ExportHeight = preset.Height;
        ExportFps = preset.Fps;
        if (preset.BitrateKbps > 0) ExportBitrateKbps = preset.BitrateKbps;

        string ext = preset.Format switch
        {
            ExportFormat.Mov => ".mov",
            ExportFormat.WebM => ".webm",
            ExportFormat.Png => ".png",
            ExportFormat.Jpeg => ".jpg",
            ExportFormat.WebP => ".webp",
            ExportFormat.PngSequence => "_frames",
            _ => ".mp4"
        };
        string? baseDir = Path.GetDirectoryName(ExportOutputPath);
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        ExportOutputPath = Path.Combine(baseDir, $"OpenCraft_Render{ext}");
        StatusMessage = $"Préréglage '{preset.Title}' appliqué.";
    }

    [RelayCommand]
    private async Task StartExportAsync()
    {
        if (IsExporting) return;
        IsExporting = true;
        ExportProgress = 0;
        ExportLog = "Rendu en cours...";

        try
        {
            var settings = new ExportSettings
            {
                OutputPath = ExportOutputPath,
                Format = ExportFormat,
                Width = ExportWidth,
                Height = ExportHeight,
                Fps = ExportFps,
                BitrateKbps = ExportBitrateKbps,
                Quality = ExportQuality,
                VideoCodec = ExportFormat == ExportFormat.Mov ? "prores_ks" : "libx264"
            };

            var progress = new Progress<double>(p => ExportProgress = p * 100.0);
            ExportExecutionResult res;

            if (ExportFormat is ExportFormat.Png or ExportFormat.Jpeg or ExportFormat.WebP && ColorTargetIndex == 2)
                res = await Task.Run(() => Session.RenderExportService!.ExportPhoto(Session.Project, null, ExportOutputPath, ExportFormat, ExportQuality));
            else
                res = await Task.Run(() => Session.RenderExportService!.ExportVideoAsync(Session.Project, settings, progress));

            ExportProgress = res.Success ? 100 : 0;
            ExportLog = res.Message;
            StatusMessage = res.Message;
        }
        catch (Exception ex)
        {
            ExportLog = $"Erreur export : {ex.Message}";
            StatusMessage = ExportLog;
        }
        finally
        {
            IsExporting = false;
        }
    }

    public void OpenProjectFile(string path)
    {
        Exec("project.open", new { filePath = path });
        IsWelcomeHubOpen = false;
        RefreshDraftProjects();
    }

    public void SaveProjectFile(string path)
    {
        Session.Project.FilePath = path;
        ProjectLibraryService.SaveDraft(Session.Project, ActiveWorkspace.ToString(), writeAutosaveBackup: true);
        SaveCurrentDraftThumbnailNow();
        RefreshDraftProjects();
        StatusMessage = $"Projet enregistré : {path}";
    }

    public bool TrySaveCurrentDraft()
    {
        if (string.IsNullOrWhiteSpace(Session.Project.FilePath)) return false;
        ProjectLibraryService.SaveDraft(Session.Project, ActiveWorkspace.ToString(), writeAutosaveBackup: true);
        SaveCurrentDraftThumbnailNow();
        RefreshDraftProjects();
        StatusMessage = $"Projet enregistré ({DateTime.Now:HH:mm:ss})";
        return true;
    }

    public Task ImportMediaFileAsync(string path) => ImportMediaFileCoreAsync(path, autoPlaceIfEmpty: true);

    private async Task<MediaAsset?> ImportMediaFileCoreAsync(string path, bool autoPlaceIfEmpty)
    {
        if (string.IsNullOrWhiteSpace(Session.Project.FilePath))
        {
            var (doc, _) = ProjectLibraryService.CreateProjectDraft(BaseDraftsFolder, Session.Project.Name, Session.Project.Timeline.AspectRatio, Session.Project.Timeline.Fps, ActiveWorkspace.ToString());
            Session.ReplaceProject(doc, clearHistory: false);
            RefreshDraftProjects();
        }

        string effectivePath = path;
        string projectMediaDir = !string.IsNullOrWhiteSpace(Session.Project.FilePath)
            ? Path.Combine(Path.GetDirectoryName(Session.Project.FilePath)!, "media")
            : Path.Combine(BaseDraftsFolder, "_imports");

        // macOS Apple Photos.app drag-and-drop sends a cached derivative thumbnail like
        // "<UUID>_1_105_c.jpeg" instead of the actual .MOV/.MP4 video! Resolve the true original video natively.
        if (MediaFormats.TryExtractApplePhotosDerivativeUuid(effectivePath, out string photosUuid))
        {
            if (OperatingSystem.IsMacOS())
            {
                StatusMessage = "Récupération de la vidéo originale depuis Apple Photos...";
                var resolved = await FfmpegBridge.TryResolveApplePhotosVideoAsync(effectivePath, photosUuid, projectMediaDir);
                if (resolved.Resolved && !string.IsNullOrWhiteSpace(resolved.ResolvedPath))
                {
                    effectivePath = resolved.ResolvedPath;
                    ShowToast($"Vidéo originale Apple Photos récupérée : {Path.GetFileName(effectivePath)}");
                }
                else if (resolved.Reason != "is_actually_photo")
                {
                    ShowToast("Apple Photos a envoyé une miniature JPEG — utilisez « + Importer » ou exportez la vidéo vers le Finder !");
                }
            }
        }

        if (_workspaceConfig.HardwareSync.AutoCopyMediaToProject && !string.IsNullOrWhiteSpace(Session.Project.FilePath))
        {
            if (!string.IsNullOrWhiteSpace(projectMediaDir))
            {
                Directory.CreateDirectory(projectMediaDir);
                string dst = Path.Combine(projectMediaDir, Path.GetFileName(effectivePath));
                if (!File.Exists(dst) && File.Exists(effectivePath))
                    File.Copy(effectivePath, dst, overwrite: false);
                if (File.Exists(dst)) effectivePath = dst;
            }
        }

        var probe = await FfmpegBridge.ProbeMediaAsync(effectivePath);
        var resolvedKind = MediaFormats.InferMediaKind(effectivePath);
        // If native prober confirmed a real video track with motion duration, never downgrade to Image
        if (probe.Success && probe.HasVideo && probe.DurationSeconds > 0.15 && resolvedKind != MediaKind.Audio)
        {
            string ext = Path.GetExtension(effectivePath).ToLowerInvariant();
            if (!MediaFormats.ImageExtensions.Contains(ext) || ext == ".gif")
                resolvedKind = MediaKind.Video;
        }
        else if (probe.Success && !probe.HasVideo && probe.HasAudio)
        {
            resolvedKind = MediaKind.Audio;
        }

        int beforeCount = Session.Project.MediaBin.Count;
        bool wasTimelineEmpty = Session.Project.Timeline.Tracks.Sum(t => t.Clips.Count) == 0;

        Exec("media.import", new
        {
            filePath = effectivePath,
            kind = resolvedKind.ToString(),
            width = probe.Width,
            height = probe.Height,
            fps = probe.Fps,
            durationSeconds = probe.DurationSeconds,
            hasAudio = probe.HasAudio
        });

        MediaAsset? added = Session.Project.MediaBin.Count > beforeCount ? Session.Project.MediaBin[^1] : null;
        if (wasTimelineEmpty && added != null && added.Kind == MediaKind.Video && probe.Success && probe.Fps >= 23.0)
        {
            // Auto-match project timeline FPS to the first imported video (e.g., 59.94/60fps -> 60fps!)
            double matchedFps = probe.Fps >= 55.0 ? 60.0
                : probe.Fps >= 45.0 ? 50.0
                : probe.Fps >= 28.0 ? 30.0
                : probe.Fps >= 24.5 ? 25.0
                : 24.0;
            Session.Project.Timeline.Fps = matchedFps;
            ProjectFpsLabel = $"{matchedFps:F2} fps";
        }
        if (autoPlaceIfEmpty && wasTimelineEmpty && added != null)
            Exec("timeline.add_clip", new { assetId = added.Id, startSeconds = 0.0 });

        IsWelcomeHubOpen = false;
        return added;
    }

    // Hardware Sync & Pro Interchange
    private void WireHardwareBridges()
    {
        OscListenPort = _workspaceConfig.HardwareSync.OscListenPort;
        OscFeedbackPort = _workspaceConfig.HardwareSync.OscFeedbackPort;
        RemoteDeckPort = _workspaceConfig.HardwareSync.RemoteDeckPort;
        RemoteDeckUrl = $"http://127.0.0.1:{RemoteDeckPort}/";
        WatchFolderPath = _workspaceConfig.HardwareSync.WatchFolderPath;

        _osc.StatusChanged += msg => Dispatcher.UIThread.Post(() => OscStatusText = msg);
        _osc.MessageReceived += msg => Dispatcher.UIThread.Post(() => HandleOscMessage(msg));

        _deckServer.StatusProvider = () => new
        {
            project = Session.Project.Name,
            timecode = TimecodeDisplay,
            playing = IsPlaying,
            ratio = ProjectRatioTag
        };
        _deckServer.CommandsProvider = () => Session.Registry.GetAllDescriptors().Select(d => new { d.Id, d.Category, d.Description });
        _deckServer.PreviewJpegProvider = () => _latestFrameJpeg;
        _deckServer.CommandExecutor = (cmd, argsJson) =>
        {
            object res = new { success = false, message = "Erreur" };
            Dispatcher.UIThread.Invoke(() =>
            {
                if (cmd == "ui.toggle_play") { TogglePlayPause(); res = new { success = true, playing = IsPlaying }; return; }
                if (cmd == "ui.step_back") { StepFrameBy(-1); res = new { success = true }; return; }
                if (cmd == "ui.step_forward") { StepFrameBy(1); res = new { success = true }; return; }
                if (cmd == "color.auto_balance") { AnalyzeAndApplyAiColor(); res = new { success = true, message = AiColorDiagnosticText }; return; }
                if (cmd == "ui.set_theme" && !string.IsNullOrWhiteSpace(argsJson))
                {
                    try
                    {
                        using var d = JsonDocument.Parse(argsJson);
                        string? preset = d.RootElement.TryGetProperty("preset", out var pe) ? pe.GetString() : "Crimson";
                        SelectThemePreset(preset ?? "Crimson");
                        res = new { success = true, theme = ActiveThemePreset };
                        return;
                    }
                    catch { }
                }
                var cr = Session.ExecuteJson(cmd, argsJson);
                res = new { success = cr.Success, message = cr.Message };
            });
            return res;
        };

        _midi.StatusChanged += msg => Dispatcher.UIThread.Post(() => MidiStatusText = msg);
        _midi.MessageReceived += ev => Dispatcher.UIThread.Post(() => HandleMidiEvent(ev));

        _watchFolder.StatusChanged += msg => Dispatcher.UIThread.Post(() => WatchFolderStatusText = msg);
        _watchFolder.MediaArrived += path => Dispatcher.UIThread.Post(async () =>
        {
            await ImportMediaFileAsync(path);
            WatchFolderStatusText = $"Importé auto : {Path.GetFileName(path)}";
        });
    }

    private void HandleOscMessage(OscMessage msg)
    {
        LastOscActivity = $"{msg.Address} [{string.Join(", ", msg.Arguments)}]";
        string addr = msg.Address.ToLowerInvariant();
        if (addr == "/opencraft/transport/play") { TogglePlayPause(); return; }
        if (addr == "/opencraft/transport/jog" && msg.Arguments.Count > 0 && msg.Arguments[0] is float jf)
        {
            ScrubTimeline(Math.Max(0, Session.Project.Timeline.PlayheadSeconds + jf));
            return;
        }
        if (addr == "/opencraft/transport/seek" && msg.Arguments.Count > 0 && msg.Arguments[0] is float sf)
        {
            ScrubTimeline(sf);
            return;
        }
        if (addr == "/opencraft/edit/split") { SplitSelectedClipAtPlayhead(); return; }
        if (addr == "/opencraft/edit/undo") { Undo(); return; }
        if (addr == "/opencraft/edit/redo") { Redo(); return; }
        if (addr.StartsWith("/opencraft/color/") && msg.Arguments.Count > 0 && msg.Arguments[0] is float cf)
        {
            string field = addr["/opencraft/color/".Length..];
            switch (field)
            {
                case "exposure": GradeExposure = cf; break;
                case "contrast": GradeContrast = cf; break;
                case "saturation": GradeSaturation = cf; break;
                case "temperature": GradeTemperature = cf; break;
                case "tint": GradeTint = cf; break;
            }
            return;
        }
        if (addr.StartsWith("/opencraft/cmd/"))
        {
            string cmdId = msg.Address["/opencraft/cmd/".Length..];
            string? json = msg.Arguments.Count > 0 ? msg.Arguments[0]?.ToString() : null;
            Session.ExecuteJson(cmdId, json);
        }
    }

    private void HandleMidiEvent(MidiInputEvent ev)
    {
        MidiStatusText = ev.Description;
        int cmd = ev.Status & 0xF0;
        if (cmd == 0x90 && ev.Data2 > 0)
        {
            switch (ev.Data1)
            {
                case 8: SplitSelectedClipAtPlayhead(); break;
                case 9: Undo(); break;
                case 10: Redo(); break;
                case 16: TogglePlayPause(); break;
                case 17: StepFrameBy(-1); break;
                case 18: StepFrameBy(1); break;
            }
        }
        else if (cmd == 0xB0)
        {
            float norm = ev.Data2 / 127.0f;
            switch (ev.Data1)
            {
                case 1: GradeExposure = norm * 4f - 2f; break;
                case 2: GradeContrast = norm * 2f - 1f; break;
                case 3: GradeTemperature = norm * 2f - 1f; break;
                case 4: GradeTint = norm * 2f - 1f; break;
                case 7: GradeSaturation = norm * 2f; break;
                case 8: GradeVignette = norm; break;
            }
        }
    }

    [RelayCommand]
    private void ToggleOscServer()
    {
        if (_osc.IsRunning)
        {
            _osc.Stop();
            OscToggleLabel = "Activer OSC";
        }
        else
        {
            try
            {
                _osc.Start(OscListenPort, OscFeedbackPort);
                OscToggleLabel = "Arrêter OSC";
            }
            catch (Exception ex) { OscStatusText = $"Erreur OSC : {ex.Message}"; }
        }
    }

    [RelayCommand]
    private void ToggleRemoteDeck()
    {
        if (_deckServer.IsRunning)
        {
            _deckServer.Stop();
            RemoteDeckStatusText = "Web Deck arrêté";
            RemoteDeckToggleLabel = "Démarrer Deck";
        }
        else
        {
            try
            {
                _workspaceConfig.HardwareSync.RemoteDeckAllowLan = RemoteDeckAllowLan;
                _workspaceConfig.HardwareSync.RemoteDeckPin = RemoteDeckPin;
                try { _workspaceConfig.Save(); } catch { }
                _deckServer.Start(RemoteDeckPort, RemoteDeckAllowLan, RemoteDeckPin);
                RemoteDeckUrl = _deckServer.LanCompanionUrl;
                RemoteDeckStatusText = _deckServer.LanEnabled
                    ? $"Companion LAN actif sur {_deckServer.LanCompanionUrl}"
                    : $"Actif localement sur {_deckServer.BaseUrl} (PIN {RemoteDeckPin})";
                RemoteDeckToggleLabel = "Arrêter Deck";
                RefreshCompanionQrBitmap();
            }
            catch (Exception ex) { RemoteDeckStatusText = $"Erreur Deck : {ex.Message}"; }
        }
    }

    [RelayCommand]
    private void OpenWebDeckInBrowser()
    {
        if (!_deckServer.IsRunning) ToggleRemoteDeck();
        try { Process.Start(new ProcessStartInfo(RemoteDeckUrl) { UseShellExecute = true }); } catch { }
    }

    [RelayCommand]
    private void RefreshMidiDevices()
    {
        MidiDevices.Clear();
        foreach (var d in MidiControlSurface.ListDevices())
            MidiDevices.Add(d);
        SelectedMidiDevice = MidiDevices.FirstOrDefault();
        MidiStatusText = MidiDevices.Count > 0 ? $"{MidiDevices.Count} contrôleur(s) MIDI" : "Aucun périphérique MIDI";
    }

    [RelayCommand]
    private void ToggleMidiConnection()
    {
        if (_midi.IsConnected)
        {
            _midi.Stop();
            MidiToggleLabel = "Connecter MIDI";
        }
        else
        {
            int idx = SelectedMidiDevice?.Index ?? 0;
            if (_midi.Start(idx)) MidiToggleLabel = "Déconnecter MIDI";
        }
    }

    [RelayCommand]
    private void ToggleWatchFolder()
    {
        if (_watchFolder.IsWatching)
        {
            _watchFolder.StopWatch();
            WatchFolderToggleLabel = "Surveiller";
        }
        else
        {
            _watchFolder.StartWatch(WatchFolderPath);
            WatchFolderToggleLabel = _watchFolder.IsWatching ? "Arrêter" : "Surveiller";
        }
    }

    [RelayCommand]
    private void ScanCameraCards()
    {
        DetectedCameraFiles.Clear();
        foreach (var f in CameraWatchFolderService.ScanCameraCards())
            DetectedCameraFiles.Add(f);
        WatchFolderStatusText = DetectedCameraFiles.Count > 0
            ? $"{DetectedCameraFiles.Count} rush(s) caméra détecté(s)"
            : "Aucune carte caméra détectée (DCIM/M4ROOT/BMD)";
    }

    [RelayCommand]
    private async Task ImportDetectedCameraFile(string fullPath)
    {
        await ImportMediaFileAsync(fullPath);
        ActiveWorkspace = WorkspaceTab.Edit;
    }

    public void ExportInterchange(string kind, string path)
    {
        Exec($"interchange.export_{kind.ToLowerInvariant()}", new { filePath = path });
    }

    public void ImportInterchange(string kind, string path)
    {
        Exec($"interchange.import_{kind.ToLowerInvariant()}", new { filePath = path });
    }

    public void OpenPhotoImageFile(string path) { Exec("photo.open_image", new { filePath = path }); IsWelcomeHubOpen = false; }
    public void LoadCubeLutFile(string path) => Exec("color.set_lut", new { target = GetTargetTypeString(), lutId = path, intensity = LutIntensity });

    public void Dispose()
    {
        _disposed = true;
        DisposeV9Systems();
        _playbackTimer.Stop();
        _autoSaveTimer.Stop();
        _toastTimer.Stop();
        _osc.Dispose();
        _deckServer.Dispose();
        _midi.Dispose();
        _watchFolder.Dispose();
        _webcam.Dispose();
        _latestFrame?.Dispose();
        _latestWebcamRaw?.Dispose();
        _latestWebcamGraded?.Dispose();
        _cachedWebcamBg?.Dispose();
        FfmpegBridge.ClearCache();
    }
}
