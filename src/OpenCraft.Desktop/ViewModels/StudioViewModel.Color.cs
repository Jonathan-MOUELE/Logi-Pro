using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Timeline;
using OpenCraft.Rendering.Media;

namespace OpenCraft.Desktop.ViewModels;

public sealed partial class ProFilterItemVm : ObservableObject
{
    public string Id { get; }
    public string Name { get; }
    public string Category { get; }
    public string Description { get; }
    [ObservableProperty] private Bitmap? _thumbnail;

    public ProFilterItemVm(ProFilterPreset preset)
    {
        Id = preset.Id;
        Name = preset.Name;
        Category = preset.Category;
        Description = preset.Description;
    }
}

public sealed partial class ActiveClipFilterVm : ObservableObject
{
    private readonly StudioViewModel _studio;
    public string NodeId { get; }
    public string FilterId { get; }
    public string DisplayName { get; }
    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private float _intensity;
    private bool _syncing;

    public ActiveClipFilterVm(StudioViewModel studio, ClipFilterNode node)
    {
        _studio = studio;
        NodeId = node.Id;
        FilterId = node.FilterId;
        DisplayName = node.DisplayName;
        _syncing = true;
        _enabled = node.Enabled;
        _intensity = node.Intensity;
        _syncing = false;
    }

    partial void OnEnabledChanged(bool value) { if (!_syncing) _studio.ToggleClipFilter(NodeId, value); }
    partial void OnIntensityChanged(float value) { if (!_syncing) _studio.SetClipFilterIntensity(NodeId, value); }

    [RelayCommand] private void ResetIntensity() => Intensity = 0.85f;
    [RelayCommand] private void Remove() => _studio.RemoveClipFilter(NodeId);
}

public sealed partial class StudioViewModel
{
    private int _proFilterThumbsBatch;

    // --- V9 Pro Film Grain Editor Properties ---
    [ObservableProperty] private float _gradeGrainSize = 1.0f;
    [ObservableProperty] private float _gradeGrainRoughness = 0.5f;
    [ObservableProperty] private float _gradeGrainShadow = 1.2f;
    [ObservableProperty] private float _gradeGrainMid = 1.0f;
    [ObservableProperty] private float _gradeGrainHigh = 0.45f;
    [ObservableProperty] private float _gradeGrainChroma = 0.18f;
    [ObservableProperty] private bool _gradeGrainAnimated = true;

    // --- V9 Optics, Halation, Bloom, Chromatic Aberration, Vignette Color, Split Toning, Channel Mixer ---
    [ObservableProperty] private float _gradeSharpen;
    [ObservableProperty] private float _gradeHalationThreshold = 0.72f;
    [ObservableProperty] private string _gradeHalationTintHex = "#FF3B1F";
    [ObservableProperty] private float _gradeBloomAmount;
    [ObservableProperty] private float _gradeBloomThreshold = 0.75f;
    [ObservableProperty] private float _gradeChromaticAberration;
    [ObservableProperty] private float _gradeClarity;
    [ObservableProperty] private float _gradeDehaze;
    [ObservableProperty] private float _gradeBlackFade;
    [ObservableProperty] private float _gradeVignetteRoundness = 0.5f;
    [ObservableProperty] private string _gradeVignetteColorHex = "#000000";

    [ObservableProperty] private string _gradeSplitShadowHex = "#1A3A5C";
    [ObservableProperty] private string _gradeSplitHighlightHex = "#FFCC88";
    [ObservableProperty] private float _gradeSplitShadowStrength;
    [ObservableProperty] private float _gradeSplitHighlightStrength;
    [ObservableProperty] private float _gradeSplitBalance;

    [ObservableProperty] private float _gradeChannelRR = 1f;
    [ObservableProperty] private float _gradeChannelGG = 1f;
    [ObservableProperty] private float _gradeChannelBB = 1f;

    // --- V9 168 Pro Filters Library + Stackable Clip Filters ---
    [ObservableProperty] private string _proFilterCategory = "Tous";
    [ObservableProperty] private string _proFilterSearchQuery = string.Empty;
    [ObservableProperty] private float _newFilterIntensity = 0.85f;

    public IReadOnlyList<FilmGrainPresetDefinition> FilmGrainPresets => ProFilterCatalog.GrainPresets;
    public IReadOnlyList<string> ProFilterCategories => ProFilterCatalog.Categories;
    public List<ProFilterItemVm> AllProFilterVms { get; } = [];
    public ObservableCollection<ProFilterItemVm> FilteredProFilters { get; } = [];
    public ObservableCollection<ActiveClipFilterVm> ActiveClipFilters { get; } = [];

    private void InitializeV9ColorAndFilters()
    {
        AllProFilterVms.Clear();
        foreach (var preset in ProFilterCatalog.Filters)
            AllProFilterVms.Add(new ProFilterItemVm(preset));
        RefreshProFilterGallery();
    }

    partial void OnProFilterCategoryChanged(string value) => RefreshProFilterGallery();
    partial void OnProFilterSearchQueryChanged(string value) => RefreshProFilterGallery();

