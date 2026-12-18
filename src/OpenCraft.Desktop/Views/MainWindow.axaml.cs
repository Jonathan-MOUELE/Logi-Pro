using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.Services;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class MainWindow : Window
{
    private CleanFeedWindow? _cleanFeed;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        KeyDown += OnStudioKeyDown;
        AddHandler(DragDrop.DragEnterEvent, OnWindowDragEnter, RoutingStrategies.Bubble);
        AddHandler(DragDrop.DragOverEvent, OnWindowDragOverTunnel, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnWindowDragOver, RoutingStrategies.Bubble);
        AddHandler(DragDrop.DragLeaveEvent, OnWindowDragLeave, RoutingStrategies.Bubble);
        AddHandler(DragDrop.DropEvent, OnWindowDropTunnel, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DropEvent, OnWindowDrop, RoutingStrategies.Bubble);
        Closed += (_, _) =>
        {
            _cleanFeed?.Close();
            (DataContext as IDisposable)?.Dispose();
        };
    }

    private void OnWindowDragOverTunnel(object? sender, DragEventArgs e)
    {
        if (DataContext is StudioViewModel vm && (e.Source is TimelineCanvasControl || e.Source is SkiaViewportControl))
            vm.IsExternalFileDragActive = false;
    }

    private void OnWindowDropTunnel(object? sender, DragEventArgs e)
    {
        if (DataContext is StudioViewModel vm)
            vm.IsExternalFileDragActive = false;
    }

    private void OnWindowDragEnter(object? sender, DragEventArgs e)
    {
        UpdateWindowExternalDragOverlay(e);
    }

    private void OnWindowDragOver(object? sender, DragEventArgs e)
    {
        UpdateWindowExternalDragOverlay(e);
    }

    private void UpdateWindowExternalDragOverlay(DragEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;

        if (StudioDragDrop.HasExternalFiles(e.DataTransfer))
        {
            e.DragEffects = DragDropEffects.Copy;
            var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
            vm.ExternalDragHint = paths.Count == 1
                ? $"Importer « {Path.GetFileName(paths[0])} » (vidéo, photo, audio, .ocproj, .cube, .srt)"
                : $"Importer {paths.Count} fichiers ou dossiers dans votre projet";
            vm.IsExternalFileDragActive = true;
        }
        else if (StudioDragDrop.TryGetPayload(e.DataTransfer) != null)
        {
            e.DragEffects = DragDropEffects.None;
            vm.IsExternalFileDragActive = false;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
            vm.IsExternalFileDragActive = false;
        }
    }

    private void OnWindowDragLeave(object? sender, DragEventArgs e)
    {
        if (DataContext is StudioViewModel vm)
            vm.IsExternalFileDragActive = false;
    }

    private async void OnWindowDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        vm.IsExternalFileDragActive = false;

        if (!StudioDragDrop.HasExternalFiles(e.DataTransfer)) return;
        var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
        if (paths.Count == 0) return;

        e.Handled = true;
        await vm.HandleExternalDropAsync(paths);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;

        vm.FrameRendered += (_, img) =>
        {
            EditView.Viewport.SetFrame(img);
            PhotoView.Viewport.SetFrame(img);
            ColorView.Viewport.SetFrame(img);
            EffectsView.Viewport.SetFrame(img);
            _cleanFeed?.UpdateFrame(img);
        };

        ColorView.Viewport.AssetDropped += (_, payload) => vm.HandleViewportAssetDrop(payload);
        ColorView.Viewport.ExternalFilesDropped += async (_, paths) => await vm.HandleExternalDropAsync(paths);
        EffectsView.Viewport.AssetDropped += (_, payload) => vm.HandleViewportAssetDrop(payload);
        EffectsView.Viewport.ExternalFilesDropped += async (_, paths) => await vm.HandleExternalDropAsync(paths);

        vm.CleanFeedRequested += (_, _) =>
        {
            if (_cleanFeed == null || !_cleanFeed.IsVisible)
            {
                _cleanFeed = new CleanFeedWindow();
                _cleanFeed.Closed += (_, _) => _cleanFeed = null;
                _cleanFeed.Show();
            }
            else
            {
                _cleanFeed.Activate();
            }
            vm.RenderCurrentFrame();
        };

        vm.WebcamFrameRendered += (_, img) => WebcamView.Viewport.SetFrame(img);

        vm.ScopesUpdated += (_, scopes) => ColorView.Scopes.UpdateScopes(scopes);

        vm.TimelineUpdated += (_, _) =>
            EditView.TimelineCanvas.UpdateTimeline(vm.Session.Project.Timeline, vm.Session.Project.MediaBin);

        vm.ColorDeckSynced += (_, grade) => ColorView.SyncFromGrade(vm, grade);

        // Initial sync
        vm.RenderCurrentFrame();
        EditView.TimelineCanvas.UpdateTimeline(vm.Session.Project.Timeline, vm.Session.Project.MediaBin);
        ColorView.SyncFromGrade(vm, vm.Session.Project.Timeline.FindClip(vm.Session.Project.Timeline.SelectedClipId, out _)?.ColorGrade ?? vm.Session.Project.Timeline.MasterGrade);
    }

    private void OnStudioKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;

        bool ctrlOrCmd = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (ctrlOrCmd && e.Key == Key.K)
        {
            vm.ToggleCommandPaletteCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (ctrlOrCmd && e.Key == Key.Z)
        {
            vm.UndoCommand.Execute(null);
            vm.ShowToast("Action annulée");
            e.Handled = true;
            return;
        }
        if (ctrlOrCmd && e.Key == Key.Y)
        {
            vm.RedoCommand.Execute(null);
            vm.ShowToast("Action rétablie");
            e.Handled = true;
            return;
        }
        if (ctrlOrCmd && e.Key == Key.S)
        {
            if (vm.TrySaveCurrentDraft())
                vm.ShowToast("Projet sauvegardé");
            e.Handled = true;
            return;
        }
        if (ctrlOrCmd && e.Key == Key.D)
        {
            vm.DuplicateSelectedClipCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (ctrlOrCmd && e.Key == Key.B)
        {
            vm.SplitSelectedClipAtPlayheadCommand.Execute(null);
            vm.ShowToast("Clip coupé à la tête de lecture");
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape)
        {
            if (vm.IsCommandPaletteOpen) { vm.IsCommandPaletteOpen = false; e.Handled = true; return; }
            if (vm.IsShortcutsOpen) { vm.IsShortcutsOpen = false; e.Handled = true; return; }
            if (vm.IsSettingsOpen) { vm.IsSettingsOpen = false; e.Handled = true; return; }
            if (vm.IsNewProjectModalOpen) { vm.IsNewProjectModalOpen = false; e.Handled = true; return; }
        }

        if (e.Source is TextBox) return;

        switch (e.Key)
        {
            case Key.Space:
            case Key.K:
                vm.TogglePlayPause();
                e.Handled = true;
                break;
            case Key.L:
                if (!vm.IsPlaying) vm.TogglePlayPause();
                e.Handled = true;
                break;
            case Key.J:
                vm.StepFrameBy(-5);
                e.Handled = true;
                break;
            case Key.Left:
                vm.StepFrameBy(-1);
                e.Handled = true;
                break;
            case Key.Right:
                vm.StepFrameBy(1);
                e.Handled = true;
                break;
            case Key.Home:
                vm.ScrubTimeline(0);
                e.Handled = true;
                break;
            case Key.B:
                vm.TimelineTool = TimelineToolMode.Razor;
                e.Handled = true;
                break;
            case Key.V:
                if (vm.ActiveWorkspace == WorkspaceTab.Photo)
                    vm.PhotoTool = PhotoToolMode.Select;
                else
                    vm.TimelineTool = TimelineToolMode.Select;
                e.Handled = true;
                break;
            case Key.Delete:
            case Key.Back:
                if (vm.ActiveWorkspace == WorkspaceTab.Edit && vm.HasSelectedClip)
                {
                    vm.DeleteSelectedClipCommand.Execute(null);
                    e.Handled = true;
                }
                break;
            case Key.OemPlus:
            case Key.Add:
                vm.ZoomTimelineInCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.OemMinus:
            case Key.Subtract:
                vm.ZoomTimelineOutCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private async void OnOpenProjectClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ouvrir un projet OpenCraft",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Projet OpenCraft") { Patterns = ["*.ocproj", "*.json"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.OpenProjectFile(path);
    }

    private async void OnSaveProjectClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        if (vm.TrySaveCurrentDraft())
        {
            vm.ShowToast("Projet sauvegardé");
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Enregistrer le projet",
            DefaultExtension = "ocproj",
            SuggestedFileName = "mon_projet.ocproj",
            FileTypeChoices = [new FilePickerFileType("Projet OpenCraft") { Patterns = ["*.ocproj"] }]
        });
        if (file?.TryGetLocalPath() is { } path)
        {
            vm.SaveProjectFile(path);
            vm.ShowToast("Projet enregistré");
        }
    }

    private async void OnPickSettingsDraftsFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choisir le dossier de base des projets (Drafts)",
            AllowMultiple = false
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
            vm.SetBaseDraftsFolderPath(path);
    }

    private async void OnImportMediaClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importer vidéos, photos ou musiques",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Tous les médias") { Patterns = ["*.mp4", "*.mov", "*.mkv", "*.webm", "*.avi", "*.m4v", "*.wmv", "*.gif", "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.tiff", "*.heic", "*.wav", "*.mp3", "*.aac", "*.flac", "*.ogg", "*.m4a"] }
            ]
        });
        foreach (var f in files)
        {
            if (f.TryGetLocalPath() is { } path)
                await vm.ImportMediaFileAsync(path);
        }
    }
}
