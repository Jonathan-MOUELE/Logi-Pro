using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenCraft.Core.Photo;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Desktop.Services;
using OpenCraft.Rendering.Media;
using SkiaSharp;

namespace OpenCraft.Desktop.ViewModels;

public sealed record StockLibraryItemVm(string Id, string Name, string Category, string PresetKey, string AccentHex);

public sealed partial class StudioViewModel
{
    private DispatcherTimer? _resourceTelemetryTimer;
    private bool _syncingAccentHex;
    private SKImage? _sourcePreviewImage;

    // --- V9 Resource Governor (RAM / Disk / Single Heavy Module Mode) ---
    [ObservableProperty] private bool _singleActiveHeavyModuleMode = true;
    [ObservableProperty] private int _maxCacheRamMb = 1024;
    [ObservableProperty] private int _maxDiskCacheMb = 512;
    [ObservableProperty] private string _resourceRamDisplay = "RAM : -- Mo • Éco";

    // --- V9 Color Wheel Sync for Custom Accent RGB ---
    [ObservableProperty] private string _customAccentHex = "#FF2D46";

    // --- V9 Share Link & Platforms Modal ---
    [ObservableProperty] private bool _isShareModalOpen;
    [ObservableProperty] private string _shareDirectLink = "http://127.0.0.1:17890/api/exports/latest";
    [ObservableProperty] private string _shareStatusHint = "Exportez votre montage dans l'onglet Exporter puis ouvrez la plateforme ou partagez le lien Wi-Fi local.";

    // --- V9 Source Monitor (Double-Click Media Pool Item -> Instant Preview in Player!) ---
    [ObservableProperty] private bool _isSourceMonitorPreviewActive;
    [ObservableProperty] private string _sourcePreviewLabel = string.Empty;

    // --- V9 Media Pool Sub-Tabs (0 = Projet, 1 = Bibliothèque CapCut) ---
    [ObservableProperty] private int _mediaPoolSubTabIndex;
    public bool IsProjectMediaSubTab => MediaPoolSubTabIndex == 0;
    public bool IsLibraryMediaSubTab => MediaPoolSubTabIndex == 1;

    public IReadOnlyList<StockLibraryItemVm> StockLibraryItems { get; } =
    [
        new("lib_cinema_ocean", "Paysage Cinéma", "Arrière-plans", ProceduralMediaGenerator.CinematicLandscapePreset, "#0EA5E9"),
        new("lib_neon_cyber", "Néon Cyberpunk", "Arrière-plans", ProceduralMediaGenerator.NeonCyberMotionPreset, "#EC4899"),
        new("lib_skin_chart", "Studio Portrait", "Arrière-plans", ProceduralMediaGenerator.SkinToneChartPreset, "#F59E0B"),
        new("lib_smpte_bars", "Mire Couleurs TV", "Intro & Fin", ProceduralMediaGenerator.SmpteBarsPreset, "#2D8CFF"),
        new("lib_greenscreen", "Fond Vert Chroma", "Fond Vert", "green_screen", "#10E88A"),
        new("lib_dark_matte", "Fond Noir Studio", "Intro & Fin", "studio_black", "#6366F1")
    ];

    // --- V9 CapCut Captions / Sous-titres ---
    [ObservableProperty] private string _captionDraftText = "Bienvenue dans mon montage Logi Pro !";
    [ObservableProperty] private string _captionLanguage = "Français";
    [ObservableProperty] private bool _bilingualCaptionsEnabled;
    public IReadOnlyList<string> CaptionLanguages { get; } = ["Français", "English", "Español", "Deutsch", "日本語", "العربية"];

    // --- V9 Flex Layout Modes (CapCut: Default, Media, Attributes, Vertical, Reset) ---
    [ObservableProperty] private string _editLayoutPreset = "Default";
    [ObservableProperty] private GridLength _editLeftColWidth = new(432);
    [ObservableProperty] private GridLength _editRightColWidth = new(302);
    [ObservableProperty] private GridLength _editTimelineRowHeight = new(268);

