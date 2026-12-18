using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenCraft.Automation.Hardware;
using OpenCraft.Core;
using OpenCraft.Core.AI;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Hardware;
using OpenCraft.Core.Stickers;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Desktop.Services;
using OpenCraft.Rendering.Color;
using OpenCraft.Rendering.Media;
using SkiaSharp;

namespace OpenCraft.Desktop.ViewModels;

public sealed partial class StickerItemVm : ObservableObject
{
    public StickerKind Kind { get; }
    public string DisplayName { get; }
    public string Category { get; }
    [ObservableProperty] private Bitmap? _thumbnail;

    public StickerItemVm(StickerKind kind, string displayName, string category)
    {
        Kind = kind;
        DisplayName = displayName;
        Category = category;
    }
}

public sealed partial class StudioViewModel
{
    private int _stickerThumbsLoaded;
    private CameraDatabase _cameraDatabase = CameraProfileCatalog.CreateDefaultDatabase();
    private AiColorConfig _aiColorConfig = new();
    private volatile byte[]? _latestFrameJpeg;
    private DateTime _lastDraftThumbSavedUtc = DateTime.MinValue;

    // --- V8 Dynamic RGB Theme Engine (Default: Crimson Red) ---
    [ObservableProperty] private string _activeThemePreset = "Crimson";
    [ObservableProperty] private int _customAccentR = 255;
    [ObservableProperty] private int _customAccentG = 45;
    [ObservableProperty] private int _customAccentB = 70;

    public bool IsCrimsonTheme => ActiveThemePreset.Equals("Crimson", StringComparison.OrdinalIgnoreCase);
    public bool IsBlueTheme => ActiveThemePreset.Equals("CyberBlue", StringComparison.OrdinalIgnoreCase);
    public bool IsGreenTheme => ActiveThemePreset.Equals("EmeraldRgb", StringComparison.OrdinalIgnoreCase);
    public bool IsCyanTheme => ActiveThemePreset.Equals("NeonCyan", StringComparison.OrdinalIgnoreCase);

    // --- V8 Expanded Search & Filters (Stickers, Fonts, LUTs, Effects, Motion) ---
    [ObservableProperty] private string _textSearchQuery = string.Empty;
    [ObservableProperty] private string _fontSearchQuery = string.Empty;
    [ObservableProperty] private string _effectSearchQuery = string.Empty;
    [ObservableProperty] private string _selectedLutCategory = "Tous";
    [ObservableProperty] private string _selectedStickerCategory = "Tous";
    [ObservableProperty] private string _stickerSearchQuery = string.Empty;
    [ObservableProperty] private string _selectedMotionCategory = "Tous";

    public ObservableCollection<StickerItemVm> FilteredStickers { get; } = [];
    public ObservableCollection<LutPresetVm> FilteredLuts { get; } = [];
    public ObservableCollection<string> FilteredFonts { get; } = [];
    public ObservableCollection<MotionPresetVm> FilteredMotionPresets { get; } = [];

    public List<StickerItemVm> AllStickerVms { get; } = [];
    public IReadOnlyList<string> StickerCategories { get; } = StickerCatalog.Categories;
    public IReadOnlyList<string> LutCategories { get; } =
        ["Tous", "Cinéma", "Pellicule", "Caméra Log", "Portrait", "Paysage", "Monochrome", "Stylisé", "Vie", "Rétro"];
    public IReadOnlyList<string> MotionCategories { get; } = ["Tous", "Entrée / Sortie", "Boucle & FX"];

    // --- V8 Pro Camera Hardware JSON + USB PnP Detection ---
    public ObservableCollection<CameraProfile> ProCameraProfiles { get; } = [];
    public ObservableCollection<ConnectedCameraDevice> ConnectedCameras { get; } = [];
    [ObservableProperty] private string _cameraProStatusText = "Profils Nikon, Leica, Samsung, Sony, Canon, BMD, DJI, GoPro, Apple prêts";

    // --- V8 AI Colorimetry JSON & Local Pixel Analyzer ---
    public ObservableCollection<AiGradingStylePreset> AiColorStyles { get; } = [];
    [ObservableProperty] private AiGradingStylePreset? _selectedAiColorStyle;
    [ObservableProperty] private string _aiColorDiagnosticText = "Cliquez « Analyser IA » pour un diagnostic colorimétrique local + correction 1-clic.";
    [ObservableProperty] private bool _aiColorEnabled = true;

