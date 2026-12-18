using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.Controls;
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
        AddHandler(DragDrop.DropEvent, OnFilesDropped);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        Closed += (_, _) =>
        {
            _cleanFeed?.Close();
            (DataContext as IDisposable)?.Dispose();
        };
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private async void OnFilesDropped(object? sender, DragEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var items = e.DataTransfer.TryGetFiles();
        if (items == null) return;

        foreach (var item in items)
        {
            if (item.TryGetLocalPath() is not { } path || !File.Exists(path)) continue;
            if (vm.ActiveWorkspace == WorkspaceTab.Photo)
                vm.OpenPhotoImageFile(path);
            else
                await vm.ImportMediaFileAsync(path);
        }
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
            e.Handled = true;
            return;
        }
        if (ctrlOrCmd && e.Key == Key.Y)
        {
            vm.RedoCommand.Execute(null);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && vm.IsCommandPaletteOpen)
        {
            vm.IsCommandPaletteOpen = false;
            e.Handled = true;
            return;
        }

        if (e.Source is TextBox) return;

        switch (e.Key)
        {
            case Key.Space:
                vm.TogglePlayPause();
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
            case Key.B:
                vm.TimelineTool = TimelineToolMode.Razor;
                e.Handled = true;
                break;
            case Key.V:
                vm.TimelineTool = TimelineToolMode.Select;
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
        if (vm.TrySaveCurrentDraft()) return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Enregistrer le projet",
            DefaultExtension = "ocproj",
            SuggestedFileName = "mon_projet.ocproj",
            FileTypeChoices = [new FilePickerFileType("Projet OpenCraft") { Patterns = ["*.ocproj"] }]
        });
        if (file?.TryGetLocalPath() is { } path)
            vm.SaveProjectFile(path);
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