    [RelayCommand]
    private void SelectProFilterCategory(string cat) => ProFilterCategory = cat;

    private void RefreshProFilterGallery()
    {
        FilteredProFilters.Clear();
        string q = ProFilterSearchQuery.Trim();
        foreach (var f in AllProFilterVms)
        {
            bool catOk = ProFilterCategory == "Tous" || f.Category.Equals(ProFilterCategory, StringComparison.OrdinalIgnoreCase);
            bool qOk = string.IsNullOrEmpty(q) || f.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || f.Description.Contains(q, StringComparison.OrdinalIgnoreCase);
            if (catOk && qOk) FilteredProFilters.Add(f);
        }
        EnsureVisibleProFilterThumbnails();
    }

    public void EnsureVisibleProFilterThumbnails()
    {
        // Lazy-load thumbnails ONLY for visible filtered items (max 48 per burst to protect RAM/CPU)
        var missing = FilteredProFilters.Where(f => f.Thumbnail == null).Take(48).ToList();
        if (missing.Count == 0) return;
        int batch = Interlocked.Increment(ref _proFilterThumbsBatch);
        _ = Task.Run(() =>
        {
            foreach (var item in missing)
            {
                if (_disposed || _proFilterThumbsBatch != batch) return;
                try
                {
                    var png = FilterThumbnailGenerator.RenderFilterThumbnailPng(item.Id);
                    PostBitmap(png, bmp => item.Thumbnail = bmp);
                }
                catch { }
                Thread.Sleep(5);
            }
        });
    }

    public void SyncV9ColorAndFilterStack(ColorGradeSettings? grade, TimelineClip? clip)
    {
        if (grade != null)
        {
            _suppressSync = true;
            GradeGrainSize = grade.FilmGrainSize;
            GradeGrainRoughness = grade.FilmGrainRoughness;
            GradeGrainShadow = grade.FilmGrainShadowWeight;
            GradeGrainMid = grade.FilmGrainMidtoneWeight;
            GradeGrainHigh = grade.FilmGrainHighlightWeight;
            GradeGrainChroma = grade.FilmGrainChroma;
            GradeGrainAnimated = grade.FilmGrainAnimated;
            GradeSharpen = grade.SharpenAmount;
            GradeHalationThreshold = grade.HalationThreshold;
            GradeHalationTintHex = grade.HalationTintHex;
            GradeBloomAmount = grade.BloomAmount;
            GradeBloomThreshold = grade.BloomThreshold;
            GradeChromaticAberration = grade.ChromaticAberration;
            GradeClarity = grade.ClarityAmount;
            GradeDehaze = grade.DehazeAmount;
            GradeBlackFade = grade.BlackFade;
            GradeVignetteRoundness = grade.VignetteRoundness;
            GradeVignetteColorHex = grade.VignetteColorHex;
            GradeSplitShadowHex = grade.SplitShadowColorHex;
            GradeSplitHighlightHex = grade.SplitHighlightColorHex;
            GradeSplitShadowStrength = grade.SplitShadowStrength;
            GradeSplitHighlightStrength = grade.SplitHighlightStrength;
            GradeSplitBalance = grade.SplitBalance;
            GradeChannelRR = grade.ChannelRR;
            GradeChannelGG = grade.ChannelGG;
            GradeChannelBB = grade.ChannelBB;
            _suppressSync = false;
        }

        ActiveClipFilters.Clear();
        var targetClip = clip ?? Session.Project.Timeline.FindClip(Session.Project.Timeline.SelectedClipId, out _);
        if (targetClip != null)
        {
            foreach (var f in targetClip.Filters)
                ActiveClipFilters.Add(new ActiveClipFilterVm(this, f));
        }
    }

    private void PushProFinishing()
    {
        if (_suppressSync) return;
        Exec("color.set_pro_finishing", new
        {
            target = GetTargetTypeString(),
            grainAmount = GradeGrain,
            grainSize = GradeGrainSize,
            grainRoughness = GradeGrainRoughness,
            grainShadow = GradeGrainShadow,
            grainMid = GradeGrainMid,
            grainHigh = GradeGrainHigh,
            grainChroma = GradeGrainChroma,
            grainAnimated = GradeGrainAnimated,
            halationAmount = GradeHalation,
            halationThreshold = GradeHalationThreshold,
            halationTintHex = GradeHalationTintHex,
            bloomAmount = GradeBloomAmount,
            bloomThreshold = GradeBloomThreshold,
            chromaticAberration = GradeChromaticAberration,
            clarity = GradeClarity,
            dehaze = GradeDehaze,
            sharpen = GradeSharpen,
            blackFade = GradeBlackFade,
            vignetteRoundness = GradeVignetteRoundness,
            vignetteColorHex = GradeVignetteColorHex,
            splitShadowHex = GradeSplitShadowHex,
            splitHighlightHex = GradeSplitHighlightHex,
            splitShadowStrength = GradeSplitShadowStrength,
            splitHighlightStrength = GradeSplitHighlightStrength,
            splitBalance = GradeSplitBalance,
            channelRR = GradeChannelRR,
            channelGG = GradeChannelGG,
            channelBB = GradeChannelBB
        });
    }