    // --- V8 Hardened Android Companion LAN + PIN + Live QR Code ---
    [ObservableProperty] private bool _remoteDeckAllowLan;
    [ObservableProperty] private string _remoteDeckPin = "482910";
    [ObservableProperty] private Bitmap? _companionQrBitmap;
    [ObservableProperty] private string _companionLanHint = "Démarrez le Companion Deck pour afficher le QR Code Android.";

    private void InitializeV8Systems()
    {
        // 1. Apply persisted UI Theme (Default Crimson Red #FF2D46)
        ActiveThemePreset = string.IsNullOrWhiteSpace(_workspaceConfig.UiThemePreset) ? "Crimson" : _workspaceConfig.UiThemePreset;
        CustomAccentR = _workspaceConfig.CustomAccentR;
        CustomAccentG = _workspaceConfig.CustomAccentG;
        CustomAccentB = _workspaceConfig.CustomAccentB;
        StudioThemeService.ApplyPreset(ActiveThemePreset, (byte)CustomAccentR, (byte)CustomAccentG, (byte)CustomAccentB);

        // 2. Load Stickers catalog (32 items)
        AllStickerVms.Clear();
        foreach (var item in StickerCatalog.Items)
            AllStickerVms.Add(new StickerItemVm(item.Kind, item.DisplayName, item.Category));

        // 3. Load Camera Profiles JSON (camera-profiles.json)
        string hwDir = Path.Combine(PresetsFolder, "HardwareProfiles");
        _cameraDatabase = CameraProfileCatalog.LoadOrDefault(hwDir);
        ProCameraProfiles.Clear();
        foreach (var p in _cameraDatabase.Profiles)
            ProCameraProfiles.Add(p);

        // 4. Load AI Colorimetry Config JSON (ai-color-config.json)
        string aiDir = Path.Combine(PresetsFolder, "AI");
        _aiColorConfig = AiColorConfigStore.LoadOrDefault(aiDir);
        AiColorEnabled = _aiColorConfig.Enabled;
        AiColorStyles.Clear();
        foreach (var s in _aiColorConfig.StylePresets)
            AiColorStyles.Add(s);
        SelectedAiColorStyle = AiColorStyles.FirstOrDefault(s => s.Id.Equals(_aiColorConfig.TargetStyle, StringComparison.OrdinalIgnoreCase))
                               ?? AiColorStyles.FirstOrDefault();

        // 5. Companion Security PIN & LAN Mode
        RemoteDeckAllowLan = _workspaceConfig.HardwareSync.RemoteDeckAllowLan;
        RemoteDeckPin = string.IsNullOrWhiteSpace(_workspaceConfig.HardwareSync.RemoteDeckPin)
            ? HardwareSyncConfig.GeneratePairingPin()
            : _workspaceConfig.HardwareSync.RemoteDeckPin;
        RefreshCompanionQrBitmap();
        RefreshV8FilteredLists();
    }

    partial void OnActiveThemePresetChanged(string value)
    {
        OnPropertyChanged(nameof(IsCrimsonTheme));
        OnPropertyChanged(nameof(IsBlueTheme));
        OnPropertyChanged(nameof(IsGreenTheme));
        OnPropertyChanged(nameof(IsCyanTheme));
    }

    partial void OnTextSearchQueryChanged(string value) => RefreshFilteredGalleries();
    partial void OnEffectSearchQueryChanged(string value) => RefreshFilteredGalleries();
    partial void OnFontSearchQueryChanged(string value) => RefreshFontFilter();
    partial void OnSelectedLutCategoryChanged(string value) => RefreshV8FilteredLists();
    partial void OnSelectedStickerCategoryChanged(string value) => RefreshV8FilteredLists();
    partial void OnStickerSearchQueryChanged(string value) => RefreshV8FilteredLists();
    partial void OnSelectedMotionCategoryChanged(string value) => RefreshV8FilteredLists();

    private void RefreshFontFilter()
    {
        FilteredFonts.Clear();
        string q = FontSearchQuery.Trim();
        foreach (string f in InstalledFonts)
        {
            if (string.IsNullOrEmpty(q) || f.Contains(q, StringComparison.OrdinalIgnoreCase))
                FilteredFonts.Add(f);
        }
    }

