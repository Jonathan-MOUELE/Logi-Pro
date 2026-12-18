using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class PhotoWorkspaceView : UserControl
{
    public SkiaViewportControl Viewport => ViewportControl;

    public PhotoWorkspaceView()
    {
        InitializeComponent();

        ViewportControl.StrokeCompleted += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitViewportStroke(ev.Points);
        };

        ViewportControl.CropCompleted += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitViewportCrop(ev.X, ev.Y, ev.Width, ev.Height);
        };
    }

    private async void OnOpenPhotoImageClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ouvrir une image dans le studio Photo",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.OpenPhotoImageFile(path);
    }
}
