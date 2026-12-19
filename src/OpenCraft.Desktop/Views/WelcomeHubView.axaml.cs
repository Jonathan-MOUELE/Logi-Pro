using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class WelcomeHubView : UserControl
{
    public WelcomeHubView()
    {
        InitializeComponent();
    }

    private async void OnPickBaseDraftsFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choisir le dossier de base pour enregistrer vos projets (Drafts)",
            AllowMultiple = false
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
            vm.SetBaseDraftsFolderPath(path);
    }

    private async void OnHubOpenProjectClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ouvrir un projet OpenCraft",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Projet OpenCraft") { Patterns = ["*.ocproj", "*.json"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.OpenProjectFile(path);
    }

    private async void OnHubImportMediaClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importer vidéos, photos ou musiques",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Médias (Vidéos, Photos, Audios)")
                {
                    Patterns = ["*.mp4", "*.mov", "*.mkv", "*.webm", "*.avi", "*.m4v", "*.3gp", "*.qt", "*.png", "*.jpg", "*.jpeg", "*.webp", "*.heic", "*.heif", "*.wav", "*.mp3", "*.flac", "*.m4a"],
                    AppleUniformTypeIdentifiers = ["public.movie", "public.audiovisual-content", "public.mpeg-4", "com.apple.quicktime-movie", "public.image", "public.audio"]
                }
            ]
        });
        foreach (var f in files)
        {
            if (f.TryGetLocalPath() is { } path)
                await vm.ImportMediaFileAsync(path);
        }
        vm.IsWelcomeHubOpen = false;
    }
}