    private void RefreshV8FilteredLists()
    {
        RefreshFontFilter();

        FilteredLuts.Clear();
        foreach (var lut in BuiltInLutPresets)
        {
            if (SelectedLutCategory == "Tous" || lut.Category.Equals(SelectedLutCategory, StringComparison.OrdinalIgnoreCase))
                FilteredLuts.Add(lut);
        }

        FilteredStickers.Clear();
        string sq = StickerSearchQuery.Trim();
        foreach (var st in AllStickerVms)
        {
            bool catOk = SelectedStickerCategory == "Tous" || st.Category.Equals(SelectedStickerCategory, StringComparison.OrdinalIgnoreCase);
            bool qOk = string.IsNullOrEmpty(sq) || st.DisplayName.Contains(sq, StringComparison.OrdinalIgnoreCase);
            if (catOk && qOk) FilteredStickers.Add(st);
        }

        FilteredMotionPresets.Clear();
        foreach (var mp in MotionPresets)
        {
            bool isLoop = mp.Preset >= MotionPreset.PulseBeat;
            bool ok = SelectedMotionCategory == "Tous"
                || (SelectedMotionCategory == "Entrée / Sortie" && !isLoop)
                || (SelectedMotionCategory == "Boucle & FX" && isLoop);
            if (ok) FilteredMotionPresets.Add(mp);
        }
    }

    private void EnsureV8Thumbnails()
    {
        if (ActiveWorkspace == WorkspaceTab.Edit && EditDrawerTabIndex == 6)
        {
            LoadGroupOnce(ref _stickerThumbsLoaded, () =>
            {
                foreach (var st in AllStickerVms)
                {
                    if (_disposed) return;
                    PostBitmap(ThumbnailPreviewGenerator.RenderStickerThumbnailPng(st.Kind), bmp => st.Thumbnail = bmp);
                    Thread.Sleep(4);
                }
            });
        }
    }

    // --- Theme Commands ---
    [RelayCommand]
    private void SelectThemePreset(string presetId)
    {
        ActiveThemePreset = presetId;
        StudioThemeService.ApplyPreset(presetId, (byte)CustomAccentR, (byte)CustomAccentG, (byte)CustomAccentB);
        _workspaceConfig.UiThemePreset = presetId;
        try { _workspaceConfig.Save(); } catch { }
        ShowToast($"Thème studio « {presetId} » activé");
    }

    [RelayCommand]
    private void ApplyCustomRgbTheme()
    {
        ActiveThemePreset = "CustomRgb";
        byte r = (byte)Math.Clamp(CustomAccentR, 0, 255);
        byte g = (byte)Math.Clamp(CustomAccentG, 0, 255);
        byte b = (byte)Math.Clamp(CustomAccentB, 0, 255);
        StudioThemeService.ApplyPreset("CustomRgb", r, g, b);
        _workspaceConfig.UiThemePreset = "CustomRgb";
        _workspaceConfig.CustomAccentR = r;
        _workspaceConfig.CustomAccentG = g;
        _workspaceConfig.CustomAccentB = b;
        try { _workspaceConfig.Save(); } catch { }
        ShowToast($"Couleur RGB ({r}, {g}, {b}) appliquée");
    }

    // --- Category & Sticker Commands ---
    [RelayCommand] private void SelectLutCategory(string cat) => SelectedLutCategory = cat;
    [RelayCommand] private void SelectStickerCategory(string cat) => SelectedStickerCategory = cat;
    [RelayCommand] private void SelectMotionCategory(string cat) => SelectedMotionCategory = cat;

    [RelayCommand]
    private void AddSticker(StickerKind kind)
    {
        if (StudioDragDrop.WasJustDragging) return;
        Exec("timeline.add_sticker", new { kind = kind.ToString(), startSeconds = Session.Project.Timeline.PlayheadSeconds });
        ShowToast($"Sticker « {StickerCatalog.Items.FirstOrDefault(i => i.Kind == kind)?.DisplayName ?? kind.ToString()} » ajouté");
    }

    // --- Track Actions (Header Context Menu + Delete Track) ---
    public void HandleTrackAction(string? trackId, string action)
    {
        switch (action)
        {
            case "add_video": AddTimelineTrack("Video"); break;
            case "add_text": AddTimelineTrack("Text"); break;
            case "add_audio": AddTimelineTrack("Audio"); break;
            case "add_adjustment": AddTimelineTrack("Adjustment"); break;
            case "delete_track":
                if (!string.IsNullOrWhiteSpace(trackId))
                {
                    Exec("timeline.delete_track", new { trackId });
                    ShowToast("Piste supprimée");
                }
                break;
        }
    }

    // --- Pro Camera USB & Ingest Commands ---
    [RelayCommand]
    private void ScanConnectedCameras()
    {
        var devices = CameraHardwareService.ScanConnectedCameras(_cameraDatabase);
        ConnectedCameras.Clear();
        foreach (var d in devices)
            ConnectedCameras.Add(d);
        CameraProStatusText = devices.Count > 0
            ? $"{devices.Count} boîtier(s) / carte(s) pro détecté(s) (Nikon/Leica/Samsung/Sony...)"
            : $"Aucun boîtier USB/carte détecté — {_cameraDatabase.Profiles.Count} profils prêts dans camera-profiles.json";
        ShowToast(CameraProStatusText);
    }

