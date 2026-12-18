using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class WebcamWorkspaceView : UserControl
{
    public SkiaViewportControl Viewport => WebcamViewportControl;

    public WebcamWorkspaceView()
    {
        InitializeComponent();
    }

    private void OnSelectWebcamLutClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is StudioViewModel vm && sender is Button { Tag: string lutId })
            vm.WebcamLutId = lutId;
    }

    private async void OnPickWebcamBackgroundClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choisir une image d'arrière-plan Fond Vert",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.SetWebcamBackgroundCommand.Execute(path);
    }
}