    // --- V9 Simple CapCut 3-Track Mode vs Pro Multi-Track Mode ---
    [ObservableProperty] private bool _simpleTimelineMode = true;
    public string SimpleTimelineModeLabel => SimpleTimelineMode ? "Mode Simple (3 pistes)" : "Mode Pro (Multipiste)";
    public bool ShowProTrackAddButtons => !SimpleTimelineMode;

    private void InitializeV9Systems()
    {
        SingleActiveHeavyModuleMode = _workspaceConfig.SingleActiveHeavyModuleMode;
        MaxCacheRamMb = _workspaceConfig.MaxCacheRamMb;
        MaxDiskCacheMb = _workspaceConfig.MaxDiskCacheMb;
        SimpleTimelineMode = _workspaceConfig.SimpleTimelineMode;
        ApplyEditLayout(_workspaceConfig.EditLayoutPreset);

        var gov = StudioResourceGovernor.Shared;
        gov.SingleActiveHeavyModuleMode = SingleActiveHeavyModuleMode;
        gov.MaxCacheRamMb = MaxCacheRamMb;
        gov.MaxDiskCacheMb = MaxDiskCacheMb;
        gov.RegisterModuleReleaser(HandleResourceModuleRelease);

        _syncingAccentHex = true;
        CustomAccentHex = $"#{CustomAccentR:X2}{CustomAccentG:X2}{CustomAccentB:X2}";
        _syncingAccentHex = false;

        _resourceTelemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _resourceTelemetryTimer.Tick += (_, _) => RefreshResourceTelemetry();
        _resourceTelemetryTimer.Start();
        RefreshResourceTelemetry();
        InitializeV9ColorAndFilters();

        // Enforce disk cache limit asynchronously on startup (never bloat SSD)
        _ = Task.Run(() =>
        {
            long maxBytes = Math.Max(128L, MaxDiskCacheMb) * 1024L * 1024L;
            StudioResourceGovernor.EnforceDiskCacheLimit(_workspaceConfig.CacheFolder, maxBytes);
            StudioResourceGovernor.EnforceDiskCacheLimit(_workspaceConfig.ProxiesFolder, maxBytes * 2);
        });
    }

    private void DisposeV9Systems()
    {
        _resourceTelemetryTimer?.Stop();
        _sourcePreviewImage?.Dispose();
        _sourcePreviewImage = null;
        DisposeAudioAndComposer();
    }

    partial void DisposeAudioAndComposer();
    partial void StopAudioEngineIfIdle(string activeModule);