    partial void OnGradeGrainSizeChanged(float value) => PushProFinishing();
    partial void OnGradeGrainRoughnessChanged(float value) => PushProFinishing();
    partial void OnGradeGrainShadowChanged(float value) => PushProFinishing();
    partial void OnGradeGrainMidChanged(float value) => PushProFinishing();
    partial void OnGradeGrainHighChanged(float value) => PushProFinishing();
    partial void OnGradeGrainChromaChanged(float value) => PushProFinishing();
    partial void OnGradeGrainAnimatedChanged(bool value) => PushProFinishing();
    partial void OnGradeSharpenChanged(float value) => PushProFinishing();
    partial void OnGradeHalationThresholdChanged(float value) => PushProFinishing();
    partial void OnGradeHalationTintHexChanged(string value) => PushProFinishing();
    partial void OnGradeBloomAmountChanged(float value) => PushProFinishing();
    partial void OnGradeBloomThresholdChanged(float value) => PushProFinishing();
    partial void OnGradeChromaticAberrationChanged(float value) => PushProFinishing();
    partial void OnGradeClarityChanged(float value) => PushProFinishing();
    partial void OnGradeDehazeChanged(float value) => PushProFinishing();
    partial void OnGradeBlackFadeChanged(float value) => PushProFinishing();
    partial void OnGradeVignetteRoundnessChanged(float value) => PushProFinishing();
    partial void OnGradeVignetteColorHexChanged(string value) => PushProFinishing();
    partial void OnGradeSplitShadowHexChanged(string value) => PushProFinishing();
    partial void OnGradeSplitHighlightHexChanged(string value) => PushProFinishing();
    partial void OnGradeSplitShadowStrengthChanged(float value) => PushProFinishing();
    partial void OnGradeSplitHighlightStrengthChanged(float value) => PushProFinishing();
    partial void OnGradeSplitBalanceChanged(float value) => PushProFinishing();
    partial void OnGradeChannelRRChanged(float value) => PushProFinishing();
    partial void OnGradeChannelGGChanged(float value) => PushProFinishing();
    partial void OnGradeChannelBBChanged(float value) => PushProFinishing();

    [RelayCommand]
    private void ApplyFilmGrainPreset(string presetId)
    {
        Exec("color.apply_grain_preset", new { target = GetTargetTypeString(), presetId });
        ShowToast($"Grain pellicule appliqué");
    }

    [RelayCommand]
    private void ResetGrainAndOptics()
    {
        Exec("color.set_pro_finishing", new
        {
            target = GetTargetTypeString(),
            grainAmount = 0f, grainSize = 1f, grainRoughness = 0.5f, grainShadow = 1.2f, grainMid = 1f, grainHigh = 0.45f, grainChroma = 0.18f,
            halationAmount = 0f, bloomAmount = 0f, chromaticAberration = 0f, clarity = 0f, dehaze = 0f, sharpen = 0f, blackFade = 0f,
            splitShadowStrength = 0f, splitHighlightStrength = 0f, splitBalance = 0f, channelRR = 1f, channelGG = 1f, channelBB = 1f
        });
        ShowToast("Grain, Optique & Balance réinitialisés");
    }

    // --- Stackable Pro Filter Commands ---
    [RelayCommand]
    private void ApplyProFilter(string filterId)
    {
        Exec("filter.add", new { filterId, intensity = NewFilterIntensity, allowDuplicate = false });
        ShowToast(StatusMessage);
    }

    [RelayCommand]
    private void StackProFilterDuplicate(string filterId)
    {
        Exec("filter.add", new { filterId, intensity = NewFilterIntensity, allowDuplicate = true });
        ShowToast(StatusMessage);
    }

    [RelayCommand]
    private void ApplyProFilterToAllClips(string filterId)
    {
        Exec("filter.apply_to_track", new { filterId, intensity = NewFilterIntensity });
        ShowToast(StatusMessage);
    }

    public void ToggleClipFilter(string nodeId, bool enabled) => Exec("filter.toggle", new { nodeId, enabled });
    public void SetClipFilterIntensity(string nodeId, float intensity) => Exec("filter.set_intensity", new { nodeId, intensity });
    public void RemoveClipFilter(string nodeId) => Exec("filter.remove", new { nodeId });

    [RelayCommand]
    private void ClearAllClipFilters()
    {
        Exec("filter.clear_all", new { });
        ShowToast("Tous les filtres du clip réinitialisés");
    }

    [RelayCommand]
    private void ResetAllClipEffects()
    {
        Exec("effect.clear_all", new { target = GetTargetTypeString() });
        ShowToast("Tous les effets réinitialisés");
    }

    public void ResetSingleEffectNode(string effectId)
    {
        Exec("effect.reset_node", new { target = GetTargetTypeString(), effectId });
        ShowToast("Effet réinitialisé");
    }
}
