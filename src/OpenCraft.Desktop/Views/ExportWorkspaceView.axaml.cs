using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class ExportWorkspaceView : UserControl
{
    public ExportWorkspaceView()
    {
        InitializeComponent();
    }

    private async void OnBrowseOutputClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Choisir le fichier de sortie",
            SuggestedFileName = "OpenCraft_Render.mp4"
        });
        if (file?.TryGetLocalPath() is { } path)
            vm.ExportOutputPath = path;
    }

    private async void OnLocateFfmpegClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Sélectionner l'exécutable ffmpeg",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Exécutable FFmpeg") { Patterns = ["ffmpeg.exe", "ffmpeg", "*"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.ApplyCustomFfmpegPath(path);
    }
}