    partial void OnMediaPoolSubTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsProjectMediaSubTab));
        OnPropertyChanged(nameof(IsLibraryMediaSubTab));
    }

    partial void OnSimpleTimelineModeChanged(bool value)
    {
        OnPropertyChanged(nameof(SimpleTimelineModeLabel));
        OnPropertyChanged(nameof(ShowProTrackAddButtons));
        _workspaceConfig.SimpleTimelineMode = value;
        try { _workspaceConfig.Save(); } catch { }
        ApplySimpleOrProTimelineTracks(value);
    }

    [RelayCommand]
    private void SelectMediaPoolSubTab(string idxStr)
    {
        if (int.TryParse(idxStr, out int idx)) MediaPoolSubTabIndex = idx;
    }

    [RelayCommand]
    private void ToggleSimpleTimelineMode()
    {
        SimpleTimelineMode = !SimpleTimelineMode;
        ShowToast(SimpleTimelineMode
            ? "Mode Simple activé (3 pistes essentielles : Texte, Vidéo, Audio)"
            : "Mode Pro activé (Multipiste V1/V2/T1/ADJ/A1 + boutons ajout piste)");
    }

    private void ApplySimpleOrProTimelineTracks(bool simple)
    {
        var tracks = Session.Project.Timeline.Tracks;
        if (simple)
        {
            // Keep T1, V1, A1 + any track that actually has clips (never delete user clips!)
            for (int i = tracks.Count - 1; i >= 0; i--)
            {
                var tr = tracks[i];
                if (tr.Clips.Count > 0) continue;
                bool isCore = (tr.Kind == TrackKind.Video && tracks.FirstOrDefault(x => x.Kind == TrackKind.Video) == tr)
                    || (tr.Kind == TrackKind.Text && tracks.FirstOrDefault(x => x.Kind == TrackKind.Text) == tr)
                    || (tr.Kind == TrackKind.Audio && tracks.FirstOrDefault(x => x.Kind == TrackKind.Audio) == tr);
                if (!isCore) tracks.RemoveAt(i);
            }
        }
        else
        {
            if (tracks.Count(t => t.Kind == TrackKind.Video) < 2)
                tracks.Add(new TimelineTrack { Name = "V2 Incrustation", Kind = TrackKind.Video });
            if (!tracks.Any(t => t.Kind == TrackKind.Adjustment))
                tracks.Add(new TimelineTrack { Name = "ADJ Réglage", Kind = TrackKind.Adjustment });
        }
        TimelineUpdated?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void SelectEditLayout(string preset)
    {
        ApplyEditLayout(preset);
        _workspaceConfig.EditLayoutPreset = EditLayoutPreset;
        try { _workspaceConfig.Save(); } catch { }
        ShowToast($"Disposition « {EditLayoutPreset} » appliquée");
    }

    private void ApplyEditLayout(string preset)
    {
        EditLayoutPreset = string.IsNullOrWhiteSpace(preset) ? "Default" : preset;
        switch (EditLayoutPreset)
        {
            case "Media":
                EditLeftColWidth = new GridLength(560);
                EditRightColWidth = new GridLength(250);
                EditTimelineRowHeight = new GridLength(250);
                break;
            case "Attributes":
                EditLeftColWidth = new GridLength(310);
                EditRightColWidth = new GridLength(430);
                EditTimelineRowHeight = new GridLength(250);
                break;
            case "Vertical":
                EditLeftColWidth = new GridLength(390);
                EditRightColWidth = new GridLength(320);
                EditTimelineRowHeight = new GridLength(210);
                break;
            default: // Default / Reset
                EditLayoutPreset = "Default";
                EditLeftColWidth = new GridLength(432);
                EditRightColWidth = new GridLength(302);
                EditTimelineRowHeight = new GridLength(268);
                break;
        }
    }

    // --- Double-Click Media Asset -> Instant Source Monitor Preview ---
    [RelayCommand]
    public void PreviewMediaAsset(string assetId)
    {
        var asset = Session.Project.MediaBin.FirstOrDefault(a => a.Id == assetId);
        if (asset == null) return;

        if (asset.Kind == MediaKind.Audio && !string.IsNullOrWhiteSpace(asset.FilePath) && File.Exists(asset.FilePath))
        {
            LoadAudioFileIntoEditor(asset.FilePath);
            ToggleAudioEditorPlayCommand.Execute(null);
            ShowToast($"Écoute aperçu audio : {asset.Name}");
            return;
        }

        try
        {
            SKImage? preview = null;
            if (!string.IsNullOrWhiteSpace(asset.FilePath) && File.Exists(asset.FilePath))
            {
                if (asset.Kind == MediaKind.Image)
                    preview = FfmpegBridge.ImportAndDecodeImage(asset.FilePath, 1920);
                else
                    preview = FfmpegBridge.DecodeVideoFrame(asset.FilePath, 0.25, 1280, 720);
            }
            preview ??= ProceduralMediaGenerator.RenderProceduralFrame(asset.ProceduralPreset ?? ProceduralMediaGenerator.CinematicLandscapePreset, 1280, 720, 0.5);

            _sourcePreviewImage?.Dispose();
            _sourcePreviewImage = preview;
            SourcePreviewLabel = $"Aperçu source : {asset.Name} ({asset.Width}×{asset.Height})";
            IsSourceMonitorPreviewActive = true;
            OnPropertyChanged(nameof(ShowEmptyTimelinePrompt));
            RenderCurrentFrame();
            ShowToast($"Aperçu immédiat : {asset.Name}");
        }
        catch (Exception ex)
        {
            ShowToast($"Aperçu impossible : {ex.Message}");
        }
    }

    [RelayCommand]
    private void ExitSourcePreview()
    {
        IsSourceMonitorPreviewActive = false;
        OnPropertyChanged(nameof(ShowEmptyTimelinePrompt));
        _sourcePreviewImage?.Dispose();
        _sourcePreviewImage = null;
        RenderCurrentFrame();
    }

    [RelayCommand]
    private void AddStockLibraryItem(string presetKey)
    {
        Exec("media.add_procedural", new { preset = presetKey });
        var latest = Session.Project.MediaBin.LastOrDefault();
        if (latest != null) Exec("timeline.add_clip", new { assetId = latest.Id });
        ShowToast("Élément Bibliothèque ajouté à la timeline");
    }

    [RelayCommand]
    private void AddQuickCaption()
    {
        string txt = string.IsNullOrWhiteSpace(CaptionDraftText) ? "Sous-titre Logi Pro" : CaptionDraftText.Trim();
        if (BilingualCaptionsEnabled) txt += "\n(Subtitle EN)";
        Exec("timeline.add_text_clip", new { preset = "viral_subtitle", text = txt, startSeconds = Session.Project.Timeline.PlayheadSeconds });
        RightInspectorTabIndex = 1;
        ShowToast($"Sous-titre ({CaptionLanguage}) ajouté à la timeline");
    }

    // --- Fix Photo Workspace "Déplacer / Échelle (V)" auto-selecting image/text layer on click ---
    public void AutoSelectMovablePhotoLayerAtCanvas()
    {
        var doc = Session.Project.GetActivePhotoDocument();
        if (doc == null || doc.Layers.Count == 0) return;
        var active = doc.GetActiveLayer();
        if (active != null && active.Visible && active.Kind != PhotoLayerKind.Adjustment)
            return;

        // If active layer is Adjustment (non-movable) or hidden, auto-select top-most visible Image/Text/Raster layer!
        var movable = doc.Layers.LastOrDefault(l => l.Visible && l.Kind is PhotoLayerKind.Image or PhotoLayerKind.Text or PhotoLayerKind.Raster);
        if (movable != null)
        {
            SelectPhotoLayer(movable.Id);
            ShowToast($"Calque « {movable.Name} » sélectionné — glissez pour déplacer ou redimensionner");
        }
    }

    private void OnWorkspaceSwitchedResourceGuard(WorkspaceTab target)
    {
        if (target is not (WorkspaceTab.Edit or WorkspaceTab.Color or WorkspaceTab.Effects) && IsPlaying)
            TogglePlayPause();

        StudioResourceGovernor.Shared.NotifyWorkspaceActivated(target.ToString());
        RefreshResourceTelemetry();
    }

    private void HandleResourceModuleRelease(string activeModule)
    {
        if (activeModule == "__TRIM_ALL__")
        {
            _compositor.ClearImageCache();
            FfmpegBridge.ClearCache();
            FilterThumbnailGenerator.ClearCache();
            OpenCraft.Rendering.Stickers.StickerOverlayRenderer.ClearCache();
            StopAudioEngineIfIdle("__TRIM_ALL__");
            return;
        }

        if (activeModule is nameof(WorkspaceTab.Photo) or nameof(WorkspaceTab.Audio) or nameof(WorkspaceTab.Composer))
            _compositor.ClearImageCache();

        StopAudioEngineIfIdle(activeModule);
    }

    private void RefreshResourceTelemetry()
    {
        var snap = StudioResourceGovernor.Shared.GetSnapshot();
        string modeTag = snap.EcoMode ? "Éco" : "Multi";
        ResourceRamDisplay = $"RAM {snap.WorkingSetMb:F0}/{snap.BudgetMb} Mo • {modeTag}";
        if (snap.IsHighPressure && AutoClearCache)
            _compositor.ClearImageCache();
    }

    partial void OnSingleActiveHeavyModuleModeChanged(bool value)
    {
        StudioResourceGovernor.Shared.SingleActiveHeavyModuleMode = value;
        _workspaceConfig.SingleActiveHeavyModuleMode = value;
        try { _workspaceConfig.Save(); } catch { }
        RefreshResourceTelemetry();
    }

    partial void OnMaxCacheRamMbChanged(int value)
    {
        StudioResourceGovernor.Shared.MaxCacheRamMb = value;
        _workspaceConfig.MaxCacheRamMb = value;
        try { _workspaceConfig.Save(); } catch { }
        RefreshResourceTelemetry();
    }

    partial void OnMaxDiskCacheMbChanged(int value)
    {
        StudioResourceGovernor.Shared.MaxDiskCacheMb = value;
        _workspaceConfig.MaxDiskCacheMb = value;
        try { _workspaceConfig.Save(); } catch { }
    }

    partial void OnCustomAccentHexChanged(string value)
    {
        if (_syncingAccentHex) return;
        if (!string.IsNullOrWhiteSpace(value) && Color.TryParse(value, out var col))
        {
            _syncingAccentHex = true;
            CustomAccentR = col.R;
            CustomAccentG = col.G;
            CustomAccentB = col.B;
            _syncingAccentHex = false;
            ApplyCustomRgbThemeCommand.Execute(null);
        }
    }

    [RelayCommand]
    private void FreeMemoryNow()
    {
        StudioResourceGovernor.Shared.ForceTrimMemory(aggressiveGc: true);
        long maxBytes = Math.Max(128L, MaxDiskCacheMb) * 1024L * 1024L;
        long freedDisk = StudioResourceGovernor.EnforceDiskCacheLimit(_workspaceConfig.CacheFolder, maxBytes);
        RefreshResourceTelemetry();
        string diskMsg = freedDisk > 0 ? $" (+{freedDisk / (1024.0 * 1024.0):F1} Mo disque)" : "";
        ShowToast($"Caches RAM libérés{diskMsg}");
    }

    [RelayCommand]
    private void ToggleShareModal()
    {
        IsShareModalOpen = !IsShareModalOpen;
        if (IsShareModalOpen)
        {
            string baseUrl = _deckServer.IsRunning ? _deckServer.LanCompanionUrl.TrimEnd('/') : $"http://127.0.0.1:{RemoteDeckPort}";
            ShareDirectLink = $"{baseUrl}/api/exports/latest?pin={RemoteDeckPin}";
            ShareStatusHint = _deckServer.IsRunning
                ? $"Serveur Wi-Fi actif — lien prêt pour Android, iOS ou navigateur local (PIN {RemoteDeckPin})."
                : "Astuce : activez le serveur Companion dans Sync Pro pour activer le lien de téléchargement Wi-Fi direct.";
        }
    }

    [RelayCommand]
    private void OpenLastExportFolder()
    {
        string dir = Path.Combine(BaseDraftsFolder, SanitizeFolderName(ProjectTitle), "exports");
        if (!Directory.Exists(dir)) dir = BaseDraftsFolder;
        Directory.CreateDirectory(dir);
        OpenFolderInOs(dir);
    }

    [RelayCommand]
    private void OpenSharePlatform(string platform)
    {
        string url = platform.ToLowerInvariant() switch
        {
            "youtube" => "https://studio.youtube.com/",
            "tiktok" => "https://www.tiktok.com/creator-center/upload",
            "instagram" => "https://www.instagram.com/",
            "x" => "https://x.com/compose/post",
            "drive" => "https://drive.google.com/drive/my-drive",
            "soundcloud" => "https://soundcloud.com/upload",
            _ => ""
        };
        if (string.IsNullOrEmpty(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            ShowToast($"Ouverture de {platform} dans le navigateur...");
        }
        catch
        {
            ShowToast($"Impossible d'ouvrir {platform}.");
        }
    }

    private static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string clean = new(name.Where(c => !invalid.Contains(c)).ToArray());
        return string.IsNullOrWhiteSpace(clean) ? "Sans_titre" : clean;
    }
}