    [RelayCommand]
    private async Task IngestCameraFileProAsync(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath)) return;
        if (string.IsNullOrWhiteSpace(Session.Project.FilePath))
        {
            var (doc, _) = ProjectLibraryService.CreateProjectDraft(BaseDraftsFolder, "Ingest Pro", Session.Project.Timeline.AspectRatio, Session.Project.Timeline.Fps, "Video");
            Session.ReplaceProject(doc, clearHistory: false);
        }

        string mediaDir = Path.Combine(Path.GetDirectoryName(Session.Project.FilePath!)!, "media");
        string proxiesDir = Path.Combine(Path.GetDirectoryName(Session.Project.FilePath!)!, "proxies");
        CameraProStatusText = $"Ingest SHA-256 en cours : {Path.GetFileName(fullPath)}...";

        var res = await CameraHardwareService.IngestMediaFileAsync(fullPath, mediaDir, proxiesDir, _cameraDatabase);
        CameraProStatusText = res.Message;
        if (!res.Success) { ShowToast(res.Message); return; }

        var asset = await ImportMediaFileCoreAsync(res.DestinationPath, autoPlaceIfEmpty: true);
        if (asset != null)
        {
            asset.ProxyFilePath = res.ProxyPath;
            asset.CameraProfileId = res.AppliedProfile?.Id;
            if (!string.IsNullOrWhiteSpace(res.RecommendedLutId) && !string.IsNullOrWhiteSpace(Session.Project.Timeline.SelectedClipId))
            {
                Exec("color.set_lut", new { target = "clip", clipId = Session.Project.Timeline.SelectedClipId, lutId = res.RecommendedLutId, intensity = 0.85f });
            }
        }
        ShowToast(res.Message);
    }

    [RelayCommand]
    private void OpenCameraProfilesJson()
    {
        string path = CameraProfileCatalog.EnsureProfileFile(Path.Combine(PresetsFolder, "HardwareProfiles"));
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    // --- AI Colorimetry Commands (Presets/AI/ai-color-config.json) ---
    [RelayCommand]
    private void AnalyzeAndApplyAiColor()
    {
        if (_latestFrame == null)
        {
            AiColorDiagnosticText = "Importez une image ou vidéo pour lancer l'analyse colorimétrique IA.";
            ShowToast(AiColorDiagnosticText);
            return;
        }
        try
        {
            string? styleId = SelectedAiColorStyle?.Id ?? _aiColorConfig.TargetStyle;
            var report = AiColorGradingService.AnalyzeFrame(_latestFrame, _aiColorConfig, styleId);
            AiColorDiagnosticText = report.DiagnosticSummary;

            string target = ColorTargetIndex switch { 1 => "master", 2 => "photo", _ => "clip" };
            var g = report.SuggestedGrade;
            Exec("color.set_primary", new
            {
                target,
                exposure = g.Exposure,
                contrast = g.Contrast,
                temperature = g.Temperature,
                tint = g.Tint,
                highlights = g.Highlights,
                shadows = g.Shadows,
                saturation = g.Saturation,
                vibrance = g.Vibrance
            });
            if (!string.IsNullOrWhiteSpace(report.RecommendedLutId))
                Exec("color.set_lut", new { target, lutId = report.RecommendedLutId, intensity = g.LutIntensity });

            ShowToast($"IA Couleur appliquée ({SelectedAiColorStyle?.DisplayName ?? styleId})");
        }
        catch (Exception ex)
        {
            AiColorDiagnosticText = $"Erreur analyse IA : {ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenAiColorConfigJson()
    {
        string path = AiColorConfigStore.EnsureConfigFile(Path.Combine(PresetsFolder, "AI"));
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    // --- Android Companion LAN & QR Commands ---
    [RelayCommand]
    private void RegenerateCompanionPin()
    {
        RemoteDeckPin = HardwareSyncConfig.GeneratePairingPin();
        _workspaceConfig.HardwareSync.RemoteDeckPin = RemoteDeckPin;
        try { _workspaceConfig.Save(); } catch { }
        if (_deckServer.IsRunning)
        {
            _deckServer.Start(RemoteDeckPort, RemoteDeckAllowLan, RemoteDeckPin);
            RemoteDeckUrl = _deckServer.LanCompanionUrl;
        }
        RefreshCompanionQrBitmap();
        ShowToast($"Nouveau PIN Companion : {RemoteDeckPin}");
    }

    [RelayCommand]
    private void OpenAndroidProjectFolder()
    {
        string[] candidates =
        [
            Path.Combine(Directory.GetCurrentDirectory(), "android", "OpenCraftCompanion"),
            Path.Combine(AppContext.BaseDirectory, "android", "OpenCraftCompanion")
        ];
        string? dir = candidates.FirstOrDefault(Directory.Exists);
        if (dir != null) OpenFolderInOs(dir);
        else ShowToast("Ouvrez l'URL QR sur Chrome Android et cliquez « Installer sur l'écran d'accueil »");
    }

    private void RefreshCompanionQrBitmap()
    {
        try
        {
            string url = _deckServer.IsRunning
                ? _deckServer.LanCompanionUrl
                : $"http://{RemoteDeckServer.GetPrimaryLocalIpv4() ?? "127.0.0.1"}:{RemoteDeckPort}/?pin={RemoteDeckPin}";
            CompanionQrBitmap = QrCodeRenderer.RenderUrlQrBitmap(url, 176);
            CompanionLanHint = _deckServer.IsRunning
                ? (_deckServer.LanEnabled
                    ? $"Scannez sur Android (même Wi-Fi) • PIN : {RemoteDeckPin}"
                    : $"Localhost actif ({_deckServer.BaseUrl}) • Lancez en Admin pour Wi-Fi LAN ou utilisez adb reverse tcp:{RemoteDeckPort} tcp:{RemoteDeckPort}")
                : $"Cliquez « Démarrer Deck » puis scannez ce QR Code sur Android (PIN {RemoteDeckPin})";
        }
        catch { }
    }

    // --- Project Cover Thumbnail & Live Mobile Preview JPEG ---
    private void UpdateCachedPreviewAndDraftThumbnail(SKImage? rendered, ProjectDocument snap)
    {
        if (rendered == null) return;
        try
        {
            // Encode fast compact JPEG for Android Companion /api/preview.jpg whenever deck is active
            if (_deckServer.IsRunning)
            {
                var jInfo = new SKImageInfo(480, Math.Max(180, (int)(480.0 * rendered.Height / Math.Max(1, rendered.Width))), SKColorType.Rgba8888, SKAlphaType.Premul);
                using var surf = SKSurface.Create(jInfo);
                surf.Canvas.DrawImage(rendered, new SKRect(0, 0, jInfo.Width, jInfo.Height), new SKSamplingOptions(SKFilterMode.Linear));
                using var small = surf.Snapshot();
                using var jData = small.Encode(SKEncodedImageFormat.Jpeg, 72);
                _latestFrameJpeg = jData.ToArray();
            }

            // Auto-save real project cover preview (thumbnail.png) when project has media/clips
            bool hasContent = snap.MediaBin.Count > 0 || snap.Timeline.Tracks.Any(t => t.Clips.Count > 0);
            if (hasContent && !string.IsNullOrWhiteSpace(snap.FilePath) &&
                (DateTime.UtcNow - _lastDraftThumbSavedUtc).TotalSeconds > 3.0)
            {
                _lastDraftThumbSavedUtc = DateTime.UtcNow;
                SaveImageAsDraftThumbnail(rendered, snap);
            }
        }
        catch { }
    }

    private void SaveCurrentDraftThumbnailNow()
    {
        if (_latestFrame == null || string.IsNullOrWhiteSpace(Session.Project.FilePath)) return;
        try
        {
            SaveImageAsDraftThumbnail(_latestFrame, Session.Project);
        }
        catch { }
    }

    private static void SaveImageAsDraftThumbnail(SKImage frame, ProjectDocument doc)
    {
        var tInfo = new SKImageInfo(320, 180, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surf = SKSurface.Create(tInfo);
        float scale = Math.Max((float)tInfo.Width / frame.Width, (float)tInfo.Height / frame.Height);
        float dw = frame.Width * scale;
        float dh = frame.Height * scale;
        surf.Canvas.DrawImage(frame, new SKRect((tInfo.Width - dw) * 0.5f, (tInfo.Height - dh) * 0.5f, (tInfo.Width + dw) * 0.5f, (tInfo.Height + dh) * 0.5f), new SKSamplingOptions(SKFilterMode.Linear));
        using var snap = surf.Snapshot();
        using var data = snap.Encode(SKEncodedImageFormat.Png, 85);
        ProjectLibraryService.SaveDraftThumbnail(doc, data.ToArray());
    }
}
